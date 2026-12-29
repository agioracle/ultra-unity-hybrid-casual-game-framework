using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Purchases.Services
{
    /// <summary>
    /// L0 business-facing store facade unifying IPurchaseService, IProductCatalog, and IEntitlementQuery
    /// behind one intuitive contract without relaxing any dual-protocol or confirm-only guarantees.
    /// </summary>
    public sealed class StoreFacade : IStore
    {
        private readonly IPurchaseService _purchases;
        private readonly IProductCatalog _catalog;
        private readonly IEntitlementQuery _entitlements;

        public bool CanPurchase => _purchases.CheckReadiness("purchase").IsReady;
        public StorePaymentCapability PaymentCapability => _purchases.PaymentCapability;
        public IReadOnlyCollection<ProductDefinition> AllProducts => _catalog.AllProducts;
        public IPurchaseService Advanced => _purchases;

        public event Action<string, bool> EntitlementChanged
        {
            add { if (_entitlements != null) _entitlements.EntitlementChanged += value; }
            remove { if (_entitlements != null) _entitlements.EntitlementChanged -= value; }
        }

        public StoreFacade(
            IPurchaseService purchases,
            IProductCatalog catalog,
            IEntitlementQuery entitlements = null)
        {
            _purchases = purchases ?? throw new ArgumentNullException(nameof(purchases));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _entitlements = entitlements;
        }

        public ProductDisplayInfo GetProduct(string productId) => _catalog.GetDisplayInfo(productId);

        public bool HasEntitlement(string entitlementId)
            => _entitlements != null && _entitlements.HasEntitlement(entitlementId);

        public UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default)
            => _purchases.PurchaseAsync(productId, ct);

        public UniTask<OperationResult> RestoreAsync(CancellationToken ct = default)
            => _purchases.RecoverPendingAsync(ct);
    }
}
