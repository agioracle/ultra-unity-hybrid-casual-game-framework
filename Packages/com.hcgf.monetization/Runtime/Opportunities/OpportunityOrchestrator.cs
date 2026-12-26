using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Opportunities
{
    public sealed class OpportunityEvaluator
    {
        private readonly List<IOpportunityEligibilityRule> _rules = new List<IOpportunityEligibilityRule>();

        public OpportunityEvaluator(IEnumerable<IOpportunityEligibilityRule> rules = null)
        {
            if (rules == null) return;
            foreach (var r in rules)
                if (r != null) _rules.Add(r);
        }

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
                         opt.CostAmount > 0)
                {
                    if (ctx.GetDualBalance != null)
                    {
                        var bal = ctx.GetDualBalance(opt.CostItemId);
                        var avail = opt.CostSpendOrder == SpendOrder.FreeOnly ? bal.Free
                            : opt.CostSpendOrder == SpendOrder.PaidOnly ? bal.Paid
                            : bal.Total;
                        if (avail < opt.CostAmount)
                        {
                            ok = false;
                            reason = "insufficient_balance";
                        }
                    }
                    else if (ctx.GetBalance != null)
                    {
                        if (ctx.GetBalance(opt.CostItemId) < opt.CostAmount)
                        {
                            ok = false;
                            reason = "insufficient_balance";
                        }
                    }
                    else
                    {
                        ok = false;
                        reason = "economy_unavailable";
                    }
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

    public sealed class FreeOptionStrategy : IOpportunityExecutionStrategy
    {
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _fulfillment;

        public OfferOptionKind SupportedKind => OfferOptionKind.Free;

        public FreeOptionStrategy(ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort fulfillment = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _fulfillment = fulfillment;
        }

        public UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (option == null || !operationId.IsValid)
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            if (option.Reward == null || option.Reward.Items.Count == 0)
                return UniTask.FromResult(OperationResult.Completed(operationId.Value));
            for (var i = 0; i < option.Reward.Items.Count; i++)
                if (option.Reward.Items[i].Authority != AssetAuthority.Local || option.Reward.Items[i].Amount <= 0)
                    return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            if (_fulfillment == null)
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
            if (_claims.HasClaimed(operationId))
                return UniTask.FromResult(OperationResult.Completed(operationId.Value));

            using var batch = _save.BeginBatch(SaveBucket.HotProgress);
            if (!_claims.TryReserveOnce(batch, operationId))
                return UniTask.FromResult(OperationResult.Completed(operationId.Value));
            var g = _fulfillment.PrepareGrantLocal(batch, option.Reward, "opportunity:free:" + option.OptionId, operationId);
            if (!g.Succeeded) return UniTask.FromResult(g);
            return UniTask.FromResult(_save.Commit(batch).ToOperationResult(operationId.Value));
        }
    }

    /// <summary>
    /// Strictly atomic single-batch currency exchange strategy backed by IEconomyExchangePort.
    /// Eliminates split-commit currency loss hazards.
    /// </summary>
    public sealed class CurrencyExchangeOptionStrategy : IOpportunityExecutionStrategy
    {
        private readonly IEconomyExchangePort _exchange;

        public OfferOptionKind SupportedKind { get; }

        public CurrencyExchangeOptionStrategy(OfferOptionKind kind, IEconomyExchangePort exchange)
        {
            SupportedKind = kind;
            _exchange = exchange;
        }

        public UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (option == null || !operationId.IsValid || string.IsNullOrWhiteSpace(option.CostItemId) || option.CostAmount <= 0)
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            if (_exchange == null)
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

            var costs = new[] { new ItemAmount(option.CostItemId, option.CostAmount) };
            var res = _exchange.TryAtomicExchange(
                costs,
                option.CostSpendOrder,
                option.Reward,
                "opportunity:currency:" + option.OptionId,
                operationId);
            return UniTask.FromResult(res);
        }
    }

    /// <summary>
    /// Strategy-based monetization opportunity orchestrator: routes execution by OfferOptionKind
    /// to registered IOpportunityExecutionStrategy implementations with zero concrete Ads/IAP coupling.
    /// </summary>
    public sealed class MonetizationOpportunityOrchestrator : IMonetizationOpportunityService
    {
        private readonly OpportunityEvaluator _evaluator;
        private readonly OpportunityContextBuilder _contextBuilder;
        private readonly Dictionary<OfferOptionKind, IOpportunityExecutionStrategy> _strategies =
            new Dictionary<OfferOptionKind, IOpportunityExecutionStrategy>();

        public MonetizationOpportunityOrchestrator(
            OpportunityEvaluator evaluator = null,
            OpportunityContextBuilder contextBuilder = null,
            IEnumerable<IOpportunityExecutionStrategy> strategies = null)
        {
            _evaluator = evaluator ?? new OpportunityEvaluator();
            _contextBuilder = contextBuilder ?? new OpportunityContextBuilder();
            if (strategies != null)
            {
                foreach (var s in strategies)
                    if (s != null) _strategies[s.SupportedKind] = s;
            }
        }

        public void RegisterStrategy(IOpportunityExecutionStrategy strategy)
        {
            if (strategy != null)
                _strategies[strategy.SupportedKind] = strategy;
        }

        public IReadOnlyList<EvaluatedOption> Evaluate(OpportunityRequest request, IReadOnlyList<OpportunityOption> candidates)
            => _evaluator.EvaluateOptions(_contextBuilder.Build(request), candidates);

        public IReadOnlyList<EvaluatedOption> Evaluate(OpportunityContext context, IReadOnlyList<OpportunityOption> candidates)
            => _evaluator.EvaluateOptions(context, candidates);

        public UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (option == null || !operationId.IsValid)
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            if (!_strategies.TryGetValue(option.Kind, out var strategy))
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
            return strategy.ExecuteAsync(option, operationId, ct);
        }
    }
}
