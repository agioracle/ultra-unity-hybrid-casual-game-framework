using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Cloud;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Commerce.Simulation
{
    /// <summary>
    /// Development-only Ad Mediation provider reading live ISimulationFaultSource so developers
    /// without any ad SDK can test Rewarded/Interstitial flows, revenue callbacks, and unconfirmed/cancel faults.
    /// Strictly blocked in Release builds by Roslyn HCGF003!
    /// </summary>
    public sealed class DevSimAdMediationProvider : IAdMediationProvider
    {
        private readonly ISimulationFaultSource _faults;
        public event Action<AdRevenueInfo> RevenueObserved;

        public DevSimAdMediationProvider(ISimulationFaultSource faults = null) => _faults = faults;

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
            return CapabilityReadiness.Ready();
        }

        public async UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
        {
            await ApplyDevLatencyAsync(ct);
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
            RevenueObserved?.Invoke(new AdRevenueInfo("dev_sim", "sim_inter_unit", placement, "interstitial", 0.015, "estimated"));
            return OperationResult.Completed("sim_inter_" + placement);
        }

        public async UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
        {
            await ApplyDevLatencyAsync(ct);
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                if (_faults.Current.ForceBff503)
                    return OperationResult.PendingRecovery(new ErrorCode("sim_ad_unconfirmed"), operationId.Value);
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

    /// <summary>
    /// Development-only Purchase Channel reading live ISimulationFaultSource.
    /// Supports both Protocol Family A & B simulation and WeChat iOS payment disabled testing.
    /// Strictly blocked in Release builds by Roslyn HCGF003!
    /// </summary>
    public sealed class DevSimPurchaseChannel : IPurchaseChannel
    {
        private readonly ISimulationFaultSource _faults;
        public string StoreId => "dev_sim_store";
        public PurchaseProtocolFamily ProtocolFamily { get; set; } = PurchaseProtocolFamily.ReceiptPull;
        public StorePaymentCapability PaymentCapability =>
            _faults != null && _faults.IsActive && _faults.Current.WeChatIosPaymentDisabled
                ? StorePaymentCapability.Disabled
                : StorePaymentCapability.DirectIap;

        public int DispatchCount { get; private set; }
        public bool SimulateResponseLostAfterStoreSuccess { get; set; }

        public DevSimPurchaseChannel(ISimulationFaultSource faults = null) => _faults = faults;

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (PaymentCapability == StorePaymentCapability.Disabled)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
            return CapabilityReadiness.Ready();
        }

        public async UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.ArtificialLatencyMs > 0)
                await UniTask.Delay(TimeSpan.FromMilliseconds(_faults.Current.ArtificialLatencyMs), cancellationToken: ct);
            DispatchCount++;
            return OperationResult<string>.Completed("sim_rcpt_" + serverOrderIdOrNonce);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
        {
            if (SimulateResponseLostAfterStoreSuccess || (_faults != null && _faults.IsActive && _faults.Current.ForceBff503))
                return UniTask.FromResult(OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable, storeTransactionToken));
            return UniTask.FromResult(OperationResult.Completed(storeTransactionToken));
        }
    }

    /// <summary>
    /// Development-only in-memory CloudSaveTransport honoring live ISimulationFaultSource (Offline / 409 Conflict).
    /// </summary>
    public sealed class DevSimCloudSaveTransport : ICloudSaveTransport
    {
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<string, CloudSaveDocument> _docs = new Dictionary<string, CloudSaveDocument>(StringComparer.Ordinal);

        public DevSimCloudSaveTransport(ISimulationFaultSource faults = null) => _faults = faults;

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return UniTask.FromResult(OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable));
            return UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(_docs.TryGetValue(storageScopeId, out var d) ? d : default));
        }

        public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable));
                if (_faults.Current.ForceCloud409Conflict)
                {
                    var forcedRemote = new CloudSaveDocument(expectedVersion + 1, "SIM_CONFLICT_REMOTE");
                    _docs[storageScopeId] = forcedRemote;
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, forcedRemote.Version, forcedRemote)));
                }
            }
            _docs.TryGetValue(storageScopeId, out var cur);
            if (cur.Version != expectedVersion)
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, cur.Version, cur)));
            var next = new CloudSaveDocument(cur.Version + 1, payloadBase64);
            _docs[storageScopeId] = next;
            return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, next.Version, next)));
        }

        public UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            if (_docs.TryGetValue(fromGuestScopeId, out var src) && !_docs.ContainsKey(toAuthScopeId))
                _docs[toAuthScopeId] = new CloudSaveDocument(1, src.PayloadBase64);
            return UniTask.FromResult(OperationResult.Completed(migrationId));
        }
    }

    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = "hcgf.ads.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimAdProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<IAdMediationProvider>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimAdMediationProvider(faults);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.iap.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<IPurchaseChannel>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimPurchaseChannel(faults);
            });
        }
    }

    [HcgfProvider(Contract = typeof(ICloudSaveTransport), Id = "hcgf.cloud.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimCloudProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<ICloudSaveTransport>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimCloudSaveTransport(faults);
            });
        }
    }
}
