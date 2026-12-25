using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Commerce.Purchases
{
    /// <summary>
    /// Production Dual-Protocol IAP coordinator enforcing all 8 Ch 10.4 states:
    ///   Created -> IntentPersisted -> Dispatched -> StorePending -> Verified -> Fulfilled -> Confirmed -> Completed
    /// - Detaches in-flight commercial operations from UI Window CancellationToken (Ch 8)
    /// - Blocks new sales on RemoteConfig "kill_iap" while still permitting RecoverPendingAsync on historical orders
    /// - Persists Fulfilled state BEFORE AcknowledgeOrConsumeAsync so confirm retries NEVER re-verify or re-grant
    /// - Strict owner fencing & real price/currency attribution fanout
    /// </summary>
    public sealed class CommercialPurchaseService : IPurchaseService
    {
        private readonly IPurchaseChannel _channel;
        private readonly IBffPurchaseClient _bff;
        private readonly IPlayerSession _session;
        private readonly ISaveService _save;
        private readonly PendingOrderLedgerModel _orders;
        private readonly EntitlementLedgerModel _entitlements;
        private readonly TwoPhaseCommercialReconciler _reconciler;
        private readonly IReadOnlyList<IEntitlementRevocationHandler> _revocationHandlers;
        private readonly IReadOnlyList<IAttributionProvider> _attributions;
        private readonly ISimulationFaultSource _faults;
        private readonly IOperationTracer _tracer;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly LifecycleScopeRegistry _scopes;
        private readonly IConsentService _consent;
        private readonly Dictionary<(string OwnerId, string OrderId), string> _stashedOwnerTokens =
            new Dictionary<(string, string), string>();
        private bool _transactionBusy;
        private string _activeCheckoutOrderId;

        public StorePaymentCapability PaymentCapability =>
            _faults != null && _faults.IsActive && _faults.Current.WeChatIosPaymentDisabled
                ? StorePaymentCapability.Disabled
                : _channel.PaymentCapability;

        public CommercialPurchaseService(
            IPurchaseChannel channel,
            IBffPurchaseClient bff,
            IPlayerSession session,
            ISaveService save,
            PendingOrderLedgerModel orders,
            EntitlementLedgerModel entitlements,
            TwoPhaseCommercialReconciler reconciler = null,
            IEnumerable<IEntitlementRevocationHandler> revocationHandlers = null,
            IOperationTracer tracer = null,
            IEnumerable<IAttributionProvider> attributions = null,
            ISimulationFaultSource faults = null,
            IRemoteConfigService remoteConfig = null,
            LifecycleScopeRegistry scopes = null,
            IConsentService consent = null)
        {
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            _bff = bff ?? throw new ArgumentNullException(nameof(bff));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _orders = orders ?? throw new ArgumentNullException(nameof(orders));
            _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
            _reconciler = reconciler;
            _revocationHandlers = revocationHandlers == null ? Array.Empty<IEntitlementRevocationHandler>() : new List<IEntitlementRevocationHandler>(revocationHandlers);
            _tracer = tracer;
            _attributions = attributions == null ? Array.Empty<IAttributionProvider>() : new List<IAttributionProvider>(attributions);
            _faults = faults;
            _remoteConfig = remoteConfig;
            _scopes = scopes;
            _consent = consent;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (!_session.Current.IsReady)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Initializing, ErrorCode.NotReady);
            if (_remoteConfig != null && _remoteConfig.IsEmergencyStopped("kill_iap") &&
                !string.Equals(operation, "recover", StringComparison.OrdinalIgnoreCase))
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.Disabled);
            if (PaymentCapability == StorePaymentCapability.Disabled)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            if (_transactionBusy)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Busy, ErrorCode.Busy);
            return _channel.CheckReadiness(operation);
        }

        public async UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(productId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_transactionBusy)
                return OperationResult.Unavailable(ErrorCode.Busy);
            var ready = CheckReadiness("purchase");
            if (!ready.IsReady) return OperationResult.Unavailable(ready.Reason);

            _transactionBusy = true;
            try
            {
                // Detach commercial transaction from UI Window CancellationToken (Ch 8)!
                var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;

                var snapshot = _session.Current;
                var ownerId = snapshot.Scope.StorageId;
                string orderId;

                if (_channel.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll)
                {
                    var pre = await _bff.PrecreateOrderAsync(ownerId, productId, _channel.StoreId, txCt);
                    if (!pre.Succeeded) return pre.WithoutValue();
                    if (!_session.IsCurrent(snapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, pre.Value);
                    orderId = pre.Value;
                }
                else
                {
                    orderId = "ord_" + Guid.NewGuid().ToString("N");
                }

                _activeCheckoutOrderId = orderId;
                var opId = OperationId.Compose("iap", orderId);
                _tracer?.Record(opId, "order_created", $"{_channel.ProtocolFamily}:{productId}");

                var pending = new PendingPurchaseOrder
                {
                    OrderId = orderId,
                    ProductId = productId,
                    StoreId = _channel.StoreId,
                    OwnerStorageId = ownerId,
                    ProtocolFamily = _channel.ProtocolFamily,
                    State = PurchaseOrderState.IntentPersisted
                };
                var intentCommit = PersistOrder(pending);
                if (!intentCommit.Succeeded)
                    return intentCommit.ToOperationResult(orderId);
                _tracer?.Record(opId, "intent_persisted", orderId);

                pending.State = PurchaseOrderState.Dispatched;
                var dispCommit = PersistOrder(pending);
                if (!dispCommit.Succeeded)
                    return dispCommit.ToOperationResult(orderId);
                _tracer?.Record(opId, "dispatched", _channel.StoreId);

                var checkout = await _channel.ExecuteStoreCheckoutAsync(productId, productId, orderId, txCt);
                if (checkout.IsPendingRecovery)
                {
                    pending.State = PurchaseOrderState.StorePending;
                    if (_session.IsCurrent(snapshot)) PersistOrder(pending);
                    _tracer?.Record(opId, "store_pending", orderId);
                    return checkout.WithoutValue();
                }
                if (!checkout.Succeeded)
                {
                    // Clean up cancelled / rejected checkout so RecoverPendingAsync never retries dead orders forever
                    pending.State = PurchaseOrderState.Cancelled;
                    pending.Acknowledged = true;
                    if (_session.IsCurrent(snapshot)) PersistOrder(pending);
                    _tracer?.Record(opId, "order_cancelled", checkout.Reason.ToString());
                    return checkout.WithoutValue();
                }

                // Strict owner fencing: if account switched during store UI, stash token under original owner so their next RecoverPendingAsync completes cleanly!
                if (!_session.IsCurrent(snapshot))
                {
                    if (!string.IsNullOrEmpty(checkout.Value))
                        _stashedOwnerTokens[(ownerId, orderId)] = checkout.Value;
                    pending.StoreToken = checkout.Value;
                    pending.State = PurchaseOrderState.StorePending;
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);
                }

                pending.StoreToken = checkout.Value;
                pending.State = PurchaseOrderState.StorePending;
                var tokCommit = PersistOrder(pending);
                if (!tokCommit.Succeeded)
                    return tokCommit.ToOperationResult(orderId);

                return await VerifyAndFulfillAsync(pending, snapshot, txCt);
            }
            finally
            {
                _activeCheckoutOrderId = null;
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default)
        {
            var snapshot = _session.Current;
            if (!snapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_transactionBusy) return OperationResult.Unavailable(ErrorCode.Busy);
            // Note: RecoverPendingAsync intentionally STILL runs even when "kill_iap" blocks new sales (Ch 10.4)!
            _transactionBusy = true;
            try
            {
                var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;

                // Snapshot candidate OrderIds so pruning/mutations during recovery never skip orders
                var candidateIds = new List<string>();
                for (var i = 0; i < _orders.Orders.Count; i++)
                {
                    var o = _orders.Orders[i];
                    if (o.Acknowledged || o.State == PurchaseOrderState.Completed ||
                        o.State == PurchaseOrderState.Cancelled || o.State == PurchaseOrderState.Refunded)
                        continue;
                    if (string.Equals(o.OrderId, _activeCheckoutOrderId, StringComparison.Ordinal))
                        continue;
                    if (!string.Equals(o.OwnerStorageId, snapshot.Scope.StorageId, StringComparison.Ordinal))
                        continue;
                    candidateIds.Add(o.OrderId);
                }

                OperationResult? firstFailure = null;
                for (var i = 0; i < candidateIds.Count; i++)
                {
                    if (!_session.IsCurrent(snapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);

                    var order = _orders.Find(candidateIds[i]);
                    if (order == null || order.Acknowledged) continue;

                    // Restore receipt token stashed during an earlier mid-checkout account switch
                    var stashKey = (snapshot.Scope.StorageId, order.OrderId);
                    if (string.IsNullOrEmpty(order.StoreToken) && _stashedOwnerTokens.TryGetValue(stashKey, out var stashedToken))
                    {
                        order.StoreToken = stashedToken;
                        order.State = PurchaseOrderState.StorePending;
                        PersistOrder(order);
                    }

                    // Protocol Family A orders without a receipt token (crashed before store checkout returned) cannot be verified by BFF
                    if (order.ProtocolFamily == PurchaseProtocolFamily.ReceiptPull &&
                        !order.Verified && string.IsNullOrEmpty(order.StoreToken))
                        continue;

                    var r = await VerifyAndFulfillAsync(order, snapshot, txCt);
                    if (r.Succeeded)
                        _stashedOwnerTokens.Remove(stashKey);
                    else if (!r.IsPendingRecovery && !firstFailure.HasValue)
                        firstFailure = r; // Isolate poison-pill orders: continue recovering remaining orders!
                }

                if (!_session.IsCurrent(snapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);

                var reconcileRes = _reconciler != null ? _reconciler.ReconcileAllPending() : OperationResult.Completed();
                if (!reconcileRes.Succeeded) return reconcileRes;
                return firstFailure ?? OperationResult.Completed();
            }
            finally
            {
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> ProcessRefundRevocationAsync(
            string entitlementId, OperationId revocationId, CancellationToken ct = default, string orderId = null)
        {
            if (string.IsNullOrWhiteSpace(entitlementId) && string.IsNullOrWhiteSpace(orderId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (!revocationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            var snapshot = _session.Current;
            bool newlyRevoked = false;
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                if (!string.IsNullOrWhiteSpace(entitlementId))
                    newlyRevoked = _entitlements.Revoke(batch, entitlementId, revocationId);

                if (!string.IsNullOrWhiteSpace(orderId))
                {
                    var ord = _orders.Find(orderId);
                    if (ord != null && ord.State != PurchaseOrderState.Refunded)
                    {
                        ord.State = PurchaseOrderState.Refunded;
                        ord.Acknowledged = true;
                        _orders.Upsert(batch, ord);
                        newlyRevoked = true;
                    }
                }
                var commit = _save.Commit(batch);
                if (!commit.Succeeded) return commit.ToOperationResult(revocationId.Value);
            }

            if (newlyRevoked && _session.IsCurrent(snapshot))
            {
                var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;
                var targetKey = !string.IsNullOrWhiteSpace(entitlementId) ? entitlementId : orderId;
                for (var i = 0; i < _revocationHandlers.Count; i++)
                    await _revocationHandlers[i].HandleRevocationAsync(targetKey, revocationId, txCt);
            }
            return OperationResult.Completed(revocationId.Value);
        }

        private async UniTask<OperationResult> VerifyAndFulfillAsync(PendingPurchaseOrder order, PlayerSessionSnapshot snapshot, CancellationToken txCt)
        {
            var opId = OperationId.Compose("iap", order.OrderId);

            // Ch 10.4 Confirm-only retry: if order was ALREADY verified & fulfilled, NEVER re-call BFF or re-grant!
            if (!order.Verified && order.State < PurchaseOrderState.Fulfilled)
            {
                var verifyRes = order.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll
                    ? await _bff.PollOrderStatusAsync(order.OwnerStorageId, order.OrderId, txCt)
                    : await _bff.VerifyReceiptAsync(order.OwnerStorageId, order.OrderId, order.ProductId, order.StoreToken, txCt);

                if (!verifyRes.Succeeded)
                {
                    // Terminal rejection (e.g. forged receipt, refunded/cancelled order) must retire the order so recovery never loops forever
                    if (verifyRes.Status == HCGF.Kernel.Results.OperationStatus.Rejected && _session.IsCurrent(snapshot))
                    {
                        var receiptTag = verifyRes.Receipt;
                        order.State = string.Equals(receiptTag, "order_refunded", StringComparison.OrdinalIgnoreCase)
                            ? PurchaseOrderState.Refunded
                            : PurchaseOrderState.Cancelled;
                        order.Acknowledged = true;
                        PersistOrder(order);
                        _tracer?.Record(opId, "order_terminated", verifyRes.Reason.ToString());
                    }
                    return verifyRes.WithoutValue();
                }

                if (!_session.IsCurrent(snapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);

                var grant = verifyRes.Value;
                if (grant.IsPendingServerPush)
                    return OperationResult.PendingRecovery(ErrorCode.NotReady, order.OrderId);

                order.State = PurchaseOrderState.Verified;
                order.PriceUsd = grant.PriceUsd;
                order.CurrencyCode = string.IsNullOrEmpty(grant.CurrencyCode) ? "USD" : grant.CurrencyCode;
                _tracer?.Record(opId, "verified", order.ProductId);

                if (!string.IsNullOrWhiteSpace(grant.EntitlementId))
                {
                    using (var entBatch = _save.BeginBatch(SaveBucket.CommercialLedger))
                    {
                        _entitlements.Grant(entBatch, grant.EntitlementId);
                        var entCommit = _save.Commit(entBatch);
                        if (!entCommit.Succeeded) return entCommit.ToOperationResult(order.OrderId);
                    }
                }

                if (grant.LocalRewards != null && grant.LocalRewards.Items.Count > 0)
                {
                    if (_reconciler == null)
                        return OperationResult.Unavailable(ErrorCode.NotReady);

                    var st = _reconciler.StageVerifiedLocalRewards(opId, "iap:" + order.ProductId, grant.LocalRewards);
                    if (!st.Succeeded) return st;
                    var rec = _reconciler.ReconcileAllPending();
                    if (!rec.Succeeded) return rec;
                    var authRes = await _reconciler.FulfillAuthoritativeIfNeededAsync(opId, "iap:" + order.ProductId, grant.LocalRewards, txCt);
                    if (!authRes.Succeeded) return authRes;
                    if (!_session.IsCurrent(snapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
                }

                // Persist Fulfilled & Verified BEFORE AcknowledgeOrConsumeAsync so ack retry is strictly confirm-only!
                order.Verified = true;
                order.State = PurchaseOrderState.Fulfilled;
                var fulfilledCommit = PersistOrder(order);
                if (!fulfilledCommit.Succeeded) return fulfilledCommit.ToOperationResult(order.OrderId);
                _tracer?.Record(opId, "fulfilled", order.ProductId);
            }

            if (!string.IsNullOrEmpty(order.StoreToken))
            {
                var ack = await _channel.AcknowledgeOrConsumeAsync(order.StoreToken, txCt);
                if (!ack.Succeeded) return ack;
                if (!_session.IsCurrent(snapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
            }

            order.State = PurchaseOrderState.Confirmed;
            _tracer?.Record(opId, "confirmed", order.OrderId);

            order.Acknowledged = true;
            order.State = PurchaseOrderState.Completed;
            PersistOrder(order);
            if (_consent != null && _consent.AllowsThirdPartySdks)
                MultiProviderFanout.InvokeEach(_attributions, a => a.ReportPurchaseRevenue(order.ProductId, order.PriceUsd, order.CurrencyCode ?? "USD", order.OrderId));
            _tracer?.Record(opId, "order_completed", order.ProductId);
            return OperationResult.Completed(order.OrderId);
        }

        private SaveCommitResult PersistOrder(PendingPurchaseOrder order)
        {
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                _orders.Upsert(batch, order);
                return _save.Commit(batch);
            }
        }
    }
}
