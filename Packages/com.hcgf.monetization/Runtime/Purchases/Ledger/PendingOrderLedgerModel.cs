using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;

namespace HCGF.Monetization.Purchases.Ledger
{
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

        internal PendingPurchaseOrder Copy() => (PendingPurchaseOrder)MemberwiseClone();

        public PurchaseOrderSnapshot ToSnapshot()
            => new PurchaseOrderSnapshot(OrderId, ProductId, StoreId, State, Verified, Acknowledged);
    }

    /// <summary>
    /// Durable IAP order ledger persisted in SaveBucket.CommercialLedger.
    /// Never prunes non-terminal orders; prunes old terminal audit entries beyond capacity.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class PendingOrderLedgerModel : ISaveableModel, IPurchaseOrderQuery
    {
        public const string Key = "hcgf.monetization.pending_orders";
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

        public bool TryGetOrder(string orderId, out PurchaseOrderSnapshot snapshot)
        {
            var found = Find(orderId);
            if (found == null)
            {
                snapshot = default;
                return false;
            }
            snapshot = found.ToSnapshot();
            return true;
        }

        public IReadOnlyList<PurchaseOrderSnapshot> GetPendingOrders()
        {
            var list = new List<PurchaseOrderSnapshot>();
            for (var i = 0; i < _orders.Count; i++)
                if (!IsTerminal(_orders[i]))
                    list.Add(_orders[i].ToSnapshot());
            return list;
        }

        public void Upsert(ISaveBatch commercialBatch, PendingPurchaseOrder order)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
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

        public static bool IsTerminal(PendingPurchaseOrder o)
            => o.Acknowledged || o.State == PurchaseOrderState.Completed ||
               o.State == PurchaseOrderState.Cancelled || o.State == PurchaseOrderState.Refunded;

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
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var stByte)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var sid)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var cur)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var bits)) break;

                _orders.Add(new PendingPurchaseOrder
                {
                    OrderId = oid,
                    ProductId = pid,
                    StoreId = sid,
                    OwnerStorageId = owner,
                    ProtocolFamily = (PurchaseProtocolFamily)fam,
                    StoreToken = tok,
                    Verified = ver,
                    Acknowledged = ack,
                    State = (PurchaseOrderState)stByte,
                    PriceUsd = BitConverter.Int64BitsToDouble(bits),
                    CurrencyCode = string.IsNullOrEmpty(cur) ? "USD" : cur
                });
            }
        }
    }
}
