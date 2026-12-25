using System;
using System.Collections.Generic;
using HCGF.Contracts.Monetization;

namespace HCGF.Monetization.Purchases.Catalog
{
    public sealed class ProductCatalogSettings
    {
        public bool RequireRegisteredProducts { get; set; }
        public List<ProductDefinition> Products { get; set; } = new List<ProductDefinition>();
    }

    /// <summary>
    /// Product catalog mapping logical productIds to per-store SKUs (Apple / Google / WeChat Midas / Douyin)
    /// and product kinds (Consumable / NonConsumable / Subscription).
    /// When RequireRegisteredProducts is true, PurchaseService rejects unregistered productIds before dispatching to the store.
    /// </summary>
    public sealed class ProductCatalog : IProductCatalog
    {
        private readonly Dictionary<string, ProductDefinition> _byId =
            new Dictionary<string, ProductDefinition>(StringComparer.Ordinal);

        public bool RequireRegisteredProducts { get; set; }
        public IReadOnlyCollection<ProductDefinition> AllProducts => _byId.Values;

        public ProductCatalog(IEnumerable<ProductDefinition> definitions = null, bool requireRegisteredProducts = false)
        {
            RequireRegisteredProducts = requireRegisteredProducts;
            if (definitions == null) return;
            foreach (var def in definitions)
                Register(def);
        }

        public void Register(ProductDefinition definition)
        {
            if (definition != null && !string.IsNullOrWhiteSpace(definition.ProductId))
                _byId[definition.ProductId] = definition;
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
    }
}
