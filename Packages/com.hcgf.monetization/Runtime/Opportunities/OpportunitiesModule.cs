using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;

[assembly: HcgfModuleAssembly]

namespace HCGF.Monetization.Opportunities
{
    [HcgfModule(Id = "hcgf.monetization.opportunities", DisplayName = "HCGF Monetization Opportunities", Order = 130, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Monetization)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfProvidesCapability(typeof(IMonetizationOpportunityService))]
    internal sealed class OpportunitiesModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<OpportunityEvaluator>(r =>
            {
                r.TryResolve<IEnumerable<IOpportunityEligibilityRule>>(out var rules);
                return new OpportunityEvaluator(rules);
            });

            var settings = context.GetSettingsOrDefault<OpportunitiesSettings>();
            registrar.RegisterFactory<OpportunityContextBuilder>(r =>
            {
                r.TryResolve<IRewardedAdService>(out var rewarded);
                r.TryResolve<IPurchaseService>(out var purchases);
                r.TryResolve<IEntitlementQuery>(out var entitlements);
                r.TryResolve<IEconomyQueryPort>(out var economy);
                return new OpportunityContextBuilder(rewarded, purchases, entitlements, economy, settings.NoAdsEntitlementId);
            });

            registrar.RegisterFactory<IOpportunityExecutionStrategy>(r =>
            {
                var save = r.Resolve<ISaveService>();
                var claims = r.Resolve<ILocalClaimLedger>();
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new FreeOptionStrategy(save, claims, fulfill);
            });

            registrar.RegisterFactory<IOpportunityExecutionStrategy>(r =>
            {
                r.TryResolve<IEconomyExchangePort>(out var exchange);
                return new CurrencyExchangeOptionStrategy(OfferOptionKind.SoftCurrency, exchange);
            });

            registrar.RegisterFactory<IOpportunityExecutionStrategy>(r =>
            {
                r.TryResolve<IEconomyExchangePort>(out var exchange);
                return new CurrencyExchangeOptionStrategy(OfferOptionKind.HardCurrency, exchange);
            });

            registrar.RegisterFactory<MonetizationOpportunityOrchestrator>(r =>
            {
                var eval = r.Resolve<OpportunityEvaluator>();
                var builder = r.Resolve<OpportunityContextBuilder>();
                r.TryResolve<IEnumerable<IOpportunityExecutionStrategy>>(out var strategies);
                return new MonetizationOpportunityOrchestrator(eval, builder, strategies);
            });
            registrar.RegisterFactory<IMonetizationOpportunityService>(r => r.Resolve<MonetizationOpportunityOrchestrator>());
        }
    }
}
