using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;

namespace HCGF.Monetization.Purchases.Services
{
    /// <summary>
    /// Focused Dual-Protocol IAP checkout &amp; recovery coordinator:
    /// - Resolves store SKUs via IProductCatalog
    /// - Drives Family A (ReceiptPull) &amp; Family B (OrderPrecreatePushPoll) checkout lifecycle
    /// - Enforces strict owner fencing with mid-checkout receipt token stashing
    /// - Permits RecoverPendingAsync even when RemoteConfig "kill_iap" blocks new sales
    /// - Delegates verification, fulfillment, confirm-only ack, and attribution to PurchaseOrderProcessor
    /// </summary>
    public sealed class PurchaseService : IPurchaseService, IPurchaseOrderRecoveryService
    {
        private readonly IPurchaseChannel _channel;
        private readonly IPurchaseVerificationGateway _gateway;
        private readonly IPlayerSession _session;
        private readonly ISaveService _save;
        private readonly PendingOrderLedgerModel _orders;
        private readonly PurchaseOrderProcessor _processor;
        private readonly EntitlementService _entitlements;
        private readonly MonetizationFulfillmentService _fulfillment;
        private readonly MonetizationTransactionGuard _guard;
        private readonly IProductCatalog _catalog;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly ISimulationFaultSource _faults;
        private readonly IOperationTracer _tracer;

        private readonly Dictionary<(string OwnerId, string OrderId), string> _stashedOwnerTokens =
            new Dictionary<(string, string), string>();
        private bool _transactionBusy;
        // An earlier refund snapshot must not race a repurchase or restored entitlement.
        internal long PurchaseGeneration { get; private set; }
        private string _activeCheckoutOrderId;

        public StorePaymentCapability PaymentCapability =>
            _faults != null && _faults.IsActive && _faults.Current.WeChatIosPaymentDisabled
                ? StorePaymentCapability.Disabled
                : _channel.PaymentCapability;

