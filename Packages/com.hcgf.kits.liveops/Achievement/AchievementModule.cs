using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Achievement
{
    public sealed class AchievementRecord
    {
        public string Id;
        public long Progress;
        public int ClaimedTier;
    }

    public sealed class AchievementSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.achievement.state";
        private readonly Dictionary<string, AchievementRecord> _records = new Dictionary<string, AchievementRecord>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public AchievementRecord GetOrDefault(string id)
            => !string.IsNullOrWhiteSpace(id) && _records.TryGetValue(id, out var r) ? r : new AchievementRecord { Id = id ?? string.Empty };

        public void Set(ISaveBatch batch, string id, long progress, int claimedTier)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            _records[id] = new AchievementRecord { Id = id, Progress = progress, ClaimedTier = claimedTier };
        }

        public void ResetToDefault() => _records.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _records.Count);
            foreach (var kv in _records)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt64(w, kv.Value.Progress);
                SaveBinaryIO.WriteInt32(w, kv.Value.ClaimedTier);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var pr)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var ct)) break;
                _records[id] = new AchievementRecord { Id = id, Progress = pr, ClaimedTier = ct };
            }
        }
    }

    public sealed class AchievementService
    {
        private readonly AchievementSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public AchievementService(AchievementSaveModel model, ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
        }

        public long GetProgress(string achievementId) => _model.GetOrDefault(achievementId).Progress;
        public int GetClaimedTier(string achievementId) => _model.GetOrDefault(achievementId).ClaimedTier;

        public OperationResult RecordProgress(string achievementId, long delta, bool highWaterMark = false)
        {
            if (string.IsNullOrWhiteSpace(achievementId) || delta <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var cur = _model.GetOrDefault(achievementId);
                var next = highWaterMark ? Math.Max(cur.Progress, delta) : SafeMath.SaturatingAdd(cur.Progress, delta);
                if (next == cur.Progress) return OperationResult.Completed(achievementId);
                _model.Set(batch, achievementId, next, cur.ClaimedTier);
                return _save.Commit(batch).ToOperationResult(achievementId);
            }
        }

        public OperationResult ClaimTier(string achievementId, int tierNumber, long requiredProgress, RewardSpec reward, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(achievementId) || tierNumber < 1 || !opId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            var cur = _model.GetOrDefault(achievementId);
            if (cur.ClaimedTier >= tierNumber) return OperationResult.Completed(opId.Value);
            if (tierNumber != cur.ClaimedTier + 1) return OperationResult.Rejected(new ErrorCode("tier_out_of_order"));
            if (cur.Progress < requiredProgress) return OperationResult.Rejected(new ErrorCode("achievement_incomplete"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.Set(batch, achievementId, cur.Progress, tierNumber);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, $"achievement:{achievementId}:t{tierNumber}", opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.achievement", DisplayName = "HCGF Achievement Kit", Order = 156, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(AchievementSaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(AchievementService))]
    internal sealed class AchievementKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<AchievementSaveModel, ISaveableModel>();
            registrar.RegisterFactory<AchievementService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new AchievementService(r.Resolve<AchievementSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), fulfill);
            });
        }
    }
}
