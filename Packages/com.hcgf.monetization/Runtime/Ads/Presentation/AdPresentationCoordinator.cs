using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Revenue;

namespace HCGF.Monetization.Ads.Presentation
{
    /// <summary>
    /// Sole owner of the ad display boundary:
    /// - Single-flight reentrancy mutex (IsShowing)
    /// - AudioInterruptEvent(true/false) bracketing
    /// - TransactionScope detachment &amp; PlayerSession owner fencing
    /// - Common readiness gating (Offline / KillSwitch / Consent / Busy / Provider)
    /// - Single subscription to IAdMediationProvider.RevenueObserved -> RevenueAttributionBridge
    /// </summary>
    public sealed class AdPresentationCoordinator : IDisposable
    {
        private readonly IAdMediationProvider _provider;
        private readonly IConsentService _consent;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly ISimulationFaultSource _faults;
        private readonly IEventBus _eventBus;
        private readonly MonetizationTransactionGuard _guard;
        private readonly RevenueAttributionBridge _revenueBridge;

        public bool IsShowing { get; private set; }
        internal IConsentService Consent => _consent;
        public IAdMediationProvider Provider => _provider;
        public CancellationToken TransactionToken => _guard.TransactionToken;

        public AdPresentationCoordinator(
            IAdMediationProvider provider,
            IConsentService consent = null,
            IRemoteConfigService remoteConfig = null,
            ISimulationFaultSource faults = null,
            IEventBus eventBus = null,
            MonetizationTransactionGuard guard = null,
            RevenueAttributionBridge revenueBridge = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _consent = consent;
            _remoteConfig = remoteConfig;
            _faults = faults;
            _eventBus = eventBus;
            _guard = guard ?? new MonetizationTransactionGuard();
            _revenueBridge = revenueBridge;
            _provider.RevenueObserved += OnRevenueObserved;
        }

        public CapabilityReadiness CheckBaseReadiness(string operation = null)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
            if (_remoteConfig != null && _remoteConfig.IsEmergencyStopped("kill_ads"))
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.Disabled);
            if (_consent == null || !_consent.AllowsThirdPartySdks)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.ConsentRequired, ErrorCode.ConsentRequired);
            if (IsShowing && !string.Equals(operation, "banner", StringComparison.OrdinalIgnoreCase))
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Busy, ErrorCode.Busy);
            return _provider.CheckReadiness(operation);
        }

        public async UniTask<OperationResult> DispatchInterstitialAsync(string placement)
        {
            if (IsShowing) return OperationResult.Unavailable(ErrorCode.Busy);

            var owner = _guard.CaptureOwner();
            IsShowing = true;
            _eventBus?.Publish(new AudioInterruptEvent(true));
            try
            {
                var res = await _provider.ShowInterstitialAsync(placement, _guard.TransactionToken);
                if (res.Succeeded && !_guard.IsOwnerStillCurrent(in owner))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);
                return res;
            }
            finally
            {
                IsShowing = false;
                _eventBus?.Publish(new AudioInterruptEvent(false));
            }
        }

        public async UniTask<OperationResult> DispatchRewardedAsync(string placement, OperationId operationId)
        {
            if (IsShowing) return OperationResult.Unavailable(ErrorCode.Busy);

            var owner = _guard.CaptureOwner();
            IsShowing = true;
            _eventBus?.Publish(new AudioInterruptEvent(true));
            try
            {
                var res = await _provider.ShowRewardedAsync(placement, operationId, _guard.TransactionToken);
                if (!_guard.IsOwnerStillCurrent(in owner))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, operationId.Value);
                return res;
            }
            finally
            {
                IsShowing = false;
                _eventBus?.Publish(new AudioInterruptEvent(false));
            }
        }

        private void OnRevenueObserved(AdRevenueInfo info)
            => _revenueBridge?.ReportAdRevenue(in info);

        public void Dispose()
            => _provider.RevenueObserved -= OnRevenueObserved;
    }
}
