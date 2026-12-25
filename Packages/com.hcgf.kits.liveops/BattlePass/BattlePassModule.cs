using System;
using System.Buffers;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.BattlePass
{
    public sealed class OfficialBattlePassModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.battlepass.state";
        public int SeasonId { get; private set; } = 1;
        public int Points { get; private set; }
        public long FreeClaimMask { get; private set; }
        public long PremiumClaimMask { get; private set; }
        public bool PremiumUnlocked { get; private set; }

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public void Update(ISaveBatch batch, int season, int points, long freeMask, long premMask, bool prem)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            SeasonId = season; Points = points; FreeClaimMask = freeMask; PremiumClaimMask = premMask; PremiumUnlocked = prem;
        }

        public void ResetToDefault() { SeasonId = 1; Points = 0; FreeClaimMask = 0; PremiumClaimMask = 0; PremiumUnlocked = false; }
        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, SeasonId);
            SaveBinaryIO.WriteInt32(w, Points);
            SaveBinaryIO.WriteInt64(w, FreeClaimMask);
            SaveBinaryIO.WriteInt64(w, PremiumClaimMask);
            SaveBinaryIO.WriteBool(w, PremiumUnlocked);
        }
        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var s)) SeasonId = s;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var pt)) Points = pt;
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var fm)) FreeClaimMask = fm;
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var pm)) PremiumClaimMask = pm;
            if (SaveBinaryIO.TryReadBool(p, ref off, out var pr)) PremiumUnlocked = pr;
        }
    }

    public sealed class OfficialBattlePassService
    {
        private readonly OfficialBattlePassModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public int PointsPerTier { get; set; } = 100;
        public int SeasonId => _model.SeasonId;
        public int Points => _model.Points;
        public bool PremiumUnlocked => _model.PremiumUnlocked;
        public int CurrentTier => _model.Points / Math.Max(1, PointsPerTier);

        public OfficialBattlePassService(OfficialBattlePassModel model, ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
        }

        public bool IsTierClaimed(int tier, bool premiumTrack)
        {
            if (tier < 1 || tier > 60) return false;
            var mask = premiumTrack ? _model.PremiumClaimMask : _model.FreeClaimMask;
            return (mask & (1L << (tier - 1))) != 0;
        }

        public OperationResult RotateSeason(int nextSeasonId)
        {
            if (nextSeasonId <= _model.SeasonId) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Update(batch, nextSeasonId, 0, 0L, 0L, false);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult AddPoints(int delta)
        {
            if (delta <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var nextPoints = (int)Math.Min(int.MaxValue, (long)_model.Points + delta);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Update(batch, _model.SeasonId, nextPoints, _model.FreeClaimMask, _model.PremiumClaimMask, _model.PremiumUnlocked);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult UnlockPremium()
        {
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Update(batch, _model.SeasonId, _model.Points, _model.FreeClaimMask, _model.PremiumClaimMask, true);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult SyncPremiumWithEntitlement(Func<string, bool> hasEntitlement, string entitlementId = null)
        {
            if (hasEntitlement == null) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var effectiveId = string.IsNullOrWhiteSpace(entitlementId)
                ? "battlepass_premium_s" + _model.SeasonId
                : entitlementId.Trim();
            var active = hasEntitlement(effectiveId);
            if (active == _model.PremiumUnlocked) return OperationResult.Completed();
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Update(batch, _model.SeasonId, _model.Points, _model.FreeClaimMask, _model.PremiumClaimMask, active);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult ClaimTier(int tier, bool premiumTrack, RewardSpec reward, OperationId opId)
        {
            if (tier < 1 || tier > 60 || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            if (tier > CurrentTier) return OperationResult.Rejected(new ErrorCode("tier_locked"));
            if (premiumTrack && !_model.PremiumUnlocked) return OperationResult.Rejected(new ErrorCode("premium_required"));

            var bit = 1L << (tier - 1);
            var mask = premiumTrack ? _model.PremiumClaimMask : _model.FreeClaimMask;
            if ((mask & bit) != 0) return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                var nextFree = premiumTrack ? _model.FreeClaimMask : (_model.FreeClaimMask | bit);
                var nextPrem = premiumTrack ? (_model.PremiumClaimMask | bit) : _model.PremiumClaimMask;
                _model.Update(batch, _model.SeasonId, _model.Points, nextFree, nextPrem, _model.PremiumUnlocked);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "battlepass:" + tier, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.battlepass", DisplayName = "HCGF Official BattlePass Kit", Order = 170, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(OfficialBattlePassModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(OfficialBattlePassService))]
    internal sealed class OfficialBattlePassKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<OfficialBattlePassModel, ISaveableModel>();
            registrar.RegisterFactory<OfficialBattlePassService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new OfficialBattlePassService(r.Resolve<OfficialBattlePassModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), fulfill);
            });
        }
    }
}
