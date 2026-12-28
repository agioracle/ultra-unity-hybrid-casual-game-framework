using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Monetization opportunity execution strategy for OfferOptionKind.RewardedAd.
    /// Registered by AdsModule so Opportunities stays 0-coupled to concrete Ads implementations
    /// and multi-item rewarded ad bundles receive full FrozenRewardQuote protection.
    /// </summary>
    public sealed class RewardedAdOpportunityStrategy : IOpportunityExecutionStrategy
    {
        private readonly IRewardedAdService _rewarded;

        public OfferOptionKind SupportedKind => OfferOptionKind.RewardedAd;

        public RewardedAdOpportunityStrategy(IRewardedAdService rewarded)
            => _rewarded = rewarded ?? throw new ArgumentNullException(nameof(rewarded));

        public UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (option == null) return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            var req = new RewardedAdRequest(option.PlacementOrProductId, operationId, option.Reward);
            return _rewarded.ShowQuotedAsync(req, ct);
        }
    }
}
