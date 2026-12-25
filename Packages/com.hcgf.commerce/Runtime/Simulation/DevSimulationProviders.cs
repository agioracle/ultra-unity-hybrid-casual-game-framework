using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Commerce.Simulation
{
    /// <summary>
    /// Development-only Ad Mediation & Banner provider reading all Ch 18 Advertising fault controls
    /// (Success / Cancel / Failed / NoFill + Normal / Duplicate / Delayed / Lost callbacks).
    /// Strictly blocked in Release builds by Roslyn HCGF003/006!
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
                {
                    RevenueObserved?.Invoke(new AdRevenueInfo("dev_sim", "sim_rv_unit", placement, "rewarded", 0.045, "estimated"));
                }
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
    /// Development-only Purchase Channel reading all Ch 18 Purchase fault controls
    /// (Success / Pending / Rejected + Confirm Success / ResponseLost + WeChatIosPaymentDisabled).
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
            if (_faults != null && _faults.IsActive)
            {
                var snap = _faults.Current;
                if (snap.ArtificialLatencyMs > 0)
                    await UniTask.Delay(TimeSpan.FromMilliseconds(snap.ArtificialLatencyMs), cancellationToken: ct);
                if (snap.SimulateOffline)
                    return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);
                if (snap.PurchaseOutcome == SimulatedPurchaseOutcome.Rejected)
                    return OperationResult<string>.Rejected(new ErrorCode("sim_purchase_rejected"));
                if (snap.PurchaseOutcome == SimulatedPurchaseOutcome.Pending)
                    return OperationResult<string>.PendingRecovery(ErrorCode.NotReady, serverOrderIdOrNonce);
            }
            DispatchCount++;
            return OperationResult<string>.Completed("sim_rcpt_" + serverOrderIdOrNonce);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
        {
            if (SimulateResponseLostAfterStoreSuccess ||
                (_faults != null && _faults.IsActive &&
                 (_faults.Current.ForceBff503 || _faults.Current.ConfirmOutcome == SimulatedConfirmOutcome.ResponseLost)))
                return UniTask.FromResult(OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable, storeTransactionToken));
            return UniTask.FromResult(OperationResult.Completed(storeTransactionToken));
        }
    }

    /// <summary>
    /// Development-only IBffPurchaseClient so Editor/Dev DI boots cleanly without an external BFF server.
    /// </summary>
    public sealed class DevSimBffPurchaseClient : IBffPurchaseClient
    {
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<string, string> _orderProducts = new Dictionary<string, string>(StringComparer.Ordinal);
        private int _orderSeq;
        public int VerifyCallCount { get; private set; }

        public DevSimBffPurchaseClient(ISimulationFaultSource faults = null) => _faults = faults;

        public UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && (_faults.Current.SimulateOffline || _faults.Current.ForceBff503))
                return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable));
            var orderId = $"sim_ordB_{++_orderSeq}_{productId}";
            _orderProducts[orderId] = productId;
            return UniTask.FromResult(OperationResult<string>.Completed(orderId));
        }

        public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeToken, CancellationToken ct)
        {
            VerifyCallCount++;
            if (_faults != null && _faults.IsActive && (_faults.Current.SimulateOffline || _faults.Current.ForceBff503))
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable));
            return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(BuildCatalogGrant(orderId, productId)));
        }

        public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && (_faults.Current.SimulateOffline || _faults.Current.ForceBff503))
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable));
            var productId = _orderProducts.TryGetValue(orderId, out var mapped) ? mapped : "gems_500";
            return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(BuildCatalogGrant(orderId, productId)));
        }

        private static VerifiedOrderGrant BuildCatalogGrant(string orderId, string productId)
        {
            if (string.Equals(productId, "no_ads_pack", StringComparison.Ordinal))
                return new VerifiedOrderGrant { OrderId = orderId, EntitlementId = "no_ads", LocalRewards = RewardSpec.Local("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD" };
            return new VerifiedOrderGrant { OrderId = orderId, LocalRewards = RewardSpec.Local("gems", 500), PriceUsd = 4.99, CurrencyCode = "USD" };
        }
    }

    /// <summary>
    /// Development-only in-memory bucket-aware CloudSaveTransport honoring live ISimulationFaultSource (Offline / 409 Conflict).
    /// </summary>
    public sealed class DevSimCloudSaveTransport : IBucketedCloudSaveTransport
    {
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<(string Scope, HCGF.Contracts.Save.SaveBucket Bucket), CloudSaveDocument> _docs =
            new Dictionary<(string, HCGF.Contracts.Save.SaveBucket), CloudSaveDocument>();

        public DevSimCloudSaveTransport(ISimulationFaultSource faults = null) => _faults = faults;

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
            => GetLatestBucketAsync(storageScopeId, HCGF.Contracts.Save.SaveBucket.HotProgress, ct);

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, HCGF.Contracts.Save.SaveBucket bucket, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return UniTask.FromResult(OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable));
            return UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(_docs.TryGetValue((storageScopeId, bucket), out var d) ? d : default));
        }

        public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
            => PutBucketCasAsync(storageScopeId, HCGF.Contracts.Save.SaveBucket.HotProgress, expectedVersion, payloadBase64, null, ct);

        public UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(
            string storageScopeId, HCGF.Contracts.Save.SaveBucket bucket, long expectedVersion, string payloadBase64, string serverAuthorityToken, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable));
                if (_faults.Current.ForceCloud409Conflict)
                {
                    var forcedRemote = new CloudSaveDocument(expectedVersion + 1, "SIM_CONFLICT_REMOTE");
                    _docs[(storageScopeId, bucket)] = forcedRemote;
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, forcedRemote.Version, forcedRemote)));
                }
            }
            var key = (storageScopeId, bucket);
            _docs.TryGetValue(key, out var cur);
            if (cur.Version != expectedVersion)
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, cur.Version, cur)));
            var next = new CloudSaveDocument(cur.Version + 1, payloadBase64);
            _docs[key] = next;
            return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, next.Version, next)));
        }

        public UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            foreach (HCGF.Contracts.Save.SaveBucket b in Enum.GetValues(typeof(HCGF.Contracts.Save.SaveBucket)))
            {
                if (_docs.TryGetValue((fromGuestScopeId, b), out var src) && !_docs.ContainsKey((toAuthScopeId, b)))
                    _docs[(toAuthScopeId, b)] = new CloudSaveDocument(1, src.PayloadBase64);
            }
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

    [HcgfProvider(Contract = typeof(IBffPurchaseClient), Id = "hcgf.bff.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimBffProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<IBffPurchaseClient>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimBffPurchaseClient(faults);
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
