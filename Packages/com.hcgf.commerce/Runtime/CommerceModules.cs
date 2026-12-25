using System.Collections.Generic;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Consent;
using HCGF.Commerce.Opportunities;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Time;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

[assembly: HcgfModuleAssembly]

namespace HCGF.Commerce
{
    [HcgfModule(Id = "hcgf.commerce.ads", DisplayName = "HCGF Commercial Ads", Order = 110, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Commerce)]
    [HcgfModuleSave(ConsentPrefsModel.Key, 1)]
    [HcgfModuleSave(FrozenQuoteLedgerModel.Key, 1)]
    [HcgfModuleSave(AdPolicyStateModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IAdMediationProvider))]
    [HcgfProvidesCapability(typeof(IConsentService))]
    [HcgfProvidesCapability(typeof(IAdService))]
    [HcgfProvidesCapability(typeof(ICommercialAdService))]
    internal sealed class CommercialAdsModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<ConsentPrefsModel, ISaveableModel>();
            registrar.RegisterFactory<LocalConsentService>(r =>
            {
                var model = r.Resolve<ConsentPrefsModel>();
                r.TryResolve<ISaveService>(out var save);
                return new LocalConsentService(model, save);
            });
            registrar.RegisterFactory<IConsentService>(r => r.Resolve<LocalConsentService>());
            registrar.RegisterSingletonAsSelfAnd<FrozenQuoteLedgerModel, ISaveableModel>();
            registrar.RegisterSingletonAsSelfAnd<AdPolicyStateModel, ISaveableModel>();
            registrar.RegisterSingleton<MonetizationOpportunityEvaluator>();
            registrar.RegisterFactory<CommercialAdService>(r =>
            {
                var prov = r.Resolve<IAdMediationProvider>();
                var save = r.Resolve<ISaveService>();
                var claims = r.Resolve<ILocalClaimLedger>();
                var quotes = r.Resolve<FrozenQuoteLedgerModel>();
                r.TryResolve<EntitlementLedgerModel>(out var ent);
                r.TryResolve<IConsentService>(out var consent);
                r.TryResolve<IClock>(out var clock);
                r.TryResolve<IEventBus>(out var bus);
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<IOperationTracer>(out var tracer);
                r.TryResolve<AdPolicyConfig>(out var policyCfg);
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                r.TryResolve<IEnumerable<IAttributionProvider>>(out var attrs);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<AdPolicyStateModel>(out var state);
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                r.TryResolve<IPlayerSession>(out var session);
                return new CommercialAdService(prov, save, claims, quotes, ent, consent, clock, bus, rc, tracer, policyCfg, fulfill, attrs, faults, state, scopes, session);
            });
            registrar.RegisterFactory<IAdService>(r => r.Resolve<CommercialAdService>());
            registrar.RegisterFactory<ICommercialAdService>(r => r.Resolve<CommercialAdService>());
            registrar.RegisterFactory<MonetizationOpportunityOrchestrator>(r =>
            {
                var eval = r.Resolve<MonetizationOpportunityEvaluator>();
                var save = r.Resolve<ISaveService>();
                var claims = r.Resolve<ILocalClaimLedger>();
                r.TryResolve<ICommercialAdService>(out var ads);
                r.TryResolve<IPurchaseService>(out var purchases);
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);

                System.Func<RewardSpec, string, HCGF.Kernel.Identity.OperationId, HCGF.Kernel.Results.OperationResult> grantDelegate = null;
                if (fulfill != null)
                {
                    grantDelegate = (reward, source, opId) =>
                    {
                        if (claims.HasClaimed(opId)) return HCGF.Kernel.Results.OperationResult.Completed(opId.Value);
                        using var batch = save.BeginBatch(SaveBucket.HotProgress);
                        if (!claims.TryReserveOnce(batch, opId)) return HCGF.Kernel.Results.OperationResult.Completed(opId.Value);
                        var g = fulfill.PrepareGrantLocal(batch, reward, source, opId);
                        if (!g.Succeeded) return g;
                        return save.Commit(batch).ToOperationResult(opId.Value);
                    };
                }
                return new MonetizationOpportunityOrchestrator(eval, ads, purchases, grantReward: grantDelegate);
            });
        }
    }

    [HcgfModule(Id = "hcgf.commerce.iap", DisplayName = "HCGF Dual-Protocol IAP", Order = 120, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Commerce)]
    [HcgfModuleSave(EntitlementLedgerModel.Key, 1)]
    [HcgfModuleSave(PendingOrderLedgerModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(IPlayerSession))]
    [HcgfRequiresCapability(typeof(IPurchaseChannel))]
    [HcgfRequiresCapability(typeof(IBffPurchaseClient))]
    [HcgfProvidesCapability(typeof(IPurchaseService))]
    internal sealed class CommercialIapModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<EntitlementLedgerModel, ISaveableModel>();
            registrar.RegisterSingletonAsSelfAnd<PendingOrderLedgerModel, ISaveableModel>();
            registrar.RegisterFactory<CommercialPurchaseService>(r =>
            {
                var channel = r.Resolve<IPurchaseChannel>();
                var bff = r.Resolve<IBffPurchaseClient>();
                var session = r.Resolve<IPlayerSession>();
                var save = r.Resolve<ISaveService>();
                var orders = r.Resolve<PendingOrderLedgerModel>();
                var ents = r.Resolve<EntitlementLedgerModel>();
                r.TryResolve<TwoPhaseCommercialReconciler>(out var reconciler);
                r.TryResolve<IEnumerable<IEntitlementRevocationHandler>>(out var revHandlers);
                r.TryResolve<IOperationTracer>(out var tracer);
                r.TryResolve<IEnumerable<IAttributionProvider>>(out var attrs);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                r.TryResolve<IConsentService>(out var consent);
                return new CommercialPurchaseService(channel, bff, session, save, orders, ents, reconciler, revHandlers, tracer, attrs, faults, rc, scopes, consent);
            });
            registrar.RegisterFactory<IPurchaseService>(r => r.Resolve<CommercialPurchaseService>());
        }
    }

    [HcgfModule(Id = "hcgf.commerce.cloud", DisplayName = "HCGF Cloud Save & Data Modes", Order = 130, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Commerce)]
    [HcgfRequiresCapability(typeof(IPlayerSession))]
    [HcgfRequiresCapability(typeof(ICloudSaveTransport))]
    [HcgfProvidesCapability(typeof(CloudSyncService))]
    internal sealed class CommercialCloudModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<CloudSyncService>(r =>
            {
                var transport = r.Resolve<ICloudSaveTransport>();
                var session = r.Resolve<IPlayerSession>();
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<ISaveBucketStore>(out var localStore);
                r.TryResolve<ISaveService>(out var save);
                return new CloudSyncService(transport, session, faults, localStore, save);
            });
        }
    }
}
