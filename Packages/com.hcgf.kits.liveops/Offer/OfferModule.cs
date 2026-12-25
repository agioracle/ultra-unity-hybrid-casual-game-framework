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

namespace HCGF.Kit.Offer
{
    public sealed class OfferSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.offer.state";
        private readonly Dictionary<string, int> _purchaseCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _periodBuckets = new Dictionary<string, long>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public int GetCount(string offerId, long activePeriodBucket = 0)
        {
            if (string.IsNullOrWhiteSpace(offerId)) return 0;
            if (activePeriodBucket > 0 && _periodBuckets.TryGetValue(offerId, out var prev) && prev != activePeriodBucket)
                return 0;
            return _purchaseCounts.TryGetValue(offerId, out var c) ? c : 0;
        }

        public void Increment(ISaveBatch batch, string offerId, long activePeriodBucket = 0)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            var cur = GetCount(offerId, activePeriodBucket);
            _purchaseCounts[offerId] = cur + 1;
            if (activePeriodBucket > 0) _periodBuckets[offerId] = activePeriodBucket;
        }

        public void ResetToDefault()
        {
            _purchaseCounts.Clear();
            _periodBuckets.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _purchaseCounts.Count);
            foreach (var kv in _purchaseCounts)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt32(w, kv.Value);
                SaveBinaryIO.WriteInt64(w, _periodBuckets.TryGetValue(kv.Key, out var pb) ? pb : 0L);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var k)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var n)) break;
                long pb = 0;
                if (v >= 2) SaveBinaryIO.TryReadInt64(p, ref off, out pb);
                _purchaseCounts[k] = n;
                if (pb > 0) _periodBuckets[k] = pb;
            }
        }
    }

    public sealed class OfferV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => OfferSaveModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var tmp = new OfferSaveModel();
            tmp.Deserialize(oldPayload, 1);
            var w = new SaveByteBufferWriter(Math.Max(64, oldPayload.Length * 2));
            tmp.Serialize(w);
            return w.ToArray();
        }
    }

    public sealed class OfferService
    {
        private readonly OfferSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public OfferService(OfferSaveModel model, ISaveService save, ILocalClaimLedger claims, IClock clock, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model; _save = save; _claims = claims; _clock = clock; _optionalFulfillment = optionalFulfillment;
        }

        public int GetPurchaseCount(string offerId, int resetPeriodDays = 0)
            => _model.GetCount(offerId, ComputePeriodBucket(resetPeriodDays));

        public bool IsOfferAvailable(string offerId, TimeRange activeWindow, int maxPurchases, Func<bool> eligibility = null, int resetPeriodDays = 0)
        {
            if (eligibility != null && !eligibility()) return false;
            return activeWindow.Contains(_clock.UtcNowMilliseconds) &&
                   _model.GetCount(offerId, ComputePeriodBucket(resetPeriodDays)) < maxPurchases;
        }

        public OperationResult RedeemOffer(
            string offerId,
            TimeRange activeWindow,
            int maxPurchases,
            RewardSpec reward,
            OperationId opId,
            Func<bool> eligibility = null,
            int resetPeriodDays = 0)
        {
            if (string.IsNullOrWhiteSpace(offerId) || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            if (!IsOfferAvailable(offerId, activeWindow, maxPurchases, eligibility, resetPeriodDays))
                return OperationResult.Rejected(new ErrorCode("offer_unavailable"));

            var periodBucket = ComputePeriodBucket(resetPeriodDays);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.Increment(batch, offerId, periodBucket);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "offer:" + offerId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        private long ComputePeriodBucket(int resetPeriodDays)
        {
            if (resetPeriodDays <= 0) return 0L;
            var day = _clock.UtcNowMilliseconds / 86_400_000L;
            return (day / resetPeriodDays) + 1L;
        }
    }

    [HcgfModule(Id = "hcgf.kit.offer", DisplayName = "HCGF Limited Offer Kit", Order = 160, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(OfferSaveModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(OfferService))]
    internal sealed class OfferKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<OfferSaveModel, ISaveableModel>();
            registrar.RegisterSingleton<OfferV1ToV2Migrator, ISaveMigrator>();
            registrar.RegisterFactory<OfferService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new OfferService(r.Resolve<OfferSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}
