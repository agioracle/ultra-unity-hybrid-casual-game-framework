using System;
using System.Collections.Generic;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Kernel.Time;

namespace HCGF.Monetization.Ads.Policy
{
    /// <summary>
    /// Composable, explainable ad decision pipeline executing built-in and custom IAdPolicyRules
    /// in deterministic Order to produce an auditable AdDecisionTrace.
    /// </summary>
    public sealed class AdPolicyPipeline : IDisposable
    {
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly IClock _clock;
        private readonly IAdContextProvider _contextProvider;
        private readonly List<IAdPolicyRule> _rules;

        public AdDecisionTrace LastDecisionTrace { get; private set; }

        public AdPolicyPipeline(
            AdPolicySettings settings,
            IEnumerable<IAdPolicyRule> rules,
            IRemoteConfigService remoteConfig = null,
            IClock clock = null,
            IAdContextProvider contextProvider = null)
        {
            _settings = settings ?? new AdPolicySettings();
            _remoteConfig = remoteConfig;
            _clock = clock;
            _contextProvider = contextProvider;
            _rules = rules == null ? new List<IAdPolicyRule>() : new List<IAdPolicyRule>(rules);
            _rules.Sort((a, b) => a.Order.CompareTo(b.Order));

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace = FormatLastDecisionTrace;
#endif
        }

        public void AddRule(IAdPolicyRule rule)
        {
            if (rule == null) return;
            _rules.Add(rule);
            _rules.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        public AdDecisionTrace Evaluate(in AdPlacementContext context, bool isShowingAd)
        {
            var policyVersion = _settings.ResolvePolicyVersion(_remoteConfig);
            var usedDefaultContext = _contextProvider == null && (!context.PlayerLevel.HasValue || !context.TutorialCompleted.HasValue);
            var level = context.PlayerLevel ?? _contextProvider?.PlayerLevel ?? 1;
            var tutorialDone = context.TutorialCompleted ?? _contextProvider?.TutorialCompleted ?? false;
            var monoMs = _clock?.MonotonicMilliseconds ?? 0L;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;

            var input = new AdPolicyEvaluationInput(context, policyVersion, level, tutorialDone, isShowingAd, monoMs, utcMs);
            var steps = new List<AdDecisionStep>(_rules.Count);
            var allowed = true;

            for (var i = 0; i < _rules.Count; i++)
            {
                var step = _rules[i].Evaluate(in input);
                if (usedDefaultContext && !step.Passed &&
                    (string.Equals(step.RuleName, "TutorialCompleted", StringComparison.Ordinal) ||
                     string.Equals(step.RuleName, "MinLevel", StringComparison.Ordinal)))
                {
                    step = new AdDecisionStep(step.RuleName, step.Passed, step.Detail + " (default: no IAdContextProvider)");
                }
                steps.Add(step);
                if (!step.Passed) allowed = false;
            }

            var trace = new AdDecisionTrace(context.Opportunity, context.Placement, policyVersion, allowed, steps);
            LastDecisionTrace = trace;
            return trace;
        }

        public void Dispose()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace = null;
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IReadOnlyList<string> FormatLastDecisionTrace()
        {
            var t = LastDecisionTrace;
            if (t == null) return Array.Empty<string>();
            var lines = new List<string>(t.Steps.Count + 1)
            {
                $"[{t.PolicyVersion}] {t.Opportunity}/{t.Placement} -> {(t.Allowed ? "ALLOWED" : "BLOCKED")}"
            };
            for (var i = 0; i < t.Steps.Count; i++)
            {
                var s = t.Steps[i];
                lines.Add($"  [{(s.Passed ? "PASS" : "FAIL")}] {s.RuleName}: {s.Detail}");
            }
            return lines;
        }
#endif

        public static IReadOnlyList<IAdPolicyRule> CreateDefaultInterstitialRules(
            AdPolicySettings settings,
            AdFrequencyTracker frequency,
            IAdMediationProvider provider,
            IEntitlementQuery entitlements = null,
            IPrivacy consent = null,
            IRemoteConfigService remoteConfig = null,
            ISimulationFaultSource faults = null,
            INetworkStatus networkStatus = null)
        {
            var cfg = settings ?? new AdPolicySettings();
            return new IAdPolicyRule[]
            {
                new EmergencyKillSwitchRule(remoteConfig),
                new NetworkOnlineRule(faults, networkStatus),
                new PrivacyConsentRule(consent),
                new NoAdsEntitlementRule(entitlements, cfg),
                new TutorialCompletedRule(cfg),
                new MinPlayerLevelRule(cfg, remoteConfig),
                new ReentrancyRule(),
                new InterstitialCooldownRule(frequency, cfg, remoteConfig),
                new PostRewardedCooldownRule(frequency, cfg, remoteConfig),
                new SessionCapRule(frequency, cfg, remoteConfig),
                new DailyCapRule(frequency, cfg, remoteConfig),
                new ProviderReadinessRule(provider, "interstitial")
            };
        }
    }