        public PurchaseService(
            IPurchaseChannel channel,
            IPurchaseVerificationGateway gateway,
            IPlayerSession session,
            ISaveService save,
            PendingOrderLedgerModel orders,
            PurchaseOrderProcessor processor,
            EntitlementService entitlements,
            MonetizationFulfillmentService fulfillment = null,
            MonetizationTransactionGuard guard = null,
            IProductCatalog catalog = null,
            IRemoteConfigService remoteConfig = null,
            ISimulationFaultSource faults = null,
            IOperationTracer tracer = null)
        {
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _orders = orders ?? throw new ArgumentNullException(nameof(orders));
            _processor = processor ?? throw new ArgumentNullException(nameof(processor));
            _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
            _fulfillment = fulfillment;
            _guard = guard ?? new MonetizationTransactionGuard(null, session);
            _catalog = catalog ?? new ProductCatalog();
            _remoteConfig = remoteConfig;
            _faults = faults;
            _tracer = tracer;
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
            // Reject abandoned UI requests before checkout. Once started, settlement uses the transaction token.
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (string.IsNullOrWhiteSpace(productId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_catalog.RequireRegisteredProducts && !_catalog.TryGetProduct(productId, out _))
                return OperationResult.Rejected(new ErrorCode("unknown_product"));
            if (_transactionBusy)
                return OperationResult.Unavailable(ErrorCode.Busy);

            var ready = CheckReadiness("purchase");
            if (!ready.IsReady) return OperationResult.Unavailable(ready.Reason);

            _transactionBusy = true;
            PurchaseGeneration++;
            try
            {
                var txCt = _guard.TransactionToken;
                var ownerSnapshot = _session.Current;
                var ownerId = ownerSnapshot.Scope.StorageId;
                var storeSku = _catalog.TryGetProduct(productId, out var def)
                    ? def.ResolveStoreSku(_channel.StoreId)
                    : productId;

                if (_channel is IStoreCheckoutPreflight preflight)
                {
                    var checkoutReady = preflight.CheckCheckout(storeSku);
                    if (!checkoutReady.IsReady) return OperationResult.Unavailable(checkoutReady.Reason);
                }

                if (!_session.IsCurrent(ownerSnapshot)) return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);
                var push = _channel.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll;
                PendingPurchaseOrder intent = null;
                if (push)
                {
                    foreach (var saved in _orders.Orders)
                    {
                        if (saved.State != PurchaseOrderState.Created || saved.ProtocolFamily != _channel.ProtocolFamily ||
                            saved.OwnerStorageId != ownerId || saved.StoreId != _channel.StoreId || saved.ProductId != productId) continue;
                        intent = saved;
                        break;
                    }
                }

                if (intent == null)
                {
                    intent = new PendingPurchaseOrder
                    {
                        OrderId = (push ? "req_" : "ord_") + Guid.NewGuid().ToString("N"),
                        ProductId = productId,
                        StoreId = _channel.StoreId,
                        OwnerStorageId = ownerId,
                        ProtocolFamily = _channel.ProtocolFamily,
                        State = push ? PurchaseOrderState.Created : PurchaseOrderState.IntentPersisted
                    };
                    var intentCommit = _processor.PersistOrder(intent);
                    if (!intentCommit.Succeeded) return intentCommit.ToOperationResult(intent.OrderId);
                }

                // Only another explicit purchase may resume an undispatched reservation.
                // A background recovery pass must never open a payment UI.
                var pending = intent.Copy();
                if (push)
                {
                    if (!_session.IsCurrent(ownerSnapshot)) return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);
                    var pre = await _gateway.PrecreateOrderAsync(ownerId, productId, intent.StoreId, intent.OrderId, txCt);
                    if (!_session.IsCurrent(ownerSnapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, intent.OrderId);
                    if (!pre.Succeeded)
                    {
                        if (pre.Status != OperationStatus.Rejected)
                            return OperationResult.PendingRecovery(pre.Reason, intent.OrderId);
                        pending.State = PurchaseOrderState.Cancelled;
                        pending.Acknowledged = true;
                        var cancelled = _processor.PersistOrder(pending);
                        return cancelled.Succeeded ? pre.WithoutValue() : cancelled.ToOperationResult(intent.OrderId);
                    }
                    if (!OperationId.TryParse("refund:" + pre.Value, out _) || string.IsNullOrWhiteSpace(pre.Value) ||
                        _orders.Find(pre.Value) != null)
                        return OperationResult.PendingRecovery(ErrorCode.VerificationFailed, intent.OrderId);
                    pending.OrderId = pre.Value;
                }

                var orderId = pending.OrderId;
                _activeCheckoutOrderId = orderId;
                var opId = OperationId.Compose("iap", orderId);
                _tracer?.Record(opId, "order_created", $"{_channel.ProtocolFamily}:{productId}:{storeSku}");
                _tracer?.Record(opId, "intent_persisted", intent.OrderId);
                if (!_session.IsCurrent(ownerSnapshot)) return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);
                pending.State = PurchaseOrderState.Dispatched;
                using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
                {
                    if (push) _orders.BindReservation(batch, intent.OrderId, pending.Copy());
                    else _orders.Upsert(batch, pending.Copy());
                    var dispatch = _save.Commit(batch);
                    if (!dispatch.Succeeded) return dispatch.ToOperationResult(orderId);
                }
                _tracer?.Record(opId, "dispatched", _channel.StoreId);
                if (!_session.IsCurrent(ownerSnapshot)) return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);

                var checkout = await _channel.ExecuteStoreCheckoutAsync(productId, storeSku, orderId, txCt);
                // A push bridge failure does not prove that payment failed. Await the server terminal state.
                if (checkout.IsPendingRecovery || (push && !checkout.Succeeded))
                {
                    pending.State = PurchaseOrderState.StorePending;
                    if (_session.IsCurrent(ownerSnapshot))
                    {
                        var pendCommit = _processor.PersistOrder(pending);
                        if (!pendCommit.Succeeded) return pendCommit.ToOperationResult(orderId);
                    }
                    _tracer?.Record(opId, "store_pending", orderId);
                    return OperationResult.PendingRecovery(checkout.Reason, orderId);
                }
                if (!checkout.Succeeded)
                {
                    pending.State = PurchaseOrderState.Cancelled;
                    pending.Acknowledged = true;
                    if (_session.IsCurrent(ownerSnapshot))
                    {
                        var cancelCommit = _processor.PersistOrder(pending);
                        if (!cancelCommit.Succeeded) return cancelCommit.ToOperationResult(orderId);
                    }
                    _tracer?.Record(opId, "order_cancelled", checkout.Reason.ToString());
                    return checkout.WithoutValue();
                }

