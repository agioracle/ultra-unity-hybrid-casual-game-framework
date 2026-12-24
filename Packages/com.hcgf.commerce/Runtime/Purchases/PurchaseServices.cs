using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Commerce.Purchases
{
    public enum PurchaseOrderState : byte
    {
        Created = 0,
        IntentPersisted = 1,
        Dispatched = 2,
        StorePending = 3,
        Verified = 4,
        Fulfilled = 5,
        Confirmed = 6,
        Completed = 7,
        Cancelled = 8,
        Refunded = 9
    }

    public sealed class EntitlementLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.entitlements";
        private readonly HashSet<string> _entitlements = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _revocations = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyCollection<string> ActiveEntitlements => _entitlements;

        public bool HasEntitlement(string entitlementId)
            => !string.IsNullOrWhiteSpace(entitlementId) && _entitlements.Contains(entitlementId);

        public void Grant(ISaveBatch commercialBatch, string entitlementId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("EntitlementLedgerModel must mutate in CommercialLedger.");
            if (string.IsNullOrWhiteSpace(entitlementId)) return;
            if (_entitlements.Add(entitlementId))
                commercialBatch.MarkDirty(this);
        }

        public bool Revoke(ISaveBatch commercialBatch, string entitlementId, OperationId revocationId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("EntitlementLedgerModel must mutate in CommercialLedger.");
            if (!revocationId.IsValid || !_revocations.Add(revocationId.Value)) return false;
            _entitlements.Remove(entitlementId);
            commercialBatch.MarkDirty(this);
            return true;
        }

        public void ResetToDefault() { _entitlements.Clear(); _revocations.Clear(); }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _entitlements.Count);
            foreach (var e in _entitlements) SaveBinaryIO.WriteString(w, e);
            SaveBinaryIO.WriteInt32(w, _revocations.Count);
            foreach (var r in _revocations) SaveBinaryIO.WriteString(w, r);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var ec)) return;
            for (var i = 0; i < ec; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var e)) _entitlements.Add(e);
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var rc)) return;
            for (var i = 0; i < rc; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var r)) _revocations.Add(r);
        }
    }

    public sealed class PendingPurchaseOrder
    {
        public string OrderId { get; set; }
        public string ProductId { get; set; }
        public string StoreId { get; set; }
        public string OwnerStorageId { get; set; }
        public PurchaseProtocolFamily ProtocolFamily { get; set; }
        public string StoreToken { get; set; }
        public PurchaseOrderState State { get; set; } = PurchaseOrderState.Created;
        public bool Verified { get; set; }
        public bool Acknowledged { get; set; }
        public double PriceUsd { get; set; }
        public string CurrencyCode { get; set; } = "USD";
    }

    public sealed class PendingOrderLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.pending_orders";
        private readonly List<PendingPurchaseOrder> _orders = new List<PendingPurchaseOrder>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<PendingPurchaseOrder> Orders => _orders;

        public PendingPurchaseOrder Find(string orderId)
        {
            for (var i = 0; i < _orders.Count; i++)
                if (string.Equals(_orders[i].OrderId, orderId, StringComparison.Ordinal))
                    return _orders[i];
            return null;
        }

        public void Upsert(ISaveBatch commercialBatch, PendingPurchaseOrder order)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("PendingOrderLedgerModel must mutate in CommercialLedger.");
            for (var i = 0; i < _orders.Count; i++)
            {
                if (string.Equals(_orders[i].OrderId, order.OrderId, StringComparison.Ordinal))
                {
                    _orders[i] = order;
                    commercialBatch.MarkDirty(this);
                    return;
                }
            }
            _orders.Add(order);
            commercialBatch.MarkDirty(this);
        }

        public void ResetToDefault() => _orders.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _orders.Count);
            for (var i = 0; i < _orders.Count; i++)
            {
                var o = _orders[i];
                SaveBinaryIO.WriteString(w, o.OrderId);
                SaveBinaryIO.WriteString(w, o.ProductId);
                SaveBinaryIO.WriteString(w, o.OwnerStorageId);
                SaveBinaryIO.WriteByte(w, (byte)o.ProtocolFamily);
                SaveBinaryIO.WriteString(w, o.StoreToken);
                SaveBinaryIO.WriteBool(w, o.Verified);
                SaveBinaryIO.WriteBool(w, o.Acknowledged);
                SaveBinaryIO.WriteByte(w, (byte)o.State);
                SaveBinaryIO.WriteString(w, o.StoreId ?? string.Empty);
                SaveBinaryIO.WriteString(w, o.CurrencyCode ?? "USD");
                SaveBinaryIO.WriteInt64(w, BitConverter.DoubleToInt64Bits(o.PriceUsd));
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count)) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var oid)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var pid)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var owner)) break;
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var fam)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var tok)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var ver)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var ack)) break;

                var state = ack ? PurchaseOrderState.Completed : (ver ? PurchaseOrderState.Fulfilled : PurchaseOrderState.IntentPersisted);
                var storeId = string.Empty;
                var currency = "USD";
                var price = 0.0;
                if (off < p.Length && SaveBinaryIO.TryReadByte(p, ref off, out var stByte)) state = (PurchaseOrderState)stByte;
                if (off < p.Length && SaveBinaryIO.TryReadString(p, ref off, out var sid)) storeId = sid;
                if (off < p.Length && SaveBinaryIO.TryReadString(p, ref off, out var cur)) currency = string.IsNullOrEmpty(cur) ? "USD" : cur;
                if (off < p.Length && SaveBinaryIO.TryReadInt64(p, ref off, out var bits)) price = BitConverter.Int64BitsToDouble(bits);

                _orders.Add(new PendingPurchaseOrder
                {
                    OrderId = oid, ProductId = pid, StoreId = storeId, OwnerStorageId = owner,
                    ProtocolFamily = (PurchaseProtocolFamily)fam, StoreToken = tok,
                    Verified = ver, Acknowledged = ack, State = state, PriceUsd = price, CurrencyCode = currency
                });
            }
        }
    }

    public sealed class VerifiedOrderGrant
    {
        public string OrderId { get; set; }
        public string EntitlementId { get; set; }
        public RewardSpec LocalRewards { get; set; }
        public bool IsPendingServerPush { get; set; }
        public double PriceUsd { get; set; }
        public string CurrencyCode { get; set; } = "USD";
    }

    /// <summary>
    /// Standard commercial BFF contract implemented by Server/hcgf-bff Go + Gin backend.
    /// </summary>
    public interface IBffPurchaseClient
    {
        UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeToken, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct);
    }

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
            LifecycleScopeRegistry scopes = null)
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
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (!_session.Current.IsReady)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
            if (_remoteConfig != null && _remoteConfig.IsEmergencyStopped("kill_iap") &&
                !string.Equals(operation, "recover", StringComparison.OrdinalIgnoreCase))
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.Disabled);
            if (PaymentCapability == StorePaymentCapability.Disabled)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            return _channel.CheckReadiness(operation);
        }

        public async UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(productId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var ready = CheckReadiness("purchase");
            if (!ready.IsReady) return OperationResult.Unavailable(ready.Reason);

            // Detach commercial transaction from UI Window CancellationToken (Ch 8)!
            var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;

            var snapshot = _session.Current;
            var ownerId = snapshot.Scope.StorageId;
            string orderId;

            if (_channel.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll)
            {
                var pre = await _bff.PrecreateOrderAsync(ownerId, productId, _channel.StoreId, txCt);
                if (!pre.Succeeded) return pre.WithoutValue();
                orderId = pre.Value;
            }
            else
            {
                orderId = "ord_" + Guid.NewGuid().ToString("N");
            }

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
            PersistOrder(pending);
            _tracer?.Record(opId, "dispatched", _channel.StoreId);

            var checkout = await _channel.ExecuteStoreCheckoutAsync(productId, productId, orderId, txCt);
            if (checkout.IsPendingRecovery)
            {
                pending.State = PurchaseOrderState.StorePending;
                PersistOrder(pending);
                _tracer?.Record(opId, "store_pending", orderId);
                return checkout.WithoutValue();
            }
            if (!checkout.Succeeded)
            {
                // Clean up cancelled / rejected checkout so RecoverPendingAsync never retries dead orders forever
                pending.State = PurchaseOrderState.Cancelled;
                pending.Acknowledged = true;
                PersistOrder(pending);
                _tracer?.Record(opId, "order_cancelled", checkout.Reason.ToString());
                return checkout.WithoutValue();
            }

            // Strict owner fencing: if account switched during store UI, keep order owned by original player!
            if (!_session.IsCurrent(snapshot))
            {
                pending.StoreToken = checkout.Value;
                pending.State = PurchaseOrderState.StorePending;
                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);
            }

            pending.StoreToken = checkout.Value;
            pending.State = PurchaseOrderState.StorePending;
            PersistOrder(pending);

            return await VerifyAndFulfillAsync(pending, snapshot, txCt);
        }

        public async UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default)
        {
            var snapshot = _session.Current;
            if (!snapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
            // Note: RecoverPendingAsync intentionally STILL runs even when "kill_iap" blocks new sales (Ch 10.4)!
            var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;

            for (var i = 0; i < _orders.Orders.Count; i++)
            {
                var order = _orders.Orders[i];
                if (order.Acknowledged || order.State == PurchaseOrderState.Completed ||
                    order.State == PurchaseOrderState.Cancelled || order.State == PurchaseOrderState.Refunded)
                    continue;
                if (!string.Equals(order.OwnerStorageId, snapshot.Scope.StorageId, StringComparison.Ordinal))
                    continue;

                var r = await VerifyAndFulfillAsync(order, snapshot, txCt);
                if (!r.Succeeded && !r.IsPendingRecovery)
                    return r;
            }

            _reconciler?.ReconcileAllPending();
            return OperationResult.Completed();
        }

        public async UniTask<OperationResult> ProcessRefundRevocationAsync(string entitlementId, OperationId revocationId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(entitlementId) || !revocationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            bool newlyRevoked;
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                newlyRevoked = _entitlements.Revoke(batch, entitlementId, revocationId);
                var commit = _save.Commit(batch);
                if (!commit.Succeeded) return commit.ToOperationResult(revocationId.Value);
            }

            if (newlyRevoked)
            {
                var txCt = _scopes != null ? _scopes.TransactionScope.Token : CancellationToken.None;
                for (var i = 0; i < _revocationHandlers.Count; i++)
                    await _revocationHandlers[i].HandleRevocationAsync(entitlementId, revocationId, txCt);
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
                    return verifyRes.WithoutValue();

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

                if (_reconciler != null && grant.LocalRewards != null && grant.LocalRewards.Items.Count > 0)
                {
                    var st = _reconciler.StageVerifiedLocalRewards(opId, "iap:" + order.ProductId, grant.LocalRewards);
                    if (!st.Succeeded) return st;
                    var rec = _reconciler.ReconcileAllPending();
                    if (!rec.Succeeded) return rec;
                    var authRes = await _reconciler.FulfillAuthoritativeIfNeededAsync(opId, "iap:" + order.ProductId, grant.LocalRewards, txCt);
                    if (!authRes.Succeeded) return authRes;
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
            }

            order.State = PurchaseOrderState.Confirmed;
            _tracer?.Record(opId, "confirmed", order.OrderId);

            order.Acknowledged = true;
            order.State = PurchaseOrderState.Completed;
            PersistOrder(order);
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
