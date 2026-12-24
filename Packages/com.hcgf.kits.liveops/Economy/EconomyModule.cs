using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Debug;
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
        PaidFirst = 1,
        FreeOnly = 2,
        PaidOnly = 3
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
    /// Production Dual-Ledger (free/paid) Economy & Inventory model (Ch 12):
    /// - Multi-currency & stackable items with dynamic caps and overflow reporting
    /// - Unique item instances (dedup, remove, query, ledger trail) & timed expiration
    /// - Offline resource/energy regeneration with safe spend-from-full anchor reset
    /// - Atomic composite bundle spending (FreeFirst / PaidFirst / FreeOnly / PaidOnly)
    /// - Refund clawback for paid balances
    /// - Persisted bounded economy ledger trail surviving restarts & batch rollbacks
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
                batch.MarkDirty(this);
                var next = isPaid
                    ? new DualBalance(cur.Free, SafeMath.SaturatingAdd(cur.Paid, effective))
                    : new DualBalance(SafeMath.SaturatingAdd(cur.Free, effective), cur.Paid);
                _balances[itemId] = next;
                var entry = new EconomyLedgerEntry(itemId, isPaid ? 0 : effective, isPaid ? effective : 0, source, opId.Value, policyVersion, nowUtcMs);
                _ledger.Push(in entry);
            }

            return overflow;
        }

        /// <summary>Deducts paid balance on IAP refund clawback (clamps at 0 and returns actual deducted).</summary>
        public long ClawbackPaid(ISaveBatch batch, string itemId, long amount, string source, OperationId revocationId, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0) return 0;
            var cur = GetBalance(itemId);
            var deducted = Math.Min(cur.Paid, amount);
            if (deducted <= 0) return 0;
            batch.MarkDirty(this);
            _balances[itemId] = new DualBalance(cur.Free, cur.Paid - deducted);
            var entry = new EconomyLedgerEntry(itemId, 0, -deducted, source ?? "refund_clawback", revocationId.Value, "refund", nowUtcMs);
            _ledger.Push(in entry);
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

            // Phase 1: All-or-nothing affordability check respecting SpendOrder constraint
            foreach (var kv in required)
            {
                var bal = GetBalance(kv.Key);
                var available = order == SpendOrder.FreeOnly ? bal.Free
                    : order == SpendOrder.PaidOnly ? bal.Paid
                    : bal.Total;
                if (available < kv.Value)
                    return false;
            }

            // Phase 2: Mark dirty BEFORE mutating so rollback restores atomically on any unexpected exception
            batch.MarkDirty(this);
            foreach (var kv in required)
            {
                var cur = GetBalance(kv.Key);
                var need = kv.Value;
                long spendFree;
                long spendPaid;

                switch (order)
                {
                    case SpendOrder.FreeOnly:
                        spendFree = need; spendPaid = 0; break;
                    case SpendOrder.PaidOnly:
                        spendFree = 0; spendPaid = need; break;
                    case SpendOrder.PaidFirst:
                        spendPaid = Math.Min(cur.Paid, need); spendFree = need - spendPaid; break;
                    default:
                        spendFree = Math.Min(cur.Free, need); spendPaid = need - spendFree; break;
                }

                var nextBal = new DualBalance(cur.Free - spendFree, cur.Paid - spendPaid);
                _balances[kv.Key] = nextBal;

                // Fix spend-from-full offline regen bug: when dropping from >=MaxCap to <MaxCap, anchor regen clock to nowUtcMs!
                if (_regenConfigs.TryGetValue(kv.Key, out var rcfg) && cur.Total >= rcfg.MaxCap && nextBal.Total < rcfg.MaxCap)
                    _regenAnchorMs[kv.Key] = nowUtcMs;

                var entry = new EconomyLedgerEntry(kv.Key, -spendFree, -spendPaid, source, opId.Value, policyVersion, nowUtcMs);
                _ledger.Push(in entry);
            }

            return true;
        }

        public bool HasUniqueItem(string instanceId)
        {
            if (string.IsNullOrWhiteSpace(instanceId)) return false;
            for (var i = 0; i < _uniqueItems.Count; i++)
                if (string.Equals(_uniqueItems[i].InstanceId, instanceId, StringComparison.Ordinal))
                    return true;
            return false;
        }

        public bool AddUniqueItem(ISaveBatch batch, string instanceId, string itemId, long expiresAtUtcMs = 0, string source = "grant", OperationId opId = default, long nowUtcMs = 0)
        {
            ValidateHotBatch(batch);
            if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(itemId)) return false;
            if (HasUniqueItem(instanceId)) return false;
            batch.MarkDirty(this);
            _uniqueItems.Add(new UniqueItemInstance { InstanceId = instanceId, ItemId = itemId, ExpiresAtUtcMs = expiresAtUtcMs });
            var entry = new EconomyLedgerEntry(itemId, 1, 0, source ?? "unique_add", opId.IsValid ? opId.Value : instanceId, "v1", nowUtcMs);
            _ledger.Push(in entry);
            return true;
        }

        public bool TryRemoveUniqueItem(ISaveBatch batch, string instanceId, string source = "consume", OperationId opId = default, long nowUtcMs = 0)
        {
            ValidateHotBatch(batch);
            for (var i = 0; i < _uniqueItems.Count; i++)
            {
                if (string.Equals(_uniqueItems[i].InstanceId, instanceId, StringComparison.Ordinal))
                {
                    var itemId = _uniqueItems[i].ItemId;
                    batch.MarkDirty(this);
                    _uniqueItems.RemoveAt(i);
                    var entry = new EconomyLedgerEntry(itemId, -1, 0, source ?? "unique_remove", opId.IsValid ? opId.Value : instanceId, "v1", nowUtcMs);
                    _ledger.Push(in entry);
                    return true;
                }
            }
            return false;
        }

        public int PruneExpiredUniqueItems(ISaveBatch batch, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            var removed = 0;
            for (var i = _uniqueItems.Count - 1; i >= 0; i--)
            {
                if (_uniqueItems[i].ExpiresAtUtcMs > 0 && _uniqueItems[i].ExpiresAtUtcMs <= nowUtcMs)
                {
                    if (removed == 0) batch.MarkDirty(this);
                    var itemId = _uniqueItems[i].ItemId;
                    _uniqueItems.RemoveAt(i);
                    var entry = new EconomyLedgerEntry(itemId, -1, 0, "unique_expired", "expire", "v1", nowUtcMs);
                    _ledger.Push(in entry);
                    removed++;
                }
            }
            return removed;
        }

        public long SyncOfflineRegen(ISaveBatch batch, string itemId, long nowUtcMs)
        {
            ValidateHotBatch(batch);
            if (!_regenConfigs.TryGetValue(itemId, out var cfg)) return 0;

            batch.MarkDirty(this);
            var cur = GetBalance(itemId);
            if (!_regenAnchorMs.TryGetValue(itemId, out var anchor))
            {
                _regenAnchorMs[itemId] = nowUtcMs;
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
            // Persist bounded ledger trail (backward compatible trailing section)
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

        private static void ValidateHotBatch(ISaveBatch batch)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("DualLedgerInventoryModel must mutate inside SaveBucket.HotProgress.");
        }
    }

    /// <summary>
    /// Pure C# Economy Loop Simulator (Ch 12.3) helping designers validate currency faucet/sink curves,
    /// energy bottlenecks, and paid vs free inflation over N simulated days.
    /// </summary>
    public sealed class EconomySimulationParams
    {
        public int SimulatedDays { get; set; } = 14;
        public int LevelsPerDay { get; set; } = 8;
        public long BaseCoinRewardPerLevel { get; set; } = 120;
        public long CoinSinkPerUpgrade { get; set; } = 450;
        public int UpgradesPerDay { get; set; } = 2;
        public long EnergyCap { get; set; } = 30;
        public long EnergyCostPerLevel { get; set; } = 5;
        public long EnergyRegenMinutes { get; set; } = 10;
    }

    public sealed class EconomySimulationReport
    {
        public long EndingCoins { get; set; }
        public long PeakCoins { get; set; }
        public long MinCoins { get; set; }
        public int EnergyBottleneckDays { get; set; }
        public double FaucetToSinkRatio { get; set; }
    }

    public static class EconomyModelSimulator
    {
        public static EconomySimulationReport Run(EconomySimulationParams p)
        {
            if (p == null) p = new EconomySimulationParams();
            long coins = 0;
            long peak = 0;
            long min = 0;
            long totalFaucet = 0;
            long totalSink = 0;
            var bottlenecks = 0;
            var dailyEnergyBudget = p.EnergyCap + (p.EnergyRegenMinutes > 0 ? (24 * 60) / p.EnergyRegenMinutes : 0);

            for (var day = 1; day <= Math.Max(1, p.SimulatedDays); day++)
            {
                var neededEnergy = p.LevelsPerDay * p.EnergyCostPerLevel;
                var playableLevels = p.EnergyCostPerLevel > 0 ? Math.Min(p.LevelsPerDay, (int)(dailyEnergyBudget / p.EnergyCostPerLevel)) : p.LevelsPerDay;
                if (neededEnergy > dailyEnergyBudget) bottlenecks++;

                var gained = playableLevels * p.BaseCoinRewardPerLevel;
                var spent = p.UpgradesPerDay * p.CoinSinkPerUpgrade;
                totalFaucet += gained;
                totalSink += spent;
                coins += gained - spent;
                if (coins > peak) peak = coins;
                if (coins < min) min = coins;
            }

            return new EconomySimulationReport
            {
                EndingCoins = coins,
                PeakCoins = peak,
                MinCoins = min,
                EnergyBottleneckDays = bottlenecks,
                FaucetToSinkRatio = totalSink > 0 ? (double)totalFaucet / totalSink : totalFaucet
            };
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
            registrar.RegisterFactory<DualLedgerInventoryModel>(r =>
            {
                var inv = new DualLedgerInventoryModel();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HcgfLiveDiagnosticsBridge.QueryEconomyLedger = () =>
                {
                    var rows = new List<string>(inv.LedgerCount);
                    for (var i = 0; i < inv.LedgerCount; i++)
                    {
                        var tx = inv.GetLedgerEntry(i);
                        rows.Add($"[{tx.TimestampUtcMs}] {tx.ItemId} free={tx.DeltaFree:+#;-#;0} paid={tx.DeltaPaid:+#;-#;0} src={tx.Source} op={tx.OperationId}");
                    }
                    return rows;
                };
#endif
                return inv;
            });
            registrar.RegisterFactory<ISaveableModel>(r => r.Resolve<DualLedgerInventoryModel>());
            registrar.RegisterFactory<IRewardFulfillmentPort>(r =>
            {
                var inv = r.Resolve<DualLedgerInventoryModel>();
                r.TryResolve<IClock>(out var clock);
                return new EconomyFulfillmentPort(inv, clock);
            });
        }
    }
}
