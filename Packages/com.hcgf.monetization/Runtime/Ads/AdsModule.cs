using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Time;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Core.Revenue;

[assembly: HcgfModuleAssembly]

namespace HCGF.Monetization.Ads
{
    [HcgfModule(Id = "hcgf.monetization.ads", DisplayName = "HCGF Advertising (IAA)", Order = 110, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Monetization)]
    [HcgfModuleSave(FrozenQuoteLedgerModel.Key, 1)]
    [HcgfModuleSave(AdPolicyStateModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IAdMediationProvider))]
    [HcgfRequiresCapability(typeof(MonetizationFulfillmentService))]
    [HcgfProvidesCapability(typeof(IInterstitialAdService))]
    [HcgfProvidesCapability(typeof(IRewardedAdService))]
    [HcgfProvidesCapability(typeof(IBannerAdService))]
    [HcgfProvidesCapability(typeof(IAdService))]
    [HcgfProvidesCapability(typeof(IAds))]
    internal sealed class AdsModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<AdPolicySettings>();
            registrar.RegisterInstance(settings);

            registrar.RegisterSingletonAsSelfAnd<FrozenQuoteLedgerModel, ISaveableModel>();
            registrar.RegisterSingletonAsSelfAnd<AdPolicyStateModel, ISaveableModel>();

            registrar.RegisterFactory<AdFrequencyTracker>(r =>
            {
                var save = r.Resolve<ISaveService>();
                var state = r.Resolve<AdPolicyStateModel>();
                r.TryResolve<IClock>(out var clock);
                r.TryResolve<IPlayerSession>(out var session);
                return new AdFrequencyTracker(save, state, clock, session);
            });

            registrar.RegisterFactory<AdPresentationCoordinator>(r =>
            {
                var provider = r.Resolve<IAdMediationProvider>();
                r.TryResolve<IPrivacy>(out var consent);
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<IEventBus>(out var bus);
                r.TryResolve<MonetizationTransactionGuard>(out var guard);
                r.TryResolve<RevenueAttributionBridge>(out var rev);
                return new AdPresentationCoordinator(provider, consent, rc, faults, bus, guard, rev);
            });

            registrar.RegisterFactory<AdPolicyPipeline>(r =>
            {
                var cfg = r.Resolve<AdPolicySettings>();
                var freq = r.Resolve<AdFrequencyTracker>();
                var provider = r.Resolve<IAdMediationProvider>();
                r.TryResolve<IEntitlementQuery>(out var ent);
                r.TryResolve<IPrivacy>(out var consent);
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<INetworkStatus>(out var netStatus);
                r.TryResolve<IClock>(out var clock);
                r.TryResolve<IAdContextProvider>(out var ctxProvider);
                r.TryResolve<IEnumerable<IAdPolicyRule>>(out var customRules);

                var allRules = new List<IAdPolicyRule>(
                    AdPolicyPipeline.CreateDefaultInterstitialRules(cfg, freq, provider, ent, consent, rc, faults, netStatus));
                if (customRules != null)
                {
                    foreach (var rule in customRules)
                        if (rule != null) allRules.Add(rule);
                }
                return new AdPolicyPipeline(cfg, allRules, rc, clock, ctxProvider);
            });

            registrar.RegisterFactory<InterstitialAdService>(r => new InterstitialAdService(
                r.Resolve<AdPolicyPipeline>(),
                r.Resolve<AdPresentationCoordinator>(),
                r.Resolve<AdFrequencyTracker>()));
            registrar.RegisterFactory<IInterstitialAdService>(r => r.Resolve<InterstitialAdService>());

            registrar.RegisterFactory<RewardedAdService>(r =>
            {
                var pres = r.Resolve<AdPresentationCoordinator>();
                var save = r.Resolve<ISaveService>();
                var claims = r.Resolve<ILocalClaimLedger>();
                var quotes = r.Resolve<FrozenQuoteLedgerModel>();
                var fulfill = r.Resolve<MonetizationFulfillmentService>();
                var freq = r.Resolve<AdFrequencyTracker>();
                var cfg = r.Resolve<AdPolicySettings>();
                r.TryResolve<IRemoteConfigService>(out var rc);
                r.TryResolve<IOperationTracer>(out var tracer);
                return new RewardedAdService(pres, save, claims, quotes, fulfill, freq, cfg, rc, tracer);
            });
            registrar.RegisterFactory<IRewardedAdService>(r => r.Resolve<RewardedAdService>());

            registrar.RegisterFactory<BannerAdService>(r =>
            {
                var pres = r.Resolve<AdPresentationCoordinator>();
                var cfg = r.Resolve<AdPolicySettings>();
                r.TryResolve<IEntitlementQuery>(out var ent);
                return new BannerAdService(pres, ent, cfg);
            });
            registrar.RegisterFactory<IBannerAdService>(r => r.Resolve<BannerAdService>());

            registrar.RegisterFactory<AdServiceFacade>(r =>
            {
                r.TryResolve<HCGF.Runtime.Lifecycle.LifecycleScopeRegistry>(out var scopes);
                return new AdServiceFacade(
                    r.Resolve<IInterstitialAdService>(),
                    r.Resolve<IRewardedAdService>(),
                    r.Resolve<IBannerAdService>(),
                    scopes);
            });
            registrar.RegisterFactory<IAdService>(r => r.Resolve<AdServiceFacade>());
            registrar.RegisterFactory<IAds>(r => r.Resolve<AdServiceFacade>());

            registrar.RegisterFactory<IOpportunityExecutionStrategy>(r =>
                new RewardedAdOpportunityStrategy(r.Resolve<IRewardedAdService>()));
        }
    }
}