    public sealed class EmergencyKillSwitchRule : IAdPolicyRule
    {
        private readonly IRemoteConfigService _rc;
        public string RuleName => "EmergencySwitch";
        public int Order => 10;
        public EmergencyKillSwitchRule(IRemoteConfigService rc) => _rc = rc;
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
            => new AdDecisionStep(RuleName, _rc == null || !_rc.IsEmergencyStopped("kill_ads"), "kill_ads");
    }

    public sealed class NetworkOnlineRule : IAdPolicyRule
    {
        private readonly ISimulationFaultSource _faults;
        private readonly INetworkStatus _networkStatus;
        public string RuleName => "NetworkOnline";
        public int Order => 20;
        public NetworkOnlineRule(ISimulationFaultSource faults, INetworkStatus networkStatus = null)
        {
            _faults = faults;
            _networkStatus = networkStatus;
        }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var simOffline = _faults != null && _faults.IsActive && _faults.Current.SimulateOffline;
            var deviceOffline = _networkStatus != null && !_networkStatus.IsOnline;
            var online = !simOffline && !deviceOffline;
            var detail = simOffline ? "simulated_offline"
                : deviceOffline ? "device_offline"
                : (_networkStatus != null ? _networkStatus.Reachability.ToString() : "online");
            return new AdDecisionStep(RuleName, online, detail);
        }
    }

    public sealed class PrivacyConsentRule : IAdPolicyRule
    {
        private readonly IPrivacy _consent;
        public string RuleName => "PrivacyConsent";
        public int Order => 30;
        public PrivacyConsentRule(IPrivacy consent) => _consent = consent;
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
            => new AdDecisionStep(RuleName, _consent != null && _consent.AllowsThirdPartySdks, _consent?.CurrentState.ToString() ?? "MissingConsentService");
    }

    public sealed class NoAdsEntitlementRule : IAdPolicyRule
    {
        private readonly IEntitlementQuery _entitlements;
        private readonly AdPolicySettings _settings;
        public string RuleName => "NoAdsEntitlement";
        public int Order => 40;
        public NoAdsEntitlementRule(IEntitlementQuery entitlements, AdPolicySettings settings) { _entitlements = entitlements; _settings = settings; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
            => new AdDecisionStep(RuleName, _entitlements == null || !_entitlements.HasEntitlement(_settings.NoAdsEntitlementId), _settings.NoAdsEntitlementId);
    }

    public sealed class TutorialCompletedRule : IAdPolicyRule
    {
        private readonly AdPolicySettings _settings;
        public string RuleName => "TutorialCompleted";
        public int Order => 50;
        public TutorialCompletedRule(AdPolicySettings settings) => _settings = settings;
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
            => new AdDecisionStep(RuleName, !_settings.RequireTutorialCompleted || input.TutorialCompleted, input.TutorialCompleted ? "completed" : "tutorial_active");
    }