                // Strict owner fencing: stash token under original owner if account switched mid-checkout
                if (!_session.IsCurrent(ownerSnapshot))
                {
                    if (!string.IsNullOrEmpty(checkout.Value))
                        _stashedOwnerTokens[(ownerId, orderId)] = checkout.Value;
                    pending.StoreToken = checkout.Value;
                    pending.State = PurchaseOrderState.StorePending;
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);
                }

                pending.StoreToken = checkout.Value;
                pending.State = PurchaseOrderState.StorePending;
                var tokCommit = _processor.PersistOrder(pending);
                if (!tokCommit.Succeeded) return tokCommit.ToOperationResult(orderId);

                return await _processor.ProcessAsync(pending, ownerSnapshot, txCt, _session);
            }
            finally
            {
                PurchaseGeneration++;
                _activeCheckoutOrderId = null;
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default)
        {
            var ownerSnapshot = _session.Current;
            if (!ownerSnapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_transactionBusy) return OperationResult.Unavailable(ErrorCode.Busy);

            PurchaseGeneration++;
            // Intentionally runs even when "kill_iap" blocks new sales
            _transactionBusy = true;
            try
            {
                var txCt = _guard.TransactionToken;
                var candidateIds = new List<string>();
                for (var i = 0; i < _orders.Orders.Count; i++)
                {
                    var o = _orders.Orders[i];
                    if (PendingOrderLedgerModel.IsTerminal(o)) continue;
                    if (string.Equals(o.OrderId, _activeCheckoutOrderId, StringComparison.Ordinal)) continue;
                    if (!string.Equals(o.OwnerStorageId, ownerSnapshot.Scope.StorageId, StringComparison.Ordinal)) continue;
                    candidateIds.Add(o.OrderId);
                }

                OperationResult? firstFailure = null;
                OperationResult? pendingFailure = null;
                for (var i = 0; i < candidateIds.Count; i++)
                {
                    if (!_session.IsCurrent(ownerSnapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);

                    var order = _orders.Find(candidateIds[i]);
                    if (order == null || order.Acknowledged) continue;

                    if (order.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll &&
                        order.State == PurchaseOrderState.Created)
                    {
                        if (_gateway is IOrderReservationQuery resQuery)
                        {
                            var lookup = await resQuery.LookupReservationAsync(
                                ownerSnapshot.Scope.StorageId, order.OrderId, order.ProductId, order.StoreId, txCt);
                            if (!_session.IsCurrent(ownerSnapshot))
                                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);
                            if (lookup.IsPendingRecovery && lookup.Reason == ErrorCode.OwnerChanged)
                                return lookup.WithoutValue();
                            if (lookup.Status == OperationStatus.Rejected && lookup.Reason == ErrorCode.NotFound)
                            {
                                var cancelled = order.Copy();
                                cancelled.State = PurchaseOrderState.Cancelled;
                                cancelled.Acknowledged = true;
                                var commit = _processor.PersistOrder(cancelled);
                                if (!commit.Succeeded) return commit.ToOperationResult(order.OrderId);
                                continue;
                            }
                            if (lookup.Succeeded && !string.IsNullOrWhiteSpace(lookup.Value) &&
                                !string.Equals(lookup.Receipt, "PENDING", StringComparison.OrdinalIgnoreCase) &&
                                OperationId.TryParse("refund:" + lookup.Value, out _) &&
                                _orders.Find(lookup.Value) == null)
                            {
                                var bound = order.Copy();
                                bound.OrderId = lookup.Value;
                                bound.State = PurchaseOrderState.StorePending;
                                using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
                                {
                                    _orders.BindReservation(batch, order.OrderId, bound.Copy());
                                    var bindCommit = _save.Commit(batch);
                                    if (!bindCommit.Succeeded) return bindCommit.ToOperationResult(bound.OrderId);
                                }
                                order = bound;
                            }
                            else
                            {
                                pendingFailure ??= OperationResult.PendingRecovery(new ErrorCode("checkout_retry_required"), order.OrderId);
                                continue;
                            }
                        }
                        else
                        {
                            pendingFailure ??= OperationResult.PendingRecovery(new ErrorCode("checkout_retry_required"), order.OrderId);
                            continue;
                        }
                    }

                    var stashKey = (ownerSnapshot.Scope.StorageId, order.OrderId);
                    if (string.IsNullOrEmpty(order.StoreToken) && _stashedOwnerTokens.TryGetValue(stashKey, out var stashedToken))
                    {
                        var restored = order.Copy();
                        restored.StoreToken = stashedToken;
                        restored.State = PurchaseOrderState.StorePending;
                        var stashCommit = _processor.PersistOrder(restored);
                        if (!stashCommit.Succeeded) return stashCommit.ToOperationResult(order.OrderId);
                        order = restored;
                    }

                    // Protocol Family A orders without a receipt token (crashed before store returned) cannot be verified
                    if (order.ProtocolFamily == PurchaseProtocolFamily.ReceiptPull &&
                        !order.Verified && string.IsNullOrEmpty(order.StoreToken))
                    {
                        // Only this state proves the store was never invoked. After dispatch
                        // a missing receipt must remain available for store reconciliation.
                        if (order.State == PurchaseOrderState.IntentPersisted)
                        {
                            var abandoned = order.Copy();
                            abandoned.State = PurchaseOrderState.Cancelled;
                            abandoned.Acknowledged = true;
                            var commit = _processor.PersistOrder(abandoned);
                            if (!commit.Succeeded) return commit.ToOperationResult(order.OrderId);
                            continue;
                        }

                        if (_channel is IStorePendingTransactionQuery storeQuery)
                        {
                            var sku = _catalog.TryGetProduct(order.ProductId, out var prodDef)
                                ? prodDef.ResolveStoreSku(order.StoreId)
                                : order.ProductId;
                            var queryRes = await storeQuery.TryQueryPendingReceiptAsync(order.ProductId, sku, order.OrderId, txCt);
                            if (!_session.IsCurrent(ownerSnapshot))
                                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);
                            if (queryRes.Succeeded)
                            {
                                if (string.IsNullOrEmpty(queryRes.Value))
                                {
                                    var confirmedUnpaid = order.Copy();
                                    confirmedUnpaid.State = PurchaseOrderState.Cancelled;
                                    confirmedUnpaid.Acknowledged = true;
                                    var commit = _processor.PersistOrder(confirmedUnpaid);
                                    if (!commit.Succeeded) return commit.ToOperationResult(order.OrderId);
                                    continue;
                                }
                                var recovered = order.Copy();
                                recovered.StoreToken = queryRes.Value;
                                recovered.State = PurchaseOrderState.StorePending;
                                var commitTok = _processor.PersistOrder(recovered);
                                if (!commitTok.Succeeded) return commitTok.ToOperationResult(order.OrderId);
                                order = recovered;
                            }
                            else
                            {
                                pendingFailure ??= OperationResult.PendingRecovery(new ErrorCode("receipt_required"), order.OrderId);
                                continue;
                            }
                        }
                        else
                        {
                            pendingFailure ??= OperationResult.PendingRecovery(new ErrorCode("receipt_required"), order.OrderId);
                            continue;
                        }
                    }

                    var r = await _processor.ProcessAsync(order, ownerSnapshot, txCt, _session);
                    if (r.Succeeded)
                        _stashedOwnerTokens.Remove(stashKey);
                    else if (r.IsPendingRecovery && r.Reason == ErrorCode.OwnerChanged)
                        return r; // Stop processing the retired account, including local reconciliation.
                    // A confirmed PENDING response is normal. A failed poll is not.
                    // Keep processing other orders, then report the retryable failure.
                    else if (r.IsPendingRecovery && r.Reason != ErrorCode.NotReady && !pendingFailure.HasValue)
                        pendingFailure = r;
                    else if (!r.IsPendingRecovery && !firstFailure.HasValue)
                        firstFailure = r; // Isolate poison-pill orders
                }

                if (!_session.IsCurrent(ownerSnapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged);

                var reconcileRes = _fulfillment != null ? _fulfillment.ReconcileAllPending() : OperationResult.Completed();
                if (!reconcileRes.Succeeded) return reconcileRes;
                return firstFailure ?? pendingFailure ?? OperationResult.Completed();
            }
            finally
            {
                PurchaseGeneration++;
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> AttachRecoveredReceiptAsync(string orderId, string storeTransactionToken, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(storeTransactionToken))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var ownerSnapshot = _session.Current;
            if (!ownerSnapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_transactionBusy) return OperationResult.Unavailable(ErrorCode.Busy);

            _transactionBusy = true;
            PurchaseGeneration++;
            try
            {
                var order = _orders.Find(orderId);
                if (order == null || !string.Equals(order.OwnerStorageId, ownerSnapshot.Scope.StorageId, StringComparison.Ordinal))
                    return OperationResult.Rejected(ErrorCode.NotFound);
                if (PendingOrderLedgerModel.IsTerminal(order))
                    return OperationResult.Completed(order.OrderId);
                if (order.ProtocolFamily != PurchaseProtocolFamily.ReceiptPull || order.Verified)
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);

                var updated = order.Copy();
                updated.StoreToken = storeTransactionToken;
                updated.State = PurchaseOrderState.StorePending;
                var commit = _processor.PersistOrder(updated);
                if (!commit.Succeeded) return commit.ToOperationResult(order.OrderId);
                return await _processor.ProcessAsync(updated, ownerSnapshot, _guard.TransactionToken, _session);
            }
            finally
            {
                PurchaseGeneration++;
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> AbandonUnverifiedOrderAsync(string orderId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(orderId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var ownerSnapshot = _session.Current;
            if (!ownerSnapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_transactionBusy) return OperationResult.Unavailable(ErrorCode.Busy);

            _transactionBusy = true;
            PurchaseGeneration++;
            try
            {
                var order = _orders.Find(orderId);
                if (order == null || !string.Equals(order.OwnerStorageId, ownerSnapshot.Scope.StorageId, StringComparison.Ordinal))
                    return OperationResult.Rejected(ErrorCode.NotFound);
                if (PendingOrderLedgerModel.IsTerminal(order))
                    return OperationResult.Completed(order.OrderId);
                if (order.Verified || order.State >= PurchaseOrderState.Verified)
                    return OperationResult.Rejected(ErrorCode.VerificationFailed);

                if (order.ProtocolFamily == PurchaseProtocolFamily.ReceiptPull)
                {
                    if (!string.IsNullOrEmpty(order.StoreToken))
                        return OperationResult.Rejected(ErrorCode.VerificationFailed);
                }
                else
                {
                    if (order.State != PurchaseOrderState.Created)
                        return OperationResult.Rejected(ErrorCode.VerificationFailed);
                    if (_gateway is IOrderReservationQuery resQuery)
                    {
                        var lookup = await resQuery.LookupReservationAsync(
                            ownerSnapshot.Scope.StorageId, order.OrderId, order.ProductId, order.StoreId, _guard.TransactionToken);
                        if (!_session.IsCurrent(ownerSnapshot))
                            return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
                        if (lookup.IsPendingRecovery) return lookup.WithoutValue();
                        if (lookup.Succeeded && !string.IsNullOrWhiteSpace(lookup.Value))
                            return OperationResult.Rejected(new ErrorCode("order_pending"), lookup.Value);
                    }
                }

                var cancelled = order.Copy();
                cancelled.State = PurchaseOrderState.Cancelled;
                cancelled.Acknowledged = true;
                var commit = _processor.PersistOrder(cancelled);
                return commit.Succeeded ? OperationResult.Completed(order.OrderId) : commit.ToOperationResult(order.OrderId);
            }
            finally
            {
                PurchaseGeneration++;
                _transactionBusy = false;
            }
        }

        public async UniTask<OperationResult> ProcessRefundAsync(EntitlementRevocationContext revocation, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(revocation.EntitlementId) && string.IsNullOrWhiteSpace(revocation.OrderId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (!revocation.RevocationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            var ownerSnapshot = _session.Current;
            if (!ownerSnapshot.IsReady)
                return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_transactionBusy)
                return OperationResult.Unavailable(ErrorCode.Busy);

            _transactionBusy = true;
            try
            {
                if (revocation.IsUnpaidCancellation)
                {
                    var prior = _orders.Find(revocation.OrderId);
                    if (prior == null) return OperationResult.Completed(revocation.RevocationId.Value);
                    // Already settled cancellations can be historical guest records after migration.
                    if (prior.State == PurchaseOrderState.Cancelled && prior.Acknowledged && !prior.Verified &&
                        prior.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll)
                        return OperationResult.Completed(revocation.RevocationId.Value);
                    // Old clients labelled even unpaid reversals Refunded. Correct them only
                    // for unverified push orders, without touching paid grants or entitlements.
                    if (prior.OwnerStorageId != ownerSnapshot.Scope.StorageId ||
                        prior.ProtocolFamily != PurchaseProtocolFamily.OrderPrecreatePushPoll || prior.Verified ||
                        (prior.State >= PurchaseOrderState.Verified && prior.State <= PurchaseOrderState.Completed))
                        return OperationResult.Rejected(ErrorCode.VerificationFailed);
                    var cancelled = prior.Copy();
                    cancelled.State = PurchaseOrderState.Cancelled;
                    cancelled.Acknowledged = true;
                    return _processor.PersistOrder(cancelled).ToOperationResult(revocation.RevocationId.Value);
                }

                // Commit the paid reversal first. A commercial write failure can retry the
                // same order without repeating its debit or losing the entitlement callback.
                if (revocation.LocalPaid != null)
                {
                    if (_fulfillment == null) return OperationResult.Unavailable(ErrorCode.NotReady);
                    var reversal = _fulfillment.ReversePaidOrder(revocation.OrderId, revocation.LocalPaid);
                    if (!reversal.Succeeded) return reversal;
                    if (!_session.IsCurrent(ownerSnapshot))
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, revocation.RevocationId.Value);
                }

                bool newlyRevoked;
                using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
                {
                    newlyRevoked = _entitlements.RevokeInBatch(batch, revocation);
                    if (!string.IsNullOrWhiteSpace(revocation.OrderId))
                    {
                        var ord = _orders.Find(revocation.OrderId);
                        if (ord != null && ord.State != PurchaseOrderState.Refunded)
                        {
                            var refunded = ord.Copy();
                            refunded.State = PurchaseOrderState.Refunded;
                            refunded.Acknowledged = true;
                            _orders.Upsert(batch, refunded);
                            newlyRevoked = true;
                        }
                    }

                    if (newlyRevoked)
                    {
                        var commit = _save.Commit(batch);
                        if (!commit.Succeeded)
                        {
                            if (commit.Status == SaveCommitStatus.Indeterminate)
                                _entitlements.MarkPendingSideEffects(revocation.RevocationId);
                            return commit.ToOperationResult(revocation.RevocationId.Value);
                        }
                    }
                }

                if ((newlyRevoked || _entitlements.HasPendingSideEffects(revocation.RevocationId)) && _session.IsCurrent(ownerSnapshot))
                    await _entitlements.DispatchRevocationSideEffectsAsync(revocation, _guard.TransactionToken,
                        () => _session.IsCurrent(ownerSnapshot));
                if (!_session.IsCurrent(ownerSnapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, revocation.RevocationId.Value);

                return OperationResult.Completed(revocation.RevocationId.Value);
            }
            finally
            {
                _transactionBusy = false;
            }
        }
    }
}
