using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;

namespace HCGF.Monetization.Opportunities
{
    public sealed class OpportunitiesSettings
    {
        public string NoAdsEntitlementId { get; set; } = "no_ads";
    }

    /// <summary>
    /// Auto-enriches a lightweight gameplay OpportunityRequest with live readiness &amp; dual-ledger balance queries
    /// from optional Rewarded Ads, IAP, Entitlements, and Economy contracts so gameplay features stay
    /// 100% agnostic of monetization internals.
    /// </summary>
    public sealed class OpportunityContextBuilder
    {
        private readonly IRewardedAdService _rewarded;
        private readonly IPurchaseService _purchases;
        private readonly IEntitlementQuery _entitlements;
        private readonly IEconomyQueryPort _economy;
        private readonly string _noAdsEntitlementId;

        public OpportunityContextBuilder(
            IRewardedAdService rewarded = null,
            IPurchaseService purchases = null,
            IEntitlementQuery entitlements = null,
            IEconomyQueryPort economy = null,
            string noAdsEntitlementId = "no_ads")
        {
            _rewarded = rewarded;
            _purchases = purchases;
            _entitlements = entitlements;
            _economy = economy;
            _noAdsEntitlementId = string.IsNullOrWhiteSpace(noAdsEntitlementId) ? "no_ads" : noAdsEntitlementId;
        }

        public OpportunityContext Build(OpportunityRequest request)
        {
            return new OpportunityContext
            {
                OpportunityId = request.OpportunityId,
                PlayerLevel = request.PlayerLevel,
                HasNoAdsEntitlement = _entitlements != null && _entitlements.HasEntitlement(_noAdsEntitlementId),
                AdReady = _rewarded != null && _rewarded.CheckReadiness("rewarded").IsReady,
                IapReady = _purchases != null && _purchases.CheckReadiness("purchase").IsReady,
                GetBalance = _economy != null ? (System.Func<string, long>)(id => _economy.GetTotal(id)) : null,
                GetDualBalance = _economy != null ? (System.Func<string, DualBalance>)(id => _economy.GetBalance(id)) : null
            };
        }
    }
}