    public sealed class MinPlayerLevelRule : IAdPolicyRule
    {
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _rc;
        public string RuleName => "MinLevel";
        public int Order => 60;
        public MinPlayerLevelRule(AdPolicySettings settings, IRemoteConfigService rc) { _settings = settings; _rc = rc; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var min = _settings.ResolveMinLevel(_rc);
            return new AdDecisionStep(RuleName, input.PlayerLevel >= min, $"level={input.PlayerLevel}>={min}");
        }
    }

    public sealed class ReentrancyRule : IAdPolicyRule
    {
        public string RuleName => "Reentrancy";
        public int Order => 70;
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
            => new AdDecisionStep(RuleName, !input.IsShowingAd, input.IsShowingAd ? "busy" : "idle");
    }

    public sealed class InterstitialCooldownRule : IAdPolicyRule
    {
        private readonly AdFrequencyTracker _freq;
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _rc;
        public string RuleName => "Cooldown";
        public int Order => 80;
        public InterstitialCooldownRule(AdFrequencyTracker freq, AdPolicySettings settings, IRemoteConfigService rc) { _freq = freq; _settings = settings; _rc = rc; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var sec = _settings.ResolveInterstitialCooldownSec(_rc);
            return new AdDecisionStep(RuleName, _freq.IsInterstitialCooldownSatisfied(input.MonotonicNowMs, input.UtcNowMs, sec), $"cooldownSec={sec}");
        }
    }

    public sealed class PostRewardedCooldownRule : IAdPolicyRule
    {
        private readonly AdFrequencyTracker _freq;
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _rc;
        public string RuleName => "PostRewardedCooldown";
        public int Order => 90;
        public PostRewardedCooldownRule(AdFrequencyTracker freq, AdPolicySettings settings, IRemoteConfigService rc) { _freq = freq; _settings = settings; _rc = rc; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var sec = _settings.ResolvePostRewardedCooldownSec(_rc);
            return new AdDecisionStep(RuleName, _freq.IsPostRewardedCooldownSatisfied(input.MonotonicNowMs, input.UtcNowMs, sec), $"postRewardedSec={sec}");
        }
    }

    public sealed class SessionCapRule : IAdPolicyRule
    {
        private readonly AdFrequencyTracker _freq;
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _rc;
        public string RuleName => "SessionCap";
        public int Order => 100;
        public SessionCapRule(AdFrequencyTracker freq, AdPolicySettings settings, IRemoteConfigService rc) { _freq = freq; _settings = settings; _rc = rc; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var max = _settings.ResolveMaxPerSession(_rc);
            var cur = _freq.SessionInterstitialCount;
            return new AdDecisionStep(RuleName, cur < max, $"{cur}/{max}");
        }
    }

    public sealed class DailyCapRule : IAdPolicyRule
    {
        private readonly AdFrequencyTracker _freq;
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _rc;
        public string RuleName => "DailyCap";
        public int Order => 110;
        public DailyCapRule(AdFrequencyTracker freq, AdPolicySettings settings, IRemoteConfigService rc) { _freq = freq; _settings = settings; _rc = rc; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var max = _settings.ResolveMaxPerDay(_rc);
            var cur = _freq.GetDailyInterstitialCount(input.UtcNowMs);
            return new AdDecisionStep(RuleName, cur < max, $"{cur}/{max}");
        }
    }

    public sealed class ProviderReadinessRule : IAdPolicyRule
    {
        private readonly IAdMediationProvider _provider;
        private readonly string _operation;
        public string RuleName => "ProviderReadiness";
        public int Order => 120;
        public ProviderReadinessRule(IAdMediationProvider provider, string operation) { _provider = provider; _operation = operation; }
        public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
        {
            var ready = _provider.CheckReadiness(_operation);
            return new AdDecisionStep(RuleName, ready.IsReady, ready.Status.ToString());
        }
    }
}
