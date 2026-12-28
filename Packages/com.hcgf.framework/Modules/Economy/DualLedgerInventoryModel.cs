using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;

namespace HCGF.Economy
{
    /// <summary>
    /// Dual-Ledger (free/paid) Economy &amp; Inventory persistence coordinator stored in SaveBucket.HotProgress.
    /// Delegates specialized sub-domains cleanly to CurrencyWalletStore, UniqueItemRegistry,
    /// OfflineRegenTracker, and a bounded EconomyLedgerEntry audit trail.
    /// </summary>
    public sealed class DualLedgerInventoryModel : ISaveableModel, IEconomyQueryPort, ICommercialPreservingSaveModel
    {
        public const string Key = "hcgf.economy.inventory";
        private readonly CurrencyWalletStore _wallet = new CurrencyWalletStore();
        private readonly OfflineRegenTracker _regen = new OfflineRegenTracker();
        private readonly UniqueItemRegistry _uniqueItems = new UniqueItemRegistry();
        private readonly BoundedRingBuffer<EconomyLedgerEntry> _ledger = new BoundedRingBuffer<EconomyLedgerEntry>(256);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public IReadOnlyList<UniqueItemInstance> UniqueItems => _uniqueItems.Items;
        public int LedgerCount => _ledger.Count;
        public EconomyLedgerEntry GetLedgerEntry(int index) => _ledger[index];

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal IReadOnlyList<string> ReadDiagnosticsLedger()
        {
            var rows = new List<string>(LedgerCount);
            for (var i = 0; i < LedgerCount; i++)
            {
                var tx = GetLedgerEntry(i);
                rows.Add($"[{tx.TimestampUtcMs}] {tx.ItemId} free={tx.DeltaFree:+#;-#;0} paid={tx.DeltaPaid:+#;-#;0} src={tx.Source} op={tx.OperationId}");
            }
            return rows;
        }
#endif

        public void SetDynamicCap(string itemId, long cap) => _wallet.SetDynamicCap(itemId, cap);
        public void ConfigureOfflineRegen(RegenResourceConfig cfg) => _regen.Configure(cfg);
        public DualBalance GetBalance(string itemId) => _wallet.GetBalance(itemId);
        public long GetTotal(string itemId) => _wallet.GetTotal(itemId);

        public long Grant(
            ISaveBatch batch,
            string itemId,
            long amount,
            bool isPaid,
            string source,
            OperationId opId,
            long nowUtcMs,
            string policyVersion = "v1",
            bool allowOverflow = true)
        {
            ValidateHotBatch(batch);
            var effective = _wallet.ComputeEffectiveGrant(itemId, amount, allowOverflow, out var overflow);
            if (effective > 0)
            {
                batch.MarkDirty(this);
                _wallet.ApplyGrant(itemId, effective, isPaid);
                PushAudit(itemId, isPaid ? 0 : effective, isPaid ? effective : 0, source, opId.Value, policyVersion, nowUtcMs);
            }
            return overflow;
        }

        public long ClawbackPaid(ISaveBatch batch, string itemId, long amount, string source, OperationId revocationId, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            if (amount <= 0 || _wallet.GetBalance(itemId).Paid <= 0) return 0;
            // Time spent at capacity cannot refill slots opened by this refund.
            if (_regen.IsConfigured(itemId))
                SyncOfflineRegen(batch, itemId, nowUtcMs);
            var before = _wallet.GetTotal(itemId);
            var deducted = _wallet.ApplyClawbackPaid(itemId, amount);
            if (deducted <= 0) return 0;
            batch.MarkDirty(this);
            _regen.ResetAnchorIfDroppedBelowCap(itemId, before, _wallet.GetTotal(itemId), nowUtcMs);
            PushAudit(itemId, 0, -deducted, source ?? "refund_clawback", revocationId.Value, "refund", nowUtcMs);
            return deducted;
        }

        public bool TrySpendBundle(
            ISaveBatch batch,
            IReadOnlyList<ItemAmount> costs,
            SpendOrder order,
            string source,
            OperationId opId,
            long nowUtcMs,
            string policyVersion = "v1")
        {
            ValidateHotBatch(batch);
            if (costs == null || costs.Count == 0) return true;

            var required = new Dictionary<string, long>(StringComparer.Ordinal);
            for (var i = 0; i < costs.Count; i++)
            {
                var c = costs[i];
                required.TryGetValue(c.ItemId, out var acc);
                required[c.ItemId] = SafeMath.SaturatingAdd(acc, c.Amount);
            }

            // Phase 1: Pure read-only affordability check (zero dirty mutation on failure)
            foreach (var kv in required)
            {
                var bal = _wallet.GetBalance(kv.Key);
                var projectedFree = _regen.ProjectFreeBalance(kv.Key, bal, nowUtcMs);
                var projectedTotal = SafeMath.SaturatingAdd(projectedFree, bal.Paid);
                var available = order == SpendOrder.FreeOnly ? projectedFree
                    : order == SpendOrder.PaidOnly ? bal.Paid
                    : projectedTotal;
                if (available < kv.Value)
                    return false;
            }

            // Phase 2: Sync offline regen & deduct atomically
            foreach (var kv in required)
                if (_regen.IsConfigured(kv.Key))
                    SyncOfflineRegen(batch, kv.Key, nowUtcMs);

            batch.MarkDirty(this);
            foreach (var kv in required)
            {
                var (spendFree, spendPaid, before, after) = _wallet.ApplySpend(kv.Key, kv.Value, order);
                _regen.ResetAnchorIfDroppedBelowCap(kv.Key, before.Total, after.Total, nowUtcMs);
                PushAudit(kv.Key, -spendFree, -spendPaid, source, opId.Value, policyVersion, nowUtcMs);
            }

            return true;
        }

