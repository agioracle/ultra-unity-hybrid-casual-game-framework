using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Simulation
{
    /// <summary>
    /// Development-only Ad Mediation &amp; Banner provider reading all Advertising fault controls
    /// (Success / Cancel / Failed / NoFill + Normal / Duplicate / Delayed / Lost callbacks).
    /// Excluded from Release builds by assembly defineConstraints and Roslyn HCGF003/006.
    /// </summary>
    public sealed class DevSimAdMediationProvider : IAdMediationProvider, IBannerAdProvider
    {
        private readonly ISimulationFaultSource _faults;
        public event Action<AdRevenueInfo> RevenueObserved;
        public bool BannerShowing { get; private set; }

        public DevSimAdMediationProvider(ISimulationFaultSource faults = null) => _faults = faults;

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
                if (_faults.Current.AdOutcome == SimulatedAdOutcome.NoFill)
                    return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, new ErrorCode("sim_ad_no_fill"));
            }
            return CapabilityReadiness.Ready();
        }

        public bool ShowBanner(string placement)
        {
            if (!CheckReadiness("banner").IsReady) { BannerShowing = false; return false; }
            BannerShowing = true;
            return true;
        }

        public void HideBanner() => BannerShowing = false;

        public async UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
        {
            await ApplyDevLatencyAsync(ct);
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                if (_faults.Current.AdOutcome == SimulatedAdOutcome.NoFill)
                    return OperationResult.Unavailable(new ErrorCode("sim_ad_no_fill"));
                if (_faults.Current.AdOutcome == SimulatedAdOutcome.Failed)
                    return OperationResult.Rejected(new ErrorCode("sim_ad_failed"));
                if (_faults.Current.AdOutcome == SimulatedAdOutcome.Cancel)
                    return OperationResult.Cancelled();
            }
            RevenueObserved?.Invoke(new AdRevenueInfo("dev_sim", "sim_inter_unit", placement, "interstitial", 0.015, "estimated"));
            return OperationResult.Completed("sim_inter_" + placement);
        }

        public async UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
        {
            await ApplyDevLatencyAsync(ct);
            if (_faults != null && _faults.IsActive)
            {
                var snap = _faults.Current;
                if (snap.SimulateOffline)
                    return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                if (snap.AdOutcome == SimulatedAdOutcome.Cancel)
                    return OperationResult.Cancelled();
                if (snap.AdOutcome == SimulatedAdOutcome.Failed)
                    return OperationResult.Rejected(new ErrorCode("sim_ad_failed"));
                if (snap.AdOutcome == SimulatedAdOutcome.NoFill)
                    return OperationResult.Unavailable(new ErrorCode("sim_ad_no_fill"));
                if (snap.ForceBff503 || snap.AdCallbackMode == SimulatedAdCallbackMode.Lost)
                    return OperationResult.PendingRecovery(new ErrorCode("sim_ad_unconfirmed"), operationId.Value);
                if (snap.AdCallbackMode == SimulatedAdCallbackMode.Delayed)
                    await UniTask.Delay(TimeSpan.FromMilliseconds(50), cancellationToken: ct);
                if (snap.AdCallbackMode == SimulatedAdCallbackMode.Duplicate)
                    RevenueObserved?.Invoke(new AdRevenueInfo("dev_sim", "sim_rv_unit", placement, "rewarded", 0.045, "estimated"));
            }
            RevenueObserved?.Invoke(new AdRevenueInfo("dev_sim", "sim_rv_unit", placement, "rewarded", 0.045, "estimated"));
            return OperationResult.Completed("sim_rv_" + operationId.Value);
        }

        private async UniTask ApplyDevLatencyAsync(CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.ArtificialLatencyMs > 0)
                await UniTask.Delay(TimeSpan.FromMilliseconds(_faults.Current.ArtificialLatencyMs), cancellationToken: ct);
        }
    }
}
