using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Purchases.Catalog
{
    public sealed class ProductCatalogSettings
    {
        public bool RequireRegisteredProducts { get; set; }
        public List<ProductDefinition> Products { get; set; } = new List<ProductDefinition>();
    }

    /// <summary>
    /// Product catalog mapping logical productIds to per-store SKUs (Apple / Google / WeChat Midas / Douyin),
    /// supporting:
    /// 1. Static seed definitions from ProductCatalogSettings.
    /// 2. Pluggable IProductCatalogSource providers (config tables, BFF /v1/shop/catalog, remote offers)
    ///    applied in ascending Priority order with per-source fault isolation.
    /// 3. Optional store-native metadata hydration via IStoreProductMetadataProvider (StoreKit / Play Billing)
    ///    with automatic zero-overhead fallback for MiniGame platforms.
    /// </summary>
    public sealed class ProductCatalog : IProductCatalog
    {
        private readonly List<ProductDefinition> _seedDefinitions = new List<ProductDefinition>();
        private readonly List<IProductCatalogSource> _sources = new List<IProductCatalogSource>();
        private readonly IStoreProductMetadataProvider _metadataProvider;
        private readonly string _storeId;

        private readonly Dictionary<string, ProductDefinition> _byId =
            new Dictionary<string, ProductDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, StoreProductMetadata> _metadataBySku =
            new Dictionary<string, StoreProductMetadata>(StringComparer.Ordinal);

        public bool RequireRegisteredProducts { get; set; }
        public event Action CatalogUpdated;
        public IReadOnlyCollection<ProductDefinition> AllProducts => _byId.Values;

        public ProductCatalog(
            IEnumerable<ProductDefinition> definitions = null,
            bool requireRegisteredProducts = false,
            IEnumerable<IProductCatalogSource> sources = null,
            IStoreProductMetadataProvider metadataProvider = null,
            string storeId = null)
        {
            RequireRegisteredProducts = requireRegisteredProducts;
            _metadataProvider = metadataProvider;
            _storeId = !string.IsNullOrWhiteSpace(storeId) ? storeId : metadataProvider?.StoreId;

            if (definitions != null)
            {
                foreach (var def in definitions)
                {
                    if (def != null && !string.IsNullOrWhiteSpace(def.ProductId))
                    {
                        _seedDefinitions.Add(def);
                        _byId[def.ProductId] = def;
                    }
                }
            }

            if (sources != null)
            {
                foreach (var src in sources)
                {
                    if (src != null) _sources.Add(src);
                }
            }
        }

        public void AddSource(IProductCatalogSource source)
        {
            if (source != null) _sources.Add(source);
        }

        public void Register(ProductDefinition definition)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.ProductId))
                return;
            _byId[definition.ProductId] = definition;
            CatalogUpdated?.Invoke();
        }

        public void ReplaceAll(IEnumerable<ProductDefinition> definitions)
        {
            _byId.Clear();
            if (definitions != null)
            {
                foreach (var def in definitions)
                {
                    if (def != null && !string.IsNullOrWhiteSpace(def.ProductId))
                        _byId[def.ProductId] = def;
                }
            }
            CatalogUpdated?.Invoke();
        }

        public void ApplyStoreMetadata(IEnumerable<StoreProductMetadata> metadataEntries)
        {
            if (metadataEntries == null) return;
            var changed = false;
            foreach (var entry in metadataEntries)
            {
                if (string.IsNullOrWhiteSpace(entry.StoreSku)) continue;
                _metadataBySku[entry.StoreSku] = entry;
                changed = true;
            }
            if (changed)
                CatalogUpdated?.Invoke();
        }

        public bool TryGetProduct(string productId, out ProductDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(productId))
            {
                definition = null;
                return false;
            }
            return _byId.TryGetValue(productId, out definition);
        }

        public string ResolveStoreSku(string productId, string storeId)
            => TryGetProduct(productId, out var def) ? def.ResolveStoreSku(storeId) : productId;

        public bool TryGetStoreMetadata(string productId, out StoreProductMetadata metadata)
        {
            metadata = default;
            if (string.IsNullOrWhiteSpace(productId))
                return false;

            var sku = ResolveStoreSku(productId, _storeId);
            if (!string.IsNullOrWhiteSpace(sku) && _metadataBySku.TryGetValue(sku, out metadata))
                return true;
            return _metadataBySku.TryGetValue(productId, out metadata);
        }

        public ProductDisplayInfo GetDisplayInfo(string productId)
        {
            var found = TryGetProduct(productId, out var def);
            var pid = found ? def.ProductId : (productId ?? string.Empty);
            var sku = found ? def.ResolveStoreSku(_storeId) : pid;
            var kind = found ? def.Kind : ProductKind.Consumable;

            if (TryGetStoreMetadata(pid, out var meta))
            {
                var priceStr = !string.IsNullOrWhiteSpace(meta.LocalizedPriceString)
                    ? meta.LocalizedPriceString
                    : FormatFallbackPrice(meta.PriceAmount, meta.CurrencyCode);
                var title = !string.IsNullOrWhiteSpace(meta.LocalizedTitle) ? meta.LocalizedTitle : pid;
                return new ProductDisplayInfo(
                    pid,
                    sku,
                    kind,
                    priceStr,
                    meta.PriceAmount,
                    meta.CurrencyCode,
                    title,
                    meta.LocalizedDescription,
                    isStoreHydrated: true,
                    isAvailable: meta.IsAvailable);
            }

            var fallbackAmount = found ? def.FallbackPriceUsd : 0.0;
            var fallbackCurrency = found ? def.CurrencyCode : "USD";
            var available = found || !RequireRegisteredProducts;
            return new ProductDisplayInfo(
                pid,
                sku,
                kind,
                FormatFallbackPrice(fallbackAmount, fallbackCurrency),
                fallbackAmount,
                fallbackCurrency,
                pid,
                string.Empty,
                isStoreHydrated: false,
                isAvailable: available);
        }

        public async UniTask<OperationResult> SyncFromSourcesAsync(CancellationToken ct = default)
        {
            if (_sources.Count == 0)
                return OperationResult.Completed("no_sources");

            var merged = new Dictionary<string, ProductDefinition>(StringComparer.Ordinal);
            for (var i = 0; i < _seedDefinitions.Count; i++)
            {
                var seed = _seedDefinitions[i];
                merged[seed.ProductId] = seed;
            }

            var orderedSources = _sources.OrderBy(s => s.Priority).ToArray();
            var succeededSources = 0;
            var failedSources = 0;

            for (var i = 0; i < orderedSources.Length; i++)
            {
                if (ct.IsCancellationRequested)
                    return OperationResult.Cancelled();

                try
                {
                    var items = await orderedSources[i].LoadProductsAsync(ct);
                    succeededSources++;
                    if (items == null) continue;
                    for (var j = 0; j < items.Count; j++)
                    {
                        var def = items[j];
                        if (def != null && !string.IsNullOrWhiteSpace(def.ProductId))
                            merged[def.ProductId] = def;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return OperationResult.Cancelled();
                }
                catch
                {
                    // Fault-isolated per source so offline/failed dynamic sources preserve local fallback definitions
                    failedSources++;
                }
            }

            if (succeededSources == 0 && merged.Count == 0)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);

            _byId.Clear();
            foreach (var kv in merged)
                _byId[kv.Key] = kv.Value;

            CatalogUpdated?.Invoke();
            return OperationResult.Completed(failedSources == 0 ? "synced" : "synced_degraded");
        }

        public async UniTask<OperationResult> RefreshStoreMetadataAsync(CancellationToken ct = default)
        {
            if (_metadataProvider == null)
                return OperationResult.Completed("metadata_fallback");

            var effectiveStoreId = !string.IsNullOrWhiteSpace(_storeId) ? _storeId : _metadataProvider.StoreId;
            var skus = new List<string>(_byId.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var def in _byId.Values)
            {
                var sku = def.ResolveStoreSku(effectiveStoreId);
                if (!string.IsNullOrWhiteSpace(sku) && seen.Add(sku))
                    skus.Add(sku);
            }

            if (skus.Count == 0)
                return OperationResult.Completed("no_skus");

            var res = await _metadataProvider.FetchProductsAsync(skus, ct);
            if (!res.Succeeded)
                return res.WithoutValue();

            ApplyStoreMetadata(res.Value);
            return OperationResult.Completed("hydrated");
        }

        private static string FormatFallbackPrice(double amount, string currencyCode)
        {
            var code = string.IsNullOrWhiteSpace(currencyCode) ? "USD" : currencyCode.ToUpperInvariant();
            switch (code)
            {
                case "USD":
                    return "$" + amount.ToString("0.00", CultureInfo.InvariantCulture);
                case "CNY":
                    return "¥" + amount.ToString("0.00", CultureInfo.InvariantCulture);
                case "EUR":
                    return "€" + amount.ToString("0.00", CultureInfo.InvariantCulture);
                case "GBP":
                    return "£" + amount.ToString("0.00", CultureInfo.InvariantCulture);
                case "JPY":
                    return "¥" + Math.Round(amount).ToString("0", CultureInfo.InvariantCulture);
                default:
                    return code + " " + amount.ToString("0.00", CultureInfo.InvariantCulture);
            }
        }
    }
}
