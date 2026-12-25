using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;

namespace HCGF.Monetization.Purchases.Catalog
{
    /// <summary>
    /// Stage2 CommercialReady boot step that automatically synchronizes pluggable IProductCatalogSource
    /// providers (e.g., config tables, BFF /v1/shop/catalog) and optionally hydrates live store metadata
    /// (StoreKit / Google Play Billing) after blocking config loading has completed.
    /// </summary>
    public sealed class ProductCatalogBootStep : IDependentBootStep
    {
        private readonly IProductCatalog _catalog;

        public string StepId => "hcgf.monetization.catalog";
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();
        public string Description => "Sync Product Catalog & Hydrate Optional Store Metadata";
        public BootStage Stage => BootStage.Stage2_CommercialReady;
        public int Order => 10;
        public bool RequiresPrivacyConsent => false;
        public bool AllowDegradedFailure => true;

        public ProductCatalogBootStep(IProductCatalog catalog)
            => _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

        public async UniTask ExecuteAsync(CancellationToken ct)
        {
            await _catalog.SyncFromSourcesAsync(ct);
            await _catalog.RefreshStoreMetadataAsync(ct);
        }
    }
}
