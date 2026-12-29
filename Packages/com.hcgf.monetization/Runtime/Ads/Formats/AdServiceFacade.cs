using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Thin facade implementing both IAdService (L1) and IAds (L0) over Interstitial,
    /// Rewarded, and Banner services with automatic OperationId composition and frozen quotes.
    /// </summary>
    public sealed class AdServiceFacade : IAdService, IAds
    {
        public IInterstitialAdService Interstitial { get; }
        public IRewardedAdService Rewarded { get; }
        public IBannerAdService Banner { get; }
        public IAdService Advanced => this;

        public bool IsRewardedReady => Rewarded.CheckReadiness("rewarded").IsReady;
        public bool IsInterstitialReady => Interstitial.CheckReadiness("interstitial").IsReady;
        public bool IsBannerVisible => Banner.IsVisible;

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

        public UniTask<OperationResult> ShowRewardedAsync(string placement, RewardSpec reward = null, CancellationToken ct = default)
        {
            var safePlacement = string.IsNullOrWhiteSpace(placement) ? "rewarded_default" : placement.Trim();
            var opId = OperationId.Compose("ad", Guid.NewGuid().ToString("N"));
            var req = new RewardedAdRequest(safePlacement, opId, reward);
            return Rewarded.ShowQuotedAsync(req, ct);
        }

        public UniTask<OperationResult> TryShowInterstitialAsync(string placement, string opportunity = null, CancellationToken ct = default)
        {
            var safePlacement = string.IsNullOrWhiteSpace(placement) ? "interstitial_default" : placement.Trim();
            var safeOpportunity = string.IsNullOrWhiteSpace(opportunity) ? safePlacement : opportunity.Trim();
            return Interstitial.TryShowAsync(new AdPlacementContext(safeOpportunity, safePlacement), ct);
        }

        public bool ShowBanner(string placement = "banner_default")
            => Banner.TryShow(string.IsNullOrWhiteSpace(placement) ? "banner_default" : placement.Trim());

        public void HideBanner() => Banner.Hide();
    }
}
