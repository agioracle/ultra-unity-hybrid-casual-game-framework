using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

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
            if (string.IsNullOrWhiteSpace(entitlementId) || _entitlements.Contains(entitlementId)) return;
            commercialBatch.MarkDirty(this);
            _entitlements.Add(entitlementId);
        }

        public bool Revoke(ISaveBatch commercialBatch, string entitlementId, OperationId revocationId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("EntitlementLedgerModel must mutate in CommercialLedger.");
            if (!revocationId.IsValid || _revocations.Contains(revocationId.Value)) return false;
            commercialBatch.MarkDirty(this);
            _revocations.Add(revocationId.Value);
            _entitlements.Remove(entitlementId);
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
        public int SchemaVersion => 2;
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
            commercialBatch.MarkDirty(this);
            for (var i = 0; i < _orders.Count; i++)
            {
                if (string.Equals(_orders[i].OrderId, order.OrderId, StringComparison.Ordinal))
                {
                    _orders[i] = order;
                    PruneOldTerminalOrders();
                    return;
                }
            }
            _orders.Add(order);
            PruneOldTerminalOrders();
        }

        private void PruneOldTerminalOrders()
        {
            const int maxTerminalOrders = 128;
            var terminalCount = 0;
            for (var i = 0; i < _orders.Count; i++)
                if (IsTerminal(_orders[i])) terminalCount++;

            var excess = terminalCount - maxTerminalOrders;
            for (var i = 0; i < _orders.Count && excess > 0;)
            {
                if (IsTerminal(_orders[i]))
                {
                    _orders.RemoveAt(i);
                    excess--;
                }
                else i++;
            }
        }

        private static bool IsTerminal(PendingPurchaseOrder o)
            => o.Acknowledged || o.State == PurchaseOrderState.Completed ||
               o.State == PurchaseOrderState.Cancelled || o.State == PurchaseOrderState.Refunded;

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
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return;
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
                if (schemaVersion >= 2)
                {
                    if (!SaveBinaryIO.TryReadByte(p, ref off, out var stByte)) break;
                    state = (PurchaseOrderState)stByte;
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var sid)) break;
                    storeId = sid;
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var cur)) break;
                    currency = string.IsNullOrEmpty(cur) ? "USD" : cur;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var bits)) break;
                    price = BitConverter.Int64BitsToDouble(bits);
                }

                _orders.Add(new PendingPurchaseOrder
                {
                    OrderId = oid, ProductId = pid, StoreId = storeId, OwnerStorageId = owner,
                    ProtocolFamily = (PurchaseProtocolFamily)fam, StoreToken = tok,
                    Verified = ver, Acknowledged = ack, State = state, PriceUsd = price, CurrencyCode = currency
                });
            }
        }
    }

    public sealed class PendingOrderV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => PendingOrderLedgerModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var tmp = new PendingOrderLedgerModel();
            tmp.Deserialize(oldPayload, schemaVersion: 1);
            var writer = new SaveByteBufferWriter(Math.Max(64, oldPayload.Length * 2));
            tmp.Serialize(writer);
            return writer.ToArray();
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
}
