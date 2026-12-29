using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;

namespace Game.Features.Shop
{
    /// <summary>
    /// Stage 3 (Hybrid IAA + IAP) Shop UseCase: uses single IStore + IWallet facades.
    /// Buying NoAdsPack automatically grants the "no_ads" entitlement, which IAds automatically honors.
    /// </summary>
    [HcgfFeature]
    public sealed class ShopUseCase
    {
        private readonly IStore _store;
        private readonly IWallet _wallet;

        public ShopUseCase(IStore store, IWallet wallet)
        {
            _store = store;
            _wallet = wallet;
        }

        public bool HasNoAds => _store.HasEntitlement(ShopCatalogIds.NoAdsEntitlement);
        public long PaidGems => _wallet.GetDual("gems").Paid;
        public ProductDisplayInfo NoAdsOffer => _store.GetProduct(ShopCatalogIds.NoAdsPack);
        public ProductDisplayInfo GemsOffer => _store.GetProduct(ShopCatalogIds.Gems500);

        public UniTask<OperationResult> BuyNoAdsAsync(CancellationToken ct = default)
            => _store.PurchaseAsync(ShopCatalogIds.NoAdsPack, ct);

        public UniTask<OperationResult> BuyGemsAsync(CancellationToken ct = default)
            => _store.PurchaseAsync(ShopCatalogIds.Gems500, ct);

        public UniTask<OperationResult> RestorePurchasesAsync(CancellationToken ct = default)
            => _store.RestoreAsync(ct);
    }
}
