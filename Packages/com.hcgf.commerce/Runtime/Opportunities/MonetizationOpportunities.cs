using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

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

    /// <summary>
    /// Executes an evaluated MonetizationOpportunity option against CommercialAdService,
    /// CommercialPurchaseService, or economy spend/grant delegates so game features never
    /// branch directly on ad/IAP/currency fulfillment mechanics.
    /// </summary>
    public sealed class MonetizationOpportunityOrchestrator
    {
        private readonly MonetizationOpportunityEvaluator _evaluator;
        private readonly ICommercialAdService _ads;
        private readonly IPurchaseService _purchases;
        private readonly Func<string, long, OperationId, OperationResult> _spendCurrency;
        private readonly Func<RewardSpec, string, OperationId, OperationResult> _grantReward;
        private readonly Func<OpportunityOption, OperationId, OperationResult> _atomicCurrencyExchange;

        public MonetizationOpportunityOrchestrator(
            MonetizationOpportunityEvaluator evaluator,
            ICommercialAdService ads = null,
            IPurchaseService purchases = null,
            Func<string, long, OperationId, OperationResult> spendCurrency = null,
            Func<RewardSpec, string, OperationId, OperationResult> grantReward = null,
            Func<OpportunityOption, OperationId, OperationResult> atomicCurrencyExchange = null)
        {
            _evaluator = evaluator ?? new MonetizationOpportunityEvaluator();
            _ads = ads;
            _purchases = purchases;
            _spendCurrency = spendCurrency;
            _grantReward = grantReward;
            _atomicCurrencyExchange = atomicCurrencyExchange;
        }

        public IReadOnlyList<EvaluatedOption> Evaluate(OpportunityContext ctx, IReadOnlyList<OpportunityOption> candidates)
            => _evaluator.EvaluateOptions(ctx, candidates);

        public async UniTask<OperationResult> ExecuteOptionAsync(
            OpportunityOption option,
            OperationId operationId,
            CancellationToken ct = default)
        {
            if (option == null) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (!operationId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);

            switch (option.Kind)
            {
                case OfferOptionKind.Free:
                    if (_grantReward != null && option.Reward != null)
                        return _grantReward(option.Reward, "opportunity:free:" + option.OptionId, operationId);
                    return OperationResult.Completed(operationId.Value);

                case OfferOptionKind.RewardedAd:
                    if (_ads == null) return OperationResult.Unavailable(ErrorCode.NotReady);
                    if (option.Reward != null && option.Reward.Items.Count == 1)
                    {
                        var first = option.Reward.Items[0];
                        return await _ads.ShowQuotedRewardedAsync(
                            option.PlacementOrProductId, operationId, first.ItemId, first.Amount, 100, 0, ct);
                    }
                    if (option.Reward != null && option.Reward.Items.Count > 1 && _grantReward != null)
                    {
                        var rewardSpec = option.Reward;
                        return await _ads.ShowRewardedAsync(option.PlacementOrProductId, operationId, batch =>
                        {
                            // Multi-item rewarded ad bundle: fulfill via injected reward delegate / port
                            return _grantReward(rewardSpec, "opportunity:ad:" + option.OptionId, operationId).Succeeded;
                        }, ct);
                    }
                    return await _ads.ShowRewardedAsync(option.PlacementOrProductId, operationId, null, ct);

                case OfferOptionKind.IapProduct:
                    if (_purchases == null) return OperationResult.Unavailable(ErrorCode.NotReady);
                    return await _purchases.PurchaseAsync(option.PlacementOrProductId, ct);

                case OfferOptionKind.SoftCurrency:
                case OfferOptionKind.HardCurrency:
                    if (_atomicCurrencyExchange != null)
                        return _atomicCurrencyExchange(option, operationId);
                    if (_spendCurrency == null) return OperationResult.Unavailable(ErrorCode.NotReady);
                    var spend = _spendCurrency(option.CostItemId, option.CostAmount, operationId);
                    if (!spend.Succeeded) return spend;
                    if (_grantReward != null && option.Reward != null)
                        return _grantReward(option.Reward, "opportunity:currency:" + option.OptionId, operationId);
                    return OperationResult.Completed(operationId.Value);

                default:
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);
            }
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
