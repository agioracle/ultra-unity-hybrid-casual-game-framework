using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Quest
{
    public enum QuestPeriod : byte
    {
        OneTime = 0,
        Daily = 1,
        Weekly = 2
    }

    public sealed class QuestProgressEntry
    {
        public string QuestId;
        public int Progress;
        public bool Claimed;
        public long PeriodBucket;
    }

    public sealed class QuestSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.quest.state";
        private readonly Dictionary<string, QuestProgressEntry> _entries = new Dictionary<string, QuestProgressEntry>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public QuestProgressEntry GetOrDefault(string questId)
            => !string.IsNullOrWhiteSpace(questId) && _entries.TryGetValue(questId, out var e) ? e : new QuestProgressEntry { QuestId = questId ?? string.Empty };

        public void SetEntry(ISaveBatch batch, string questId, int progress, bool claimed, long periodBucket = 0)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            _entries[questId] = new QuestProgressEntry { QuestId = questId, Progress = progress, Claimed = claimed, PeriodBucket = periodBucket };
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
                SaveBinaryIO.WriteInt64(w, kv.Value.PeriodBucket);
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
                long pb = 0;
                if (v >= 2) SaveBinaryIO.TryReadInt64(p, ref off, out pb);
                _entries[q] = new QuestProgressEntry { QuestId = q, Progress = pr, Claimed = cl, PeriodBucket = pb };
            }
        }
    }

    public sealed class QuestV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => QuestSaveModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var tmp = new QuestSaveModel();
            tmp.Deserialize(oldPayload, 1);
            var w = new SaveByteBufferWriter(Math.Max(64, oldPayload.Length * 2));
            tmp.Serialize(w);
            return w.ToArray();
        }
    }

    public sealed class QuestService
    {
        private readonly QuestSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;
        private readonly IClock _clock;

        public QuestService(QuestSaveModel model, ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort optionalFulfillment = null, IClock clock = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
            _clock = clock;
        }

        public int GetProgress(string questId, QuestPeriod period = QuestPeriod.OneTime)
        {
            var e = _model.GetOrDefault(questId);
            return IsStalePeriod(e, period) ? 0 : e.Progress;
        }

        public bool IsClaimed(string questId, QuestPeriod period = QuestPeriod.OneTime)
        {
            var e = _model.GetOrDefault(questId);
            return !IsStalePeriod(e, period) && e.Claimed;
        }

        public OperationResult AddProgress(string questId, int delta, QuestPeriod period = QuestPeriod.OneTime)
        {
            if (string.IsNullOrWhiteSpace(questId) || delta <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var bucket = CurrentBucket(period);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var cur = _model.GetOrDefault(questId);
                var baseProgress = IsStalePeriod(cur, period) ? 0 : cur.Progress;
                var claimed = !IsStalePeriod(cur, period) && cur.Claimed;
                var next = (int)Math.Min(int.MaxValue, (long)baseProgress + delta);
                _model.SetEntry(batch, questId, next, claimed, bucket);
                return _save.Commit(batch).ToOperationResult(questId);
            }
        }

        public OperationResult Claim(string questId, int targetProgress, RewardSpec reward, OperationId opId, QuestPeriod period = QuestPeriod.OneTime)
        {
            if (string.IsNullOrWhiteSpace(questId) || targetProgress <= 0 || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            var cur = _model.GetOrDefault(questId);
            var stale = IsStalePeriod(cur, period);
            var progress = stale ? 0 : cur.Progress;
            var claimed = !stale && cur.Claimed;
            if (claimed) return OperationResult.Completed(opId.Value);
            if (progress < targetProgress) return OperationResult.Rejected(new ErrorCode("quest_incomplete"));

            var bucket = CurrentBucket(period);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);
                _model.SetEntry(batch, questId, progress, true, bucket);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "quest:" + questId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        private long CurrentBucket(QuestPeriod period)
        {
            if (period == QuestPeriod.OneTime || _clock == null) return 0;
            var day = _clock.UtcNowMilliseconds / 86_400_000L;
            // Unix epoch (day 0) was Thursday -> +3 aligns weekly rollover to Monday 00:00 UTC
            return period == QuestPeriod.Weekly ? ((day + 3L) / 7L) + 1L : day + 1L;
        }

        private bool IsStalePeriod(QuestProgressEntry e, QuestPeriod period)
            => period != QuestPeriod.OneTime && _clock != null && e.PeriodBucket != 0 && e.PeriodBucket != CurrentBucket(period);
    }

    [HcgfModule(Id = "hcgf.kit.quest", DisplayName = "HCGF Quest Kit", Order = 155, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(QuestSaveModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfOptionalCapability(typeof(IClock))]
    [HcgfProvidesCapability(typeof(QuestService))]
    internal sealed class QuestKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<QuestSaveModel, ISaveableModel>();
            registrar.RegisterSingleton<QuestV1ToV2Migrator, ISaveMigrator>();
            registrar.RegisterFactory<QuestService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                r.TryResolve<IClock>(out var clock);
                return new QuestService(r.Resolve<QuestSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), fulfill, clock);
            });
        }
    }
}
