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

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public int GetCount(string offerId) => _purchaseCounts.TryGetValue(offerId, out var c) ? c : 0;
        public void Increment(ISaveBatch batch, string offerId)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            _purchaseCounts[offerId] = GetCount(offerId) + 1;
            batch.MarkDirty(this);
        }

        public void ResetToDefault() => _purchaseCounts.Clear();
        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _purchaseCounts.Count);
            foreach (var kv in _purchaseCounts) { SaveBinaryIO.WriteString(w, kv.Key); SaveBinaryIO.WriteInt32(w, kv.Value); }
        }
        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var k) && SaveBinaryIO.TryReadInt32(p, ref off, out var n))
                    _purchaseCounts[k] = n;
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

        public bool IsOfferAvailable(string offerId, TimeRange activeWindow, int maxPurchases)
            => activeWindow.Contains(_clock.UtcNowMilliseconds) && _model.GetCount(offerId) < maxPurchases;

        public OperationResult RedeemOffer(string offerId, TimeRange activeWindow, int maxPurchases, RewardSpec reward, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(offerId) || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (!IsOfferAvailable(offerId, activeWindow, maxPurchases)) return OperationResult.Rejected(new ErrorCode("offer_unavailable"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.Increment(batch, offerId);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "offer:" + offerId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.offer", DisplayName = "HCGF Limited Offer Kit", Order = 160, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(OfferSaveModel.Key, 1)]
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
            registrar.RegisterFactory<OfferService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new OfferService(r.Resolve<OfferSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}
