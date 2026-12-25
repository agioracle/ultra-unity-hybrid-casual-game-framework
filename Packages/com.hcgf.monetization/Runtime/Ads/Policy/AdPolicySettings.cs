using HCGF.Contracts.Config;

namespace HCGF.Monetization.Ads.Policy
{
    /// <summary>
    /// Decentralized per-module settings POCO for advertising policies, optionally overridden at runtime
    /// by IRemoteConfigService keys (ad.policy_version, ad.interstitial_cooldown_sec, etc.).
    /// </summary>
    public sealed class AdPolicySettings
    {
        public string PolicyVersion { get; set; } = "policy-v1";
        public int InterstitialCooldownSeconds { get; set; } = 60;
        public int PostRewardedCooldownSeconds { get; set; } = 45;
        public int InterstitialMaxPerSession { get; set; } = 10;
        public int InterstitialMaxPerDay { get; set; } = 30;
        public int MinLevelForInterstitial { get; set; } = 2;
        public bool RequireTutorialCompleted { get; set; } = true;
        public string NoAdsEntitlementId { get; set; } = "no_ads";

        public string ResolvePolicyVersion(IRemoteConfigService rc)
            => rc != null ? rc.GetString("ad.policy_version", PolicyVersion) : PolicyVersion;

        public int ResolveInterstitialCooldownSec(IRemoteConfigService rc)
            => rc != null ? rc.GetInt("ad.interstitial_cooldown_sec", InterstitialCooldownSeconds) : InterstitialCooldownSeconds;

        public int ResolvePostRewardedCooldownSec(IRemoteConfigService rc)
            => rc != null ? rc.GetInt("ad.post_rewarded_cooldown_sec", PostRewardedCooldownSeconds) : PostRewardedCooldownSeconds;

        public int ResolveMaxPerSession(IRemoteConfigService rc)
            => rc != null ? rc.GetInt("ad.max_per_session", InterstitialMaxPerSession) : InterstitialMaxPerSession;

        public int ResolveMaxPerDay(IRemoteConfigService rc)
            => rc != null ? rc.GetInt("ad.max_per_day", InterstitialMaxPerDay) : InterstitialMaxPerDay;

        public int ResolveMinLevel(IRemoteConfigService rc)
            => rc != null ? rc.GetInt("ad.min_level", MinLevelForInterstitial) : MinLevelForInterstitial;
    }
}
