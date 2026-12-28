using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Simulation
{
    /// <summary>
    /// Development-only Purchase Channel honoring live Purchase fault controls
    /// (Success / Pending / Rejected + Confirm Success / ResponseLost + WeChatIosPaymentDisabled).
    /// </summary>
    public sealed class DevSimPurchaseChannel : IPurchaseChannel, IStoreProductMetadataProvider
    {
        private readonly ISimulationFaultSource _faults;
        public string StoreId => "dev_sim_store";
        public PurchaseProtocolFamily ProtocolFamily { get; set; } = PurchaseProtocolFamily.ReceiptPull;
        public StorePaymentCapability PaymentCapability =>
            _faults != null && _faults.IsActive && _faults.Current.WeChatIosPaymentDisabled
                ? StorePaymentCapability.Disabled
                : StorePaymentCapability.DirectIap;

        public int DispatchCount { get; private set; }
        public int MetadataFetchCount { get; private set; }
        public string LastStoreSku { get; private set; }
        public bool SimulateResponseLostAfterStoreSuccess { get; set; }
        public Dictionary<string, StoreProductMetadata> SimulatedMetadataBySku { get; } =
            new Dictionary<string, StoreProductMetadata>(StringComparer.Ordinal);

        public DevSimPurchaseChannel(ISimulationFaultSource faults = null) => _faults = faults;

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (PaymentCapability == StorePaymentCapability.Disabled)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
            return CapabilityReadiness.Ready();
        }

        public UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>> FetchProductsAsync(
            IReadOnlyList<string> storeSkus,
            CancellationToken ct = default)
        {
            MetadataFetchCount++;
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return UniTask.FromResult(OperationResult<IReadOnlyList<StoreProductMetadata>>.Unavailable(ErrorCode.NetworkUnavailable));

            var results = new List<StoreProductMetadata>(storeSkus?.Count ?? 0);
            if (storeSkus != null)
            {
                for (var i = 0; i < storeSkus.Count; i++)
                {
                    var sku = storeSkus[i];
                    if (string.IsNullOrWhiteSpace(sku)) continue;
                    if (SimulatedMetadataBySku.TryGetValue(sku, out var custom))
                    {
                        results.Add(custom);
                    }
                    else if (sku.IndexOf("no_ads", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        results.Add(new StoreProductMetadata(sku, "$2.99", 2.99, "USD", "Remove Ads Pack", "Removes interstitial and banner ads."));
                    }
                    else if (sku.IndexOf("gems", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        results.Add(new StoreProductMetadata(sku, "$4.99", 4.99, "USD", "Gems Pack", "In-game premium gems bundle."));
                    }
                    else
                    {
                        results.Add(new StoreProductMetadata(sku, "$0.99", 0.99, "USD", sku, string.Empty));
                    }
                }
            }
            return UniTask.FromResult(OperationResult<IReadOnlyList<StoreProductMetadata>>.Completed(results));
        }

        public async UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            LastStoreSku = storeSku;
            if (_faults != null && _faults.IsActive)
            {
                var snap = _faults.Current;
                if (snap.ArtificialLatencyMs > 0)
                    await UniTask.Delay(TimeSpan.FromMilliseconds(snap.ArtificialLatencyMs), cancellationToken: ct);
                if (snap.SimulateOffline)
                    return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);
                // Push rejection is decided by the simulated authority at reservation time.
                if (ProtocolFamily == PurchaseProtocolFamily.ReceiptPull && snap.PurchaseOutcome == SimulatedPurchaseOutcome.Rejected)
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
    /// Development-only IPurchaseVerificationGateway so Editor/Dev DI boots cleanly without an external BFF.
    /// </summary>
    public sealed class DevSimPurchaseVerificationGateway : IPurchaseVerificationGateway
    {
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<string, string> _orderProducts = new Dictionary<string, string>(StringComparer.Ordinal);
        public int VerifyCallCount { get; private set; }

        public DevSimPurchaseVerificationGateway(ISimulationFaultSource faults = null) => _faults = faults;

        public UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, string idempotencyKey, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && (_faults.Current.SimulateOffline || _faults.Current.ForceBff503))
                return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable));
            var orderId = "sim_ordB_" + idempotencyKey;
            if (!_orderProducts.ContainsKey(orderId) && _faults != null && _faults.IsActive &&
                _faults.Current.PurchaseOutcome == SimulatedPurchaseOutcome.Rejected)
                return UniTask.FromResult(OperationResult<string>.Rejected(new ErrorCode("sim_purchase_rejected")));
            _orderProducts[orderId] = productId;
            return UniTask.FromResult(OperationResult<string>.Completed(orderId));
        }

        public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeId, string storeToken, CancellationToken ct)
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
            if (!_orderProducts.TryGetValue(orderId, out var productId))
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NotReady));
            return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(BuildCatalogGrant(orderId, productId)));
        }

        private static VerifiedOrderGrant BuildCatalogGrant(string orderId, string productId)
        {
            if (string.Equals(productId, "no_ads_pack", StringComparison.Ordinal))
                return new VerifiedOrderGrant { OrderId = orderId, EntitlementId = "no_ads", Rewards = RewardSpec.PaidLocal("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD" };
            return new VerifiedOrderGrant { OrderId = orderId, Rewards = RewardSpec.PaidLocal("gems", 500), PriceUsd = 4.99, CurrencyCode = "USD" };
        }
    }
}
