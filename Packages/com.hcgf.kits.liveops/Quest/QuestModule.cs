using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Quest
{
    public sealed class QuestProgressEntry
    {
        public string QuestId;
        public int Progress;
        public bool Claimed;
    }

    public sealed class QuestSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.quest.state";
        private readonly Dictionary<string, QuestProgressEntry> _entries = new Dictionary<string, QuestProgressEntry>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public QuestProgressEntry GetOrDefault(string questId)
            => _entries.TryGetValue(questId, out var e) ? e : new QuestProgressEntry { QuestId = questId };

        public void SetEntry(ISaveBatch batch, string questId, int progress, bool claimed)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            _entries[questId] = new QuestProgressEntry { QuestId = questId, Progress = progress, Claimed = claimed };
            batch.MarkDirty(this);
        }

        public void ResetToDefault() => _entries.Clear();
        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _entries.Count);
            foreach (var kv in _entries)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt32(w, kv.Value.Progress);
                SaveBinaryIO.WriteBool(w, kv.Value.Claimed);
            }
        }
        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var q)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var pr)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var cl)) break;
                _entries[q] = new QuestProgressEntry { QuestId = q, Progress = pr, Claimed = cl };
            }
        }
    }

    public sealed class QuestService
    {
        private readonly QuestSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public QuestService(QuestSaveModel model, ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
        }

        public OperationResult AddProgress(string questId, int delta)
        {
            if (string.IsNullOrWhiteSpace(questId) || delta <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var cur = _model.GetOrDefault(questId);
                _model.SetEntry(batch, questId, cur.Progress + delta, cur.Claimed);
                return _save.Commit(batch).ToOperationResult(questId);
            }
        }

        public OperationResult Claim(string questId, int targetProgress, RewardSpec reward, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(questId) || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var cur = _model.GetOrDefault(questId);
            if (cur.Claimed) return OperationResult.Completed(opId.Value);
            if (cur.Progress < targetProgress) return OperationResult.Rejected(new ErrorCode("quest_incomplete"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);
                _model.SetEntry(batch, questId, cur.Progress, true);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "quest:" + questId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.quest", DisplayName = "HCGF Quest Kit", Order = 155, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(QuestSaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(QuestService))]
    internal sealed class QuestKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<QuestSaveModel, ISaveableModel>();
            registrar.RegisterFactory<QuestService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new QuestService(r.Resolve<QuestSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), fulfill);
            });
        }
    }
}
