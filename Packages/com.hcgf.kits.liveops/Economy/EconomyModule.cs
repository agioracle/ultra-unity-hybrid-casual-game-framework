using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Economy
{
    public enum SpendOrder : byte
    {
        FreeFirst = 0,
        PaidFirst = 1
    }

    public readonly struct DualBalance
    {
        public long Free { get; }
        public long Paid { get; }
        public long Total => SafeMath.SaturatingAdd(Free, Paid);

        public DualBalance(long free, long paid)
        {
            Free = free < 0 ? 0 : free;
            Paid = paid < 0 ? 0 : paid;
        }
    }

    public sealed class UniqueItemInstance
    {
        public string InstanceId { get; set; }
        public string ItemId { get; set; }
        public long ExpiresAtUtcMs { get; set; } // 0 = permanent
    }

    public readonly struct EconomyLedgerEntry
    {
        public string ItemId { get; }
        public long DeltaFree { get; }
        public long DeltaPaid { get; }
        public string Source { get; }
        public string OperationId { get; }
        public string PolicyVersion { get; }
        public long TimestampUtcMs { get; }

        public EconomyLedgerEntry(string itemId, long deltaFree, long deltaPaid, string source, string operationId, string policyVersion, long timestampUtcMs)
        {
            ItemId = itemId;
            DeltaFree = deltaFree;
            DeltaPaid = deltaPaid;
            Source = source ?? string.Empty;
            OperationId = operationId ?? string.Empty;
            PolicyVersion = policyVersion ?? "v1";
            TimestampUtcMs = timestampUtcMs;
        }
    }

    public sealed class RegenResourceConfig
    {
        public string ItemId { get; }
        public long MaxCap { get; }
        public long IntervalMs { get; }

        public RegenResourceConfig(string itemId, long maxCap, long intervalMs)
        {
            ItemId = itemId;
            MaxCap = Math.Max(1, maxCap);
            IntervalMs = Math.Max(1000, intervalMs);
        }
    }

    /// <summary>
    /// Full Dual-Ledger (free/paid) Economy & Inventory model:
    /// - Multi-currency & stackable items with dynamic caps and overflow reporting
    /// - Unique item instances & time-limited expiring items
    /// - Offline resource/energy regeneration via OfflineRegenClock
    /// - Atomic composite bundle spending (all-or-nothing)
    /// - Bounded economy ledger trail for Studio diagnostics
    /// </summary>
    public sealed class DualLedgerInventoryModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.economy.inventory";
        private readonly Dictionary<string, DualBalance> _balances = new Dictionary<string, DualBalance>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _dynamicCaps = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _regenAnchorMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, RegenResourceConfig> _regenConfigs = new Dictionary<string, RegenResourceConfig>(StringComparer.Ordinal);
        private readonly List<UniqueItemInstance> _uniqueItems = new List<UniqueItemInstance>();
        private readonly BoundedRingBuffer<EconomyLedgerEntry> _ledger = new BoundedRingBuffer<EconomyLedgerEntry>(256);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public IReadOnlyList<UniqueItemInstance> UniqueItems => _uniqueItems;
        public int LedgerCount => _ledger.Count;
        public EconomyLedgerEntry GetLedgerEntry(int index) => _ledger[index];

        public void SetDynamicCap(string itemId, long cap)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
                _dynamicCaps[itemId] = Math.Max(0, cap);
        }

        public void ConfigureOfflineRegen(RegenResourceConfig cfg)
        {
            if (cfg != null && !string.IsNullOrWhiteSpace(cfg.ItemId))
                _regenConfigs[cfg.ItemId] = cfg;
        }

        public DualBalance GetBalance(string itemId)
            => !string.IsNullOrWhiteSpace(itemId) && _balances.TryGetValue(itemId, out var b) ? b : default;

        public long GetTotal(string itemId) => GetBalance(itemId).Total;

        public long Grant(ISaveBatch batch, string itemId, long amount, bool isPaid, string source, OperationId opId, long nowUtcMs, string policyVersion = "v1", bool allowOverflow = true)
        {
            ValidateHotBatch(batch);
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0) return 0;

            var cur = GetBalance(itemId);
            var effective = amount;
            long overflow = 0;

            if (!allowOverflow && _dynamicCaps.TryGetValue(itemId, out var cap))
            {
                var room = Math.Max(0L, cap - cur.Total);
                if (effective > room)
                {
                    overflow = effective - room;
                    effective = room;
                }
            }

            if (effective > 0)
            {
                var next = isPaid
                    ? new DualBalance(cur.Free, SafeMath.SaturatingAdd(cur.Paid, effective))
                    : new DualBalance(SafeMath.SaturatingAdd(cur.Free, effective), cur.Paid);
                _balances[itemId] = next;
                var entry = new EconomyLedgerEntry(itemId, isPaid ? 0 : effective, isPaid ? effective : 0, source, opId.Value, policyVersion, nowUtcMs);
                _ledger.Push(in entry);
                batch.MarkDirty(this);
            }

            return overflow;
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

            // Aggregate totals by item first so duplicate items in one bundle are checked atomically!
            var required = new Dictionary<string, long>(StringComparer.Ordinal);
            for (var i = 0; i < costs.Count; i++)
            {
                var c = costs[i];
                required.TryGetValue(c.ItemId, out var acc);
                required[c.ItemId] = SafeMath.SaturatingAdd(acc, c.Amount);
            }

            // Phase 1: All-or-nothing affordability check
            foreach (var kv in required)
                if (GetTotal(kv.Key) < kv.Value)
                    return false;

            // Phase 2: Deduct deterministically across free/paid sub-ledgers
            foreach (var kv in required)
            {
                var cur = GetBalance(kv.Key);
                var need = kv.Value;
                long spendFree;
                long spendPaid;

                if (order == SpendOrder.FreeFirst)
                {
                    spendFree = Math.Min(cur.Free, need);
                    spendPaid = need - spendFree;
                }
                else
                {
                    spendPaid = Math.Min(cur.Paid, need);
                    spendFree = need - spendPaid;
                }

                _balances[kv.Key] = new DualBalance(cur.Free - spendFree, cur.Paid - spendPaid);
                var entry = new EconomyLedgerEntry(kv.Key, -spendFree, -spendPaid, source, opId.Value, policyVersion, nowUtcMs);
                _ledger.Push(in entry);
            }

            batch.MarkDirty(this);
            return true;
        }

        public void AddUniqueItem(ISaveBatch batch, string instanceId, string itemId, long expiresAtUtcMs = 0)
        {
            ValidateHotBatch(batch);
            if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(itemId)) return;
            _uniqueItems.Add(new UniqueItemInstance { InstanceId = instanceId, ItemId = itemId, ExpiresAtUtcMs = expiresAtUtcMs });
            batch.MarkDirty(this);
        }

        public int PruneExpiredUniqueItems(ISaveBatch batch, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            var removed = 0;
            for (var i = _uniqueItems.Count - 1; i >= 0; i--)
            {
                if (_uniqueItems[i].ExpiresAtUtcMs > 0 && _uniqueItems[i].ExpiresAtUtcMs <= nowUtcMs)
                {
                    _uniqueItems.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0) batch.MarkDirty(this);
            return removed;
        }

        public long SyncOfflineRegen(ISaveBatch batch, string itemId, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            if (!_regenConfigs.TryGetValue(itemId, out var cfg)) return 0;

            var cur = GetBalance(itemId);
            if (!_regenAnchorMs.TryGetValue(itemId, out var anchor))
            {
                _regenAnchorMs[itemId] = nowUtcMs;
                batch.MarkDirty(this);
                return 0;
            }

            var result = OfflineRegenClock.Compute(cur.Total, cfg.MaxCap, anchor, nowUtcMs, cfg.IntervalMs);
            _regenAnchorMs[itemId] = result.NewAnchorUtcMs;
            if (result.Gained > 0)
            {
                _balances[itemId] = new DualBalance(SafeMath.SaturatingAdd(cur.Free, result.Gained), cur.Paid);
                var entry = new EconomyLedgerEntry(itemId, result.Gained, 0, "offline_regen", "regen", "v1", nowUtcMs);
                _ledger.Push(in entry);
            }
            batch.MarkDirty(this);
            return result.Gained;
        }

        public void ResetToDefault()
        {
            _balances.Clear();
            _regenAnchorMs.Clear();
            _uniqueItems.Clear();
            _ledger.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _balances.Count);
            foreach (var kv in _balances)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt64(w, kv.Value.Free);
                SaveBinaryIO.WriteInt64(w, kv.Value.Paid);
            }
            SaveBinaryIO.WriteInt32(w, _regenAnchorMs.Count);
            foreach (var kv in _regenAnchorMs)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt64(w, kv.Value);
            }
            SaveBinaryIO.WriteInt32(w, _uniqueItems.Count);
            for (var i = 0; i < _uniqueItems.Count; i++)
            {
                SaveBinaryIO.WriteString(w, _uniqueItems[i].InstanceId);
                SaveBinaryIO.WriteString(w, _uniqueItems[i].ItemId);
                SaveBinaryIO.WriteInt64(w, _uniqueItems[i].ExpiresAtUtcMs);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var bc)) return;
            for (var i = 0; i < bc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var free)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var paid)) break;
                _balances[id] = new DualBalance(free, paid);
            }
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var rc)) return;
            for (var i = 0; i < rc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var anchor)) break;
                _regenAnchorMs[id] = anchor;
            }
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var uc)) return;
            for (var i = 0; i < uc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var inst)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var exp)) break;
                _uniqueItems.Add(new UniqueItemInstance { InstanceId = inst, ItemId = id, ExpiresAtUtcMs = exp });
            }
        }

        private static void ValidateHotBatch(ISaveBatch batch)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("DualLedgerInventoryModel must mutate inside SaveBucket.HotProgress.");
        }
    }

    public sealed class EconomyFulfillmentPort : IRewardFulfillmentPort
    {
        private readonly DualLedgerInventoryModel _inventory;
        private readonly IClock _clock;

        public EconomyFulfillmentPort(DualLedgerInventoryModel inventory, IClock clock = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _clock = clock;
        }

        public OperationResult PrepareGrantLocal(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId)
        {
            if (reward == null || reward.Items.Count == 0)
                return OperationResult.Completed(operationId.Value);

            var now = _clock?.UtcNowMilliseconds ?? 0L;
            var isPaid = source != null && source.StartsWith("iap:", StringComparison.OrdinalIgnoreCase);
            for (var i = 0; i < reward.Items.Count; i++)
            {
                var item = reward.Items[i];
                if (item.Authority == AssetAuthority.Local)
                    _inventory.Grant(hotProgressBatch, item.ItemId, item.Amount, isPaid, source, operationId, now);
            }
            return OperationResult.Completed(operationId.Value);
        }
    }

    [HcgfModule(Id = "hcgf.kit.economy", DisplayName = "HCGF Dual-Ledger Economy Kit", Order = 140, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(DualLedgerInventoryModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfProvidesCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(DualLedgerInventoryModel))]
    internal sealed class EconomyKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<DualLedgerInventoryModel, ISaveableModel>();
            registrar.RegisterFactory<IRewardFulfillmentPort>(r =>
            {
                var inv = r.Resolve<DualLedgerInventoryModel>();
                r.TryResolve<IClock>(out var clock);
                return new EconomyFulfillmentPort(inv, clock);
            });
        }
    }
}
