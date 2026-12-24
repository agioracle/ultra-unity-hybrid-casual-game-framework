using System;
using System.Buffers;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

[assembly: HcgfModuleAssembly]

namespace Acme.BattlePass
{
    public interface IBattlePassService
    {
        int SeasonId { get; }
        int CurrentXp { get; }
        int CurrentTier { get; }
        bool IsTierClaimed(int tier);
        OperationResult AddXp(int amount, OperationId operationId);
        OperationResult ClaimTier(int tier, OperationId operationId);
    }

    public sealed class BattlePassSaveModel : ISaveableModel
    {
        public const string Key = "acme.battlepass.state";
        public int SeasonId { get; private set; } = 1;
        public int Xp { get; private set; }
        public long ClaimedTierMask { get; private set; }
        public bool PremiumUnlocked { get; private set; }

        public string SaveKey => Key;
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public void SetProgress(ISaveBatch batch, int seasonId, int xp, long claimedMask, bool premium)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("BattlePassSaveModel must mutate inside HotProgress.");
            SeasonId = seasonId;
            Xp = xp;
            ClaimedTierMask = claimedMask;
            PremiumUnlocked = premium;
            batch.MarkDirty(this);
        }

        public void ResetToDefault()
        {
            SeasonId = 1;
            Xp = 0;
            ClaimedTierMask = 0;
            PremiumUnlocked = false;
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteInt32(writer, SeasonId);
            SaveBinaryIO.WriteInt32(writer, Xp);
            SaveBinaryIO.WriteInt64(writer, ClaimedTierMask);
            SaveBinaryIO.WriteBool(writer, PremiumUnlocked);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var seasonId)) return;
            if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var xp)) return;
            SeasonId = seasonId;
            Xp = xp;
            if (schemaVersion >= 2)
            {
                if (SaveBinaryIO.TryReadInt64(payload, ref off, out var mask)) ClaimedTierMask = mask;
                if (SaveBinaryIO.TryReadBool(payload, ref off, out var prem)) PremiumUnlocked = prem;
            }
        }
    }

    /// <summary>
    /// Independent module-owned schema migrator (v1 -> v2) adding ClaimedTierMask and PremiumUnlocked.
    /// </summary>
    public sealed class BattlePassV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => BattlePassSaveModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var off = 0;
            SaveBinaryIO.TryReadInt32(oldPayload, ref off, out var seasonId);
            SaveBinaryIO.TryReadInt32(oldPayload, ref off, out var xp);
            var w = new ArrayBufferWriter<byte>(32);
            SaveBinaryIO.WriteInt32(w, seasonId <= 0 ? 1 : seasonId);
            SaveBinaryIO.WriteInt32(w, xp < 0 ? 0 : xp);
            SaveBinaryIO.WriteInt64(w, 0L);
            SaveBinaryIO.WriteBool(w, false);
            return w.WrittenSpan.ToArray();
        }
    }

    public sealed class BattlePassService : IBattlePassService
    {
        private const int XpPerTier = 100;
        private readonly BattlePassSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public int SeasonId => _model.SeasonId;
        public int CurrentXp => _model.Xp;
        public int CurrentTier => _model.Xp / XpPerTier;

        public BattlePassService(
            BattlePassSaveModel model,
            ISaveService save,
            ILocalClaimLedger claims,
            IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
        }

        public bool IsTierClaimed(int tier)
            => tier >= 1 && tier <= 60 && ((_model.ClaimedTierMask & (1L << (tier - 1))) != 0);

        public OperationResult AddXp(int amount, OperationId operationId)
        {
            if (amount <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument, "xp_must_be_positive");
            if (!operationId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument, "invalid_op_id");
            if (_claims.HasClaimed(operationId)) return OperationResult.Completed(operationId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, operationId))
                    return OperationResult.Completed(operationId.Value);

                _model.SetProgress(batch, _model.SeasonId, _model.Xp + amount, _model.ClaimedTierMask, _model.PremiumUnlocked);
                return _save.Commit(batch).ToOperationResult(operationId.Value);
            }
        }

        public OperationResult ClaimTier(int tier, OperationId operationId)
        {
            if (tier < 1 || tier > 60) return OperationResult.Rejected(ErrorCode.InvalidArgument, "invalid_tier");
            if (tier > CurrentTier) return OperationResult.Rejected(new ErrorCode("tier_locked"));
            if (IsTierClaimed(tier)) return OperationResult.Completed(operationId.Value);
            if (!operationId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument, "invalid_op_id");

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, operationId))
                    return OperationResult.Completed(operationId.Value);

                var nextMask = _model.ClaimedTierMask | (1L << (tier - 1));
                _model.SetProgress(batch, _model.SeasonId, _model.Xp, nextMask, _model.PremiumUnlocked);

                // Optional economy fulfillment: works cleanly even when NO Economy module is installed!
                if (_optionalFulfillment != null)
                {
                    var grant = _optionalFulfillment.PrepareGrantLocal(
                        batch,
                        RewardSpec.Local("coins", tier * 50L),
                        "acme.battlepass.tier_" + tier,
                        operationId);
                    if (!grant.Succeeded) return grant;
                }

                return _save.Commit(batch).ToOperationResult(operationId.Value);
            }
        }
    }

    [HcgfModule(Id = "acme.battlepass", DisplayName = "Acme Third-Party BattlePass", Order = 180, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(BattlePassSaveModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(IBattlePassService))]
    internal sealed class AcmeBattlePassInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<BattlePassSaveModel, ISaveableModel>();
            registrar.RegisterSingleton<BattlePassV1ToV2Migrator, ISaveMigrator>();
            registrar.RegisterFactory<IBattlePassService>(resolver =>
            {
                var model = resolver.Resolve<BattlePassSaveModel>();
                var save = resolver.Resolve<ISaveService>();
                var claims = resolver.Resolve<ILocalClaimLedger>();
                resolver.TryResolve<IRewardFulfillmentPort>(out var optionalFulfillment);
                return new BattlePassService(model, save, claims, optionalFulfillment);
            });
        }
    }
}
