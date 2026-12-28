using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Core.Revenue;
using HCGF.Runtime.Lifecycle;

[assembly: HcgfModuleAssembly]

namespace HCGF.Monetization.Core
{
    /// <summary>
    /// Shared monetization foundation providing durable Entitlements, crash-safe two-phase Fulfillment,
    /// consent-gated Revenue Attribution, and Transaction Fencing to Ads and Purchases.
    /// </summary>
    [HcgfModule(Id = "hcgf.monetization.core", DisplayName = "HCGF Monetization Core", Order = 105, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Monetization)]
    [HcgfModuleSave(EntitlementLedgerModel.Key, 1)]
    [HcgfModuleSave(PendingFulfillmentLedgerModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfProvidesCapability(typeof(IEntitlementQuery))]
    [HcgfProvidesCapability(typeof(EntitlementService))]
    [HcgfProvidesCapability(typeof(MonetizationFulfillmentService))]
    [HcgfProvidesCapability(typeof(RevenueAttributionBridge))]
    [HcgfProvidesCapability(typeof(MonetizationTransactionGuard))]
    internal sealed class MonetizationCoreModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<EntitlementLedgerModel, ISaveableModel, IEntitlementQuery>();
            registrar.RegisterSingletonAsSelfAnd<PendingFulfillmentLedgerModel, ISaveableModel>();

            registrar.RegisterFactory<EntitlementService>(r =>
            {
                var save = r.Resolve<ISaveService>();
                var ledger = r.Resolve<EntitlementLedgerModel>();
                r.TryResolve<IEnumerable<IEntitlementRevocationHandler>>(out var revHandlers);
                return new EntitlementService(save, ledger, revHandlers);
            });

            registrar.RegisterFactory<MonetizationFulfillmentService>(r =>
            {
                var save = r.Resolve<ISaveService>();
                var pending = r.Resolve<PendingFulfillmentLedgerModel>();
                var claims = r.Resolve<ILocalClaimLedger>();
                r.TryResolve<IRewardFulfillmentPort>(out var localFulfill);
                r.TryResolve<IPlayerSession>(out var session);
                if (!r.TryResolve<IRemoteRewardFulfillmentPort>(out var remoteFulfill) &&
                    r.TryResolve<IBffHttpClient>(out var bff) &&
                    session != null)
                {
                    remoteFulfill = new HttpRemoteRewardFulfillmentPort(bff, session);
                }
                return new MonetizationFulfillmentService(save, pending, claims, localFulfill, remoteFulfill, session);
            });

            registrar.RegisterFactory<RevenueAttributionBridge>(r =>
            {
                r.TryResolve<IConsentService>(out var consent);
                r.TryResolve<IEnumerable<IAttributionProvider>>(out var providers);
                return new RevenueAttributionBridge(consent, providers);
            });

            registrar.RegisterFactory<MonetizationTransactionGuard>(r =>
            {
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                r.TryResolve<IPlayerSession>(out var session);
                return new MonetizationTransactionGuard(scopes, session);
            });
        }
    }
}
