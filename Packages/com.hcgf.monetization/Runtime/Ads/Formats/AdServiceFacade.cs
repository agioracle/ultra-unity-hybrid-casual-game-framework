using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Thin facade implementing both IAdService (L1) and IAds (L0) over Interstitial,
    /// Rewarded, and Banner services with automatic OperationId composition, frozen quotes,
    /// and TransactionScope cancellation isolation so closing UI never aborts an active ad grant.
    /// </summary>
    public sealed class AdServiceFacade : IAdService, IAds
    {
        private readonly LifecycleScopeRegistry _scopes;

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
            IBannerAdService banner,
            LifecycleScopeRegistry scopes = null)
        {
            Interstitial = interstitial ?? throw new ArgumentNullException(nameof(interstitial));
            Rewarded = rewarded ?? throw new ArgumentNullException(nameof(rewarded));
            Banner = banner ?? throw new ArgumentNullException(nameof(banner));
            _scopes = scopes;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => string.Equals(operation, "interstitial", StringComparison.OrdinalIgnoreCase)
                ? Interstitial.CheckReadiness(operation)
                : Rewarded.CheckReadiness(operation);

        public UniTask<OperationResult> ShowRewardedAsync(string placement, RewardSpec reward = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var safePlacement = string.IsNullOrWhiteSpace(placement) ? "rewarded_default" : placement.Trim();
            var opId = OperationId.Compose("ad", Guid.NewGuid().ToString("N"));
            var req = new RewardedAdRequest(safePlacement, opId, reward);
            if (_scopes == null)
                return Rewarded.ShowQuotedAsync(req, ct);
            return ExecuteIsolatedAsync(txCt => Rewarded.ShowQuotedAsync(req, txCt), _scopes.TransactionScope.Token, ct);
        }

        public UniTask<OperationResult> TryShowInterstitialAsync(string placement, string opportunity = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var safePlacement = string.IsNullOrWhiteSpace(placement) ? "interstitial_default" : placement.Trim();
            var safeOpportunity = string.IsNullOrWhiteSpace(opportunity) ? safePlacement : opportunity.Trim();
            var ctx = new AdPlacementContext(safeOpportunity, safePlacement);
            if (_scopes == null)
                return Interstitial.TryShowAsync(ctx, ct);
            return ExecuteIsolatedAsync(txCt => Interstitial.TryShowAsync(ctx, txCt), _scopes.TransactionScope.Token, ct);
        }

        public bool ShowBanner(string placement = "banner_default")
            => Banner.TryShow(string.IsNullOrWhiteSpace(placement) ? "banner_default" : placement.Trim());

        public void HideBanner() => Banner.Hide();

        private static async UniTask<OperationResult> ExecuteIsolatedAsync(
            Func<CancellationToken, UniTask<OperationResult>> work,
            CancellationToken transactionCt,
            CancellationToken callerCt)
        {
            if (!callerCt.CanBeCanceled)
                return await work(transactionCt);

            var completion = new UniTaskCompletionSource<OperationResult>();
            RunTransactionToCompletionAsync(work, transactionCt, completion).Forget();
            using (callerCt.Register(() => completion.TrySetCanceled(callerCt)))
            {
                return await completion.Task;
            }
        }

        private static async UniTaskVoid RunTransactionToCompletionAsync(
            Func<CancellationToken, UniTask<OperationResult>> work,
            CancellationToken transactionCt,
            UniTaskCompletionSource<OperationResult> completion)
        {
            try
            {
                var res = await work(transactionCt);
                completion.TrySetResult(res);
            }
            catch (OperationCanceledException ex)
            {
                completion.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }
    }
}
