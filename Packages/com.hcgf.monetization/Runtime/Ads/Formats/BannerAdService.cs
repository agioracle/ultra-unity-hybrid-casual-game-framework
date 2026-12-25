using System;
using HCGF.Contracts.Monetization;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Focused banner lifecycle controller that enforces NoAds entitlement suppression and
    /// automatically hides an active banner the instant NoAds is granted.
    /// </summary>
    public sealed class BannerAdService : IBannerAdService, IDisposable
    {
        private readonly AdPresentationCoordinator _presentation;
        private readonly IEntitlementQuery _entitlements;
        private readonly AdPolicySettings _settings;

        public bool IsVisible { get; private set; }

        public BannerAdService(
            AdPresentationCoordinator presentation,
            IEntitlementQuery entitlements = null,
            AdPolicySettings settings = null)
        {
            _presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
            _entitlements = entitlements;
            _settings = settings ?? new AdPolicySettings();
            if (_entitlements != null)
            {
                _entitlements.EntitlementChanged += OnEntitlementChanged;
                _entitlements.EntitlementsReloaded += OnEntitlementsReloaded;
            }
        }

        public bool TryShow(string placement = "banner_default")
        {
            if (HasNoAds() || !_presentation.CheckBaseReadiness("banner").IsReady)
            {
                Hide();
                return false;
            }
            if (_presentation.Provider is IBannerAdProvider banner)
            {
                IsVisible = banner.ShowBanner(placement ?? "banner_default");
                return IsVisible;
            }
            IsVisible = true;
            return true;
        }

        public void Hide()
        {
            IsVisible = false;
            if (_presentation.Provider is IBannerAdProvider banner)
                banner.HideBanner();
        }

        private bool HasNoAds()
            => _entitlements != null && _entitlements.HasEntitlement(_settings.NoAdsEntitlementId);

        private void OnEntitlementChanged(string entitlementId, bool isActive)
        {
            if (isActive && string.Equals(entitlementId, _settings.NoAdsEntitlementId, StringComparison.Ordinal))
                Hide();
        }

        private void OnEntitlementsReloaded()
        {
            if (IsVisible && HasNoAds())
                Hide();
        }

        public void Dispose()
        {
            if (_entitlements != null)
            {
                _entitlements.EntitlementChanged -= OnEntitlementChanged;
                _entitlements.EntitlementsReloaded -= OnEntitlementsReloaded;
            }
        }
    }
}
