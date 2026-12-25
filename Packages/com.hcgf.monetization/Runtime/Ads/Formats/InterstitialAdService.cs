using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Focused interstitial ad coordinator: evaluates composable AdPolicyPipeline, dispatches via
    /// AdPresentationCoordinator, and records impressions in AdFrequencyTracker.
    /// </summary>
    public sealed class InterstitialAdService : IInterstitialAdService
    {
        private readonly AdPolicyPipeline _policy;
        private readonly AdPresentationCoordinator _presentation;
        private readonly AdFrequencyTracker _frequency;

        public AdDecisionTrace LastDecisionTrace => _policy.LastDecisionTrace;

        public InterstitialAdService(
            AdPolicyPipeline policy,
            AdPresentationCoordinator presentation,
            AdFrequencyTracker frequency)
        {
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
            _frequency = frequency ?? throw new ArgumentNullException(nameof(frequency));
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _presentation.CheckBaseReadiness(operation ?? "interstitial");

        public AdDecisionTrace Evaluate(in AdPlacementContext context)
            => _policy.Evaluate(in context, _presentation.IsShowing);

        public async UniTask<OperationResult> TryShowAsync(AdPlacementContext context, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            var trace = Evaluate(in context);
            if (!trace.Allowed)
                return OperationResult.Rejected(ErrorCode.PolicySuppressed, trace.PolicyVersion);

            var res = await _presentation.DispatchInterstitialAsync(context.Placement);
            if (res.Succeeded)
                _frequency.RecordInterstitialShown();
            return res;
        }
    }
}
