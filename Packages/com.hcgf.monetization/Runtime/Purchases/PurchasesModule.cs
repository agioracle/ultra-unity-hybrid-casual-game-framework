using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Save;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Core.Revenue;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Monetization.Purchases.Gateways;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Monetization.Purchases.Services;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace HCGF.Monetization.Purchases
{
    [HcgfModule(Id = "hcgf.monetization.iap", DisplayName = "HCGF Dual-Protocol IAP", Order = 120, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Monetization)]
    [HcgfModuleSave(PendingOrderLedgerModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(IPlayerSession))]
    [HcgfRequiresCapability(typeof(IPurchaseChannel))]
    [HcgfRequiresCapability(typeof(IPurchaseVerificationGateway))]
    [HcgfRequiresCapability(typeof(EntitlementService))]
    [HcgfRequiresCapability(typeof(MonetizationFulfillmentService))]
    [HcgfProvidesCapability(typeof(IProductCatalog))]
    [HcgfProvidesCapability(typeof(IPurchaseOrderQuery))]
    [HcgfProvidesCapability(typeof(IPurchaseService))]
    [HcgfProvidesCapability(typeof(IStore))]
    internal sealed class PurchasesModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var offline = context.IsDevelopmentBuild &&
                context.GetSettingsOrDefault<PurchaseGatewaySettings>().OfflineDevelopmentCatalog;
            var catSettings = context.GetSettingsOrDefault<ProductCatalogSettings>();
            registrar.RegisterFactory<ProductCatalog>(r =>
            {
                var allSources = new List<IProductCatalogSource>();
                var hasBffSource = false;
                if (r.TryResolve<IEnumerable<IProductCatalogSource>>(out var registeredSources) && registeredSources != null)
                {
                    foreach (var s in registeredSources)
                    {
                        if (s == null) continue;
                        allSources.Add(s);
                        if (s is BffProductCatalogSource) hasBffSource = true;
                    }
                }
                if (!offline && !hasBffSource && r.TryResolve<IHttpService>(out var http))
                    allSources.Add(new BffProductCatalogSource(http));

                r.TryResolve<IStoreProductMetadataProvider>(out var metaProvider);
                r.TryResolve<IPurchaseChannel>(out var channel);
                if (metaProvider == null)
                    metaProvider = channel as IStoreProductMetadataProvider;
                return new ProductCatalog(
                    catSettings.Products,
                    catSettings.RequireRegisteredProducts,
                    allSources,
                    metaProvider,
                    channel?.StoreId);
            });
            registrar.RegisterFactory<IProductCatalog>(r => r.Resolve<ProductCatalog>());
            registrar.RegisterFactory<IBootStep>(r => new ProductCatalogBootStep(r.Resolve<IProductCatalog>()));
            registrar.RegisterFactory<IBootStep>(r =>
            {
                BffRevocationSyncService sync = null;
                if (!offline && r.TryResolve<IBffHttpClient>(out var bff))
                    sync = new BffRevocationSyncService(bff, r.Resolve<IPlayerSession>(), r.Resolve<IPurchaseService>());
                return new BffRevocationSyncBootStep(sync);
            });

            registrar.RegisterSingletonAsSelfAnd<PendingOrderLedgerModel, ISaveableModel, IPurchaseOrderQuery>();

            registrar.RegisterFactory<PurchaseOrderProcessor>(r =>
            {
                var channel = r.Resolve<IPurchaseChannel>();
                var gateway = r.Resolve<IPurchaseVerificationGateway>();
                var save = r.Resolve<ISaveService>();
                var orders = r.Resolve<PendingOrderLedgerModel>();
                var entitlements = r.Resolve<EntitlementService>();
                var fulfillment = r.Resolve<MonetizationFulfillmentService>();
                r.TryResolve<MonetizationTransactionGuard>(out var guard);
                r.TryResolve<RevenueAttributionBridge>(out var rev);
                r.TryResolve<IOperationTracer>(out var tracer);
                r.TryResolve<IProductCatalog>(out var catalog);
                return new PurchaseOrderProcessor(channel, gateway, save, orders, entitlements, fulfillment, guard, rev, tracer, catalog);
            });

            registrar.RegisterFactory<PurchaseService>(r =>
            {
                var channel = r.Resolve<IPurchaseChannel>();
                var gateway = r.Resolve<IPurchaseVerificationGateway>();
                var session = r.Resolve<IPlayerSession>();
                var save = r.Resolve<ISaveService>();
                var orders = r.Resolve<PendingOrderLedgerModel>();
                var proc = r.Resolve<PurchaseOrderProcessor>();
                var entitlements = r.Resolve<EntitlementService>();
                var fulfillment = r.Resolve<MonetizationFulfillmentService>();
                r.TryResolve<MonetizationTransactionGuard>(out var guard);
                r.TryResolve<IProductCatalog>(out var catalog);
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<IOperationTracer>(out var tracer);
                return new PurchaseService(channel, gateway, session, save, orders, proc, entitlements, fulfillment, guard, catalog, rc, faults, tracer);
            });
            registrar.RegisterFactory<IPurchaseService>(r => r.Resolve<PurchaseService>());
            registrar.RegisterFactory<IStore>(r =>
            {
                r.TryResolve<IEntitlementQuery>(out var ent);
                r.TryResolve<HCGF.Runtime.Lifecycle.LifecycleScopeRegistry>(out var scopes);
                return new StoreFacade(r.Resolve<IPurchaseService>(), r.Resolve<IProductCatalog>(), ent, scopes);
            });

            registrar.RegisterFactory<IOpportunityExecutionStrategy>(r =>
                new IapOpportunityStrategy(r.Resolve<IPurchaseService>()));
        }
    }
}
