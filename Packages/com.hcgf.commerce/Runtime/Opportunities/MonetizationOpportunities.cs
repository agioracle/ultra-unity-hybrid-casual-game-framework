using System;
using System.Collections.Generic;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;

namespace HCGF.Commerce.Opportunities
{
    public enum OfferOptionKind : byte
    {
        Free = 0,
        RewardedAd = 1,
        SoftCurrency = 2,
        HardCurrency = 3,
        IapProduct = 4
    }

    public sealed class OpportunityOption
    {
        public string OptionId { get; }
        public OfferOptionKind Kind { get; }
        public string PlacementOrProductId { get; }
        public string CostItemId { get; }
        public long CostAmount { get; }
        public RewardSpec Reward { get; }

        public OpportunityOption(string optionId, OfferOptionKind kind, string placementOrProductId, RewardSpec reward = null, string costItemId = null, long costAmount = 0)
        {
            OptionId = optionId ?? string.Empty;
            Kind = kind;
            PlacementOrProductId = placementOrProductId ?? string.Empty;
            Reward = reward;
            CostItemId = costItemId ?? string.Empty;
            CostAmount = costAmount;
        }
    }

    public sealed class OpportunityContext
    {
        public string OpportunityId { get; set; }
        public int PlayerLevel { get; set; }
        public bool HasNoAdsEntitlement { get; set; }
        public bool AdReady { get; set; }
        public bool IapReady { get; set; }
        public Func<string, long> GetBalance { get; set; }
    }

    public readonly struct EvaluatedOption
    {
        public OpportunityOption Option { get; }
        public bool Eligible { get; }
        public string Reason { get; }

        public EvaluatedOption(OpportunityOption option, bool eligible, string reason)
        {
            Option = option;
            Eligible = eligible;
            Reason = reason ?? string.Empty;
        }
    }

    public interface IOpportunityEligibilityRule
    {
        string RuleName { get; }
        bool IsEligible(OpportunityContext ctx, OpportunityOption option, out string reason);
    }

    /// <summary>
    /// Decoupled monetization opportunity evaluator (e.g. Revive offering WatchAd vs SpendGems vs FreePass).
    /// Keeps game features agnostic of ad/IAP policy details.
    /// </summary>
    public sealed class MonetizationOpportunityEvaluator
    {
        private readonly List<IOpportunityEligibilityRule> _rules = new List<IOpportunityEligibilityRule>();

        public void AddRule(IOpportunityEligibilityRule rule)
        {
            if (rule != null) _rules.Add(rule);
        }

        public IReadOnlyList<EvaluatedOption> EvaluateOptions(OpportunityContext ctx, IReadOnlyList<OpportunityOption> candidates)
        {
            var results = new List<EvaluatedOption>(candidates?.Count ?? 0);
            if (ctx == null || candidates == null) return results;

            for (var i = 0; i < candidates.Count; i++)
            {
                var opt = candidates[i];
                var ok = true;
                var reason = "eligible";

                if (opt.Kind == OfferOptionKind.RewardedAd && !ctx.AdReady)
                {
                    ok = false;
                    reason = "ad_not_ready";
                }
                else if (opt.Kind == OfferOptionKind.IapProduct && !ctx.IapReady)
                {
                    ok = false;
                    reason = "iap_not_ready";
                }
                else if ((opt.Kind == OfferOptionKind.SoftCurrency || opt.Kind == OfferOptionKind.HardCurrency) &&
                         opt.CostAmount > 0 && ctx.GetBalance != null && ctx.GetBalance(opt.CostItemId) < opt.CostAmount)
                {
                    ok = false;
                    reason = "insufficient_balance";
                }

                if (ok)
                {
                    for (var r = 0; r < _rules.Count; r++)
                    {
                        if (!_rules[r].IsEligible(ctx, opt, out var ruleReason))
                        {
                            ok = false;
                            reason = $"{_rules[r].RuleName}:{ruleReason}";
                            break;
                        }
                    }
                }

                results.Add(new EvaluatedOption(opt, ok, reason));
            }
            return results;
        }
    }

    public sealed class AdPolicyConfig
    {
        public string PolicyVersion { get; set; } = "policy-v1";
        public int InterstitialCooldownSeconds { get; set; } = 60;
        public int PostRewardedCooldownSeconds { get; set; } = 45;
        public int InterstitialMaxPerSession { get; set; } = 10;
        public int InterstitialMaxPerDay { get; set; } = 30;
        public int MinLevelForInterstitial { get; set; } = 2;
        public bool RequireTutorialCompleted { get; set; } = true;
        public string NoAdsEntitlementId { get; set; } = "no_ads";
    }
}