        public bool HasUniqueItem(string instanceId) => _uniqueItems.Contains(instanceId);

        public bool AddUniqueItem(ISaveBatch batch, string instanceId, string itemId, long expiresAtUtcMs = 0, string source = "grant", OperationId opId = default, long nowUtcMs = 0)
        {
            ValidateHotBatch(batch);
            if (!_uniqueItems.TryAdd(instanceId, itemId, expiresAtUtcMs)) return false;
            batch.MarkDirty(this);
            PushAudit(itemId, 1, 0, source ?? "unique_add", opId.IsValid ? opId.Value : instanceId, "v1", nowUtcMs);
            return true;
        }

        public bool TryRemoveUniqueItem(ISaveBatch batch, string instanceId, string source = "consume", OperationId opId = default, long nowUtcMs = 0)
        {
            ValidateHotBatch(batch);
            if (!_uniqueItems.TryRemove(instanceId, out var itemId)) return false;
            batch.MarkDirty(this);
            PushAudit(itemId, -1, 0, source ?? "unique_remove", opId.IsValid ? opId.Value : instanceId, "v1", nowUtcMs);
            return true;
        }

        public int PruneExpiredUniqueItems(ISaveBatch batch, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            var removed = _uniqueItems.PruneExpired(nowUtcMs);
            if (removed == null || removed.Count == 0) return 0;
            batch.MarkDirty(this);
            for (var i = 0; i < removed.Count; i++)
                PushAudit(removed[i], -1, 0, "unique_expired", "expire", "v1", nowUtcMs);
            return removed.Count;
        }

        public long SyncOfflineRegen(ISaveBatch batch, string itemId, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            var total = _wallet.GetTotal(itemId);
            if (!_regen.TryComputeSync(itemId, total, nowUtcMs, out var gained, out _))
                return 0;

            batch.MarkDirty(this);
            if (gained > 0)
            {
                _wallet.ApplyGrant(itemId, gained, isPaid: false);
                PushAudit(itemId, gained, 0, "offline_regen", "regen", "v1", nowUtcMs);
            }
            return gained;
        }

        public void ResetNonCommercialState()
        {
            _wallet.ClearFreePreservingPaid();
            _regen.Clear();
            _uniqueItems.Clear();
            _ledger.Clear();
        }

        public void ResetToDefault()
        {
            _wallet.Clear();
            _regen.Clear();
            _uniqueItems.Clear();
            _ledger.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            _wallet.Serialize(w);
            _regen.Serialize(w);
            _uniqueItems.Serialize(w);
            SaveBinaryIO.WriteInt32(w, _ledger.Count);
            for (var i = 0; i < _ledger.Count; i++)
            {
                ref readonly var e = ref _ledger[i];
                SaveBinaryIO.WriteString(w, e.ItemId);
                SaveBinaryIO.WriteInt64(w, e.DeltaFree);
                SaveBinaryIO.WriteInt64(w, e.DeltaPaid);
                SaveBinaryIO.WriteString(w, e.Source);
                SaveBinaryIO.WriteString(w, e.OperationId);
                SaveBinaryIO.WriteString(w, e.PolicyVersion);
                SaveBinaryIO.WriteInt64(w, e.TimestampUtcMs);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!_wallet.TryDeserialize(p, ref off)) return;
            if (!_regen.TryDeserialize(p, ref off)) return;
            if (!_uniqueItems.TryDeserialize(p, ref off)) return;
            if (off < p.Length && SaveBinaryIO.TryReadInt32(p, ref off, out var lc) && lc > 0)
            {
                for (var i = 0; i < lc; i++)
                {
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var df)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var dp)) break;
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var src)) break;
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var op)) break;
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var pv)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var ts)) break;
                    var entry = new EconomyLedgerEntry(id, df, dp, src, op, pv, ts);
                    _ledger.Push(in entry);
                }
            }
        }

        private void PushAudit(string itemId, long df, long dp, string source, string opId, string policyVer, long utcMs)
        {
            var entry = new EconomyLedgerEntry(itemId, df, dp, source, opId, policyVer, utcMs);
            _ledger.Push(in entry);
        }

        private static void ValidateHotBatch(ISaveBatch batch)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("DualLedgerInventoryModel must mutate inside SaveBucket.HotProgress.");
        }
    }
}
