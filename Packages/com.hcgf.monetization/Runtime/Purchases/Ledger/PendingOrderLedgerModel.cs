using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;

namespace HCGF.Monetization.Purchases.Ledger
{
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

        // Atomic handoff: the durable request key must survive until the server order
        // and dispatch barrier are both committed in the same commercial frame.
        internal void BindReservation(ISaveBatch batch, string requestId, PendingPurchaseOrder dispatched)
        {
            var prior = Find(requestId);
            if (batch.Bucket != SaveBucket.CommercialLedger || prior == null || prior.State != PurchaseOrderState.Created ||
                prior.OwnerStorageId != dispatched.OwnerStorageId || prior.ProductId != dispatched.ProductId ||
                prior.StoreId != dispatched.StoreId || dispatched.State != PurchaseOrderState.Dispatched ||
                Find(dispatched.OrderId) != null)
                throw new InvalidOperationException("Invalid purchase reservation handoff.");
            batch.MarkDirty(this);
            _orders[_orders.IndexOf(prior)] = dispatched;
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
            => o.IsTerminal;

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
                _orders[i].WriteTo(w);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            if (!PendingPurchaseOrder.TryReadLedger(p, schemaVersion, _orders))
                throw new InvalidOperationException("Invalid pending purchase ledger.");
        }
    }
}
