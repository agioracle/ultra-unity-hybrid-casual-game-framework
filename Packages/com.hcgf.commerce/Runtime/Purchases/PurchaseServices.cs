using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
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
    public sealed class EntitlementLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.entitlements";
        private readonly HashSet<string> _owned = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _revocations = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;

        public bool HasEntitlement(string entitlementId)
            => !string.IsNullOrWhiteSpace(entitlementId) && _owned.Contains(entitlementId);

        public void Grant(ISaveBatch commercialBatch, string entitlementId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("Entitlements must mutate in CommercialLedger.");
            if (!string.IsNullOrWhiteSpace(entitlementId) && _owned.Add(entitlementId))
                commercialBatch.MarkDirty(this);
        }

        public bool Revoke(ISaveBatch commercialBatch, string entitlementId, OperationId revocationId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("Entitlements must mutate in CommercialLedger.");
            if (!revocationId.IsValid || !_revocations.Add(revocationId.Value)) return false;
            _owned.Remove(entitlementId);
            commercialBatch.MarkDirty(this);
            return true;
        }

        public void ResetToDefault()
        {
            _owned.Clear();
            _revocations.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _owned.Count);
            foreach (var e in _owned) SaveBinaryIO.WriteString(w, e);
            SaveBinaryIO.WriteInt32(w, _revocations.Count);
            foreach (var r in _revocations) SaveBinaryIO.WriteString(w, r);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var oc)) return;
            for (var i = 0; i < oc; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var e)) _owned.Add(e);
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var rc)) return;
            for (var i = 0; i < rc; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var r)) _revocations.Add(r);
        }
    }

    public sealed class PendingPurchaseOrder
    {
        public string OrderId { get; set; }
        public string ProductId { get; set; }
        public string OwnerStorageId { get; set; }
        public PurchaseProtocolFamily ProtocolFamily { get; set; }
        public string StoreToken { get; set; }
        public bool Verified { get; set; }
        public bool Acknowledged { get; set; }
    }

    public sealed class PendingOrderLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.pending_orders";
        private readonly List<PendingPurchaseOrder> _orders = new List<PendingPurchaseOrder>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<PendingPurchaseOrder> Orders => _orders;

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
                _orders.Add(new PendingPurchaseOrder
                {
                    OrderId = oid, ProductId = pid, OwnerStorageId = owner,
                    ProtocolFamily = (PurchaseProtocolFamily)fam, StoreToken = tok,
                    Verified = ver, Acknowledged = ack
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
    }

    public interface IBffPurchaseClient
    {
        UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeToken, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct);
    }

    /// <summary>
    /// Dual-Protocol IAP service supporting:
    /// - Protocol Family A (ReceiptPull: Apple/Google)
    /// - Protocol Family B (OrderPrecreatePushPoll: WeChat Midas / Douyin)
    /// Enforces owner session fencing, two-phase crash-safe fulfillment, and refund revocation.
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
            ISimulationFaultSource faults = null)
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
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (!_session.Current.IsReady)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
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

            var snapshot = _session.Current;
            var ownerId = snapshot.Scope.StorageId;
            string orderId;

            // Protocol Family B precreates server order BEFORE checkout; Family A generates client nonce
            if (_channel.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll)
            {
                var pre = await _bff.PrecreateOrderAsync(ownerId, productId, _channel.StoreId, ct);
                if (!pre.Succeeded) return pre.WithoutValue();
                orderId = pre.Value;
            }
            else
            {
                orderId = "ord_" + Guid.NewGuid().ToString("N");
            }

            var opId = OperationId.Compose("iap", orderId);
            _tracer?.Record(opId, "order_started", $"{_channel.ProtocolFamily}:{productId}");

            var pending = new PendingPurchaseOrder
            {
                OrderId = orderId,
                ProductId = productId,
                OwnerStorageId = ownerId,
                ProtocolFamily = _channel.ProtocolFamily
            };
            PersistOrder(pending);

            var checkout = await _channel.ExecuteStoreCheckoutAsync(productId, productId, orderId, ct);
            if (!checkout.Succeeded)
                return checkout.WithoutValue();

            // Strict owner fencing: if account switched during store UI, DO NOT credit the new account!
            if (!_session.IsCurrent(snapshot))
                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, orderId);

            pending.StoreToken = checkout.Value;
            PersistOrder(pending);

            return await VerifyAndFulfillAsync(pending, snapshot, ct);
        }

        public async UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default)
        {
            var snapshot = _session.Current;
            if (!snapshot.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);

            for (var i = 0; i < _orders.Orders.Count; i++)
            {
                var order = _orders.Orders[i];
                if (order.Acknowledged) continue;
                // Strict owner isolation: never settle another player's pending order!
                if (!string.Equals(order.OwnerStorageId, snapshot.Scope.StorageId, StringComparison.Ordinal))
                    continue;

                var r = await VerifyAndFulfillAsync(order, snapshot, ct);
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
                for (var i = 0; i < _revocationHandlers.Count; i++)
                    await _revocationHandlers[i].HandleRevocationAsync(entitlementId, revocationId, ct);
            }
            return OperationResult.Completed(revocationId.Value);
        }

        private async UniTask<OperationResult> VerifyAndFulfillAsync(PendingPurchaseOrder order, PlayerSessionSnapshot snapshot, CancellationToken ct)
        {
            var opId = OperationId.Compose("iap", order.OrderId);
            var verifyRes = order.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll
                ? await _bff.PollOrderStatusAsync(order.OwnerStorageId, order.OrderId, ct)
                : await _bff.VerifyReceiptAsync(order.OwnerStorageId, order.OrderId, order.ProductId, order.StoreToken, ct);

            if (!verifyRes.Succeeded)
                return verifyRes.WithoutValue();

            if (!_session.IsCurrent(snapshot))
                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);

            var grant = verifyRes.Value;
            if (grant.IsPendingServerPush)
                return OperationResult.PendingRecovery(ErrorCode.NotReady, order.OrderId);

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
            }

            order.Verified = true;
            if (!string.IsNullOrEmpty(order.StoreToken))
            {
                var ack = await _channel.AcknowledgeOrConsumeAsync(order.StoreToken, ct);
                if (!ack.Succeeded) return ack;
            }
            order.Acknowledged = true;
            PersistOrder(order);
            MultiProviderFanout.InvokeEach(_attributions, a => a.ReportPurchaseRevenue(order.ProductId, 0.0, "USD", order.OrderId));
            _tracer?.Record(opId, "order_completed", order.ProductId);
            return OperationResult.Completed(order.OrderId);
        }

        private void PersistOrder(PendingPurchaseOrder order)
        {
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                _orders.Upsert(batch, order);
                _save.Commit(batch);
            }
        }
    }
}
