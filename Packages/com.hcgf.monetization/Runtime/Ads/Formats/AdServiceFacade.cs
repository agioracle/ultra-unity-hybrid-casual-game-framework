using System;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Thin zero-logic facade grouping Interstitial, Rewarded, and Banner services for callers
    /// that prefer a single IAdService dependency.
    /// </summary>
    public sealed class AdServiceFacade : IAdService
    {
        public IInterstitialAdService Interstitial { get; }
        public IRewardedAdService Rewarded { get; }
        public IBannerAdService Banner { get; }

        public AdServiceFacade(
            IInterstitialAdService interstitial,
            IRewardedAdService rewarded,
            IBannerAdService banner)
        {
            Interstitial = interstitial ?? throw new ArgumentNullException(nameof(interstitial));
            Rewarded = rewarded ?? throw new ArgumentNullException(nameof(rewarded));
            Banner = banner ?? throw new ArgumentNullException(nameof(banner));
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => string.Equals(operation, "interstitial", StringComparison.OrdinalIgnoreCase)
                ? Interstitial.CheckReadiness(operation)
                : Rewarded.CheckReadiness(operation);
    }
}
