using System;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Economy;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    // All values, including paid units and clock, belong only to a private memory store.
    internal sealed class VaultLab : IVaultLab
    {
        private const string Fuel = "fuel";
        private const SaveBucket Hot = SaveBucket.HotProgress;
        private readonly Func<DualLedgerInventoryModel, (PlayerSessionService, ShardedSaveService)> _open;
        private PlayerSessionService _owner;
        private string _player;
        private DualLedgerInventoryModel _items;
        private ShardedSaveService _save;
        private long _now;

        public VaultLab(Func<DualLedgerInventoryModel, (PlayerSessionService, ShardedSaveService)> open) => _open = open;

        public void Dispose() => _owner?.Dispose();

        public string Stats
        {
            get
            {
                var balance = _items.GetBalance(Fuel);
                return $"{_player}   {_now / 1000}s   Free {balance.Free}   Paid {balance.Paid}   Keys {_items.UniqueItems.Count}   Seq {_save.GetSequence(Hot)}";
            }
        }

        private string SelectPlayer(string player)
        {
            // Share the store and model so the session scope, not separate object graphs, isolates the accounts.
            _owner.SignIn(new PlatformScope("com.studio.vault", "memory", PlayerId.Parse("vault_" + player)), false);
            _save.LoadForCurrentSession();
            _player = player;
            if (_save.GetSequence(Hot) != 0) return $"Loaded {player}. Clock unchanged.";
            using var seed = _save.BeginBatch(Hot);
            _items.Grant(seed, Fuel, 3, false, "start", OperationId.Compose("free", "1"), _now);
            _items.Grant(seed, Fuel, 2, true, "demo", OperationId.Compose("paid", "1"), _now);
            _items.SyncOfflineRegen(seed, Fuel, _now);
            return Commit(seed, $"New {player}. Simulated fuel. +1 per 60s.");
        }

        public string Tap(int index)
        {
            if (_save == null || index == 0)
            {
                _now = 300_000;
                _items = new DualLedgerInventoryModel();
                _items.SetDynamicCap(Fuel, 5);
                _items.ConfigureOfflineRegen(new RegenResourceConfig(Fuel, 5, 60_000));
                _owner?.Dispose();
                (_owner, _save) = _open(_items);
                return SelectPlayer("A");
            }
            if (index == 16 || index == 17) return SelectPlayer(index == 16 ? "A" : "B");
            if (index == 1)
            {
                _save.LoadForCurrentSession();
                return "Reloaded memory. Clock unchanged.";
            }
            if (index == 2)
            {
                var last = _items.GetLedgerEntry(_items.LedgerCount - 1);
                return $"{last.Source}   Free {last.DeltaFree}   Paid {last.DeltaPaid}   at {last.TimestampUtcMs / 1000}s";
            }
            if (index >= 4 && index <= 7)
            {
                _now = Math.Max(0L, _now + (index == 4 ? -90000 : index == 5 ? 30000 : index == 6 ? 60000 : 300000));
                return "Simulated clock. Tap Sync to collect.";
            }

            using var batch = _save.BeginBatch(Hot);
            var op = OperationId.Compose("vault", (_save.GetSequence(Hot) + 1).ToString());
            string status;
            switch (index)
            {
                case 3:
                    status = "Recovered " + _items.SyncOfflineRegen(batch, Fuel, _now);
                    break;
                case 8:
                case 9:
                case 10:
                case 11:
                    var order = (SpendOrder)(index - 8);
                    if (!_items.TrySpendBundle(batch, new[] { new ItemAmount(Fuel, 2) }, order, "spend", op, _now))
                        return "Insufficient fuel. No charge.";
                    status = order + " spent 2";
                    break;
                case 12:
                    status = "Gift 4. Overflow " + _items.Grant(batch, Fuel, 4, false, "gift", op, _now, allowOverflow: false);
                    break;
                case 13:
                    status = "Simulated clawback " + _items.ClawbackPaid(batch, Fuel, 2, "clawback", op, _now);
                    break;
                case 14:
                    if (!_items.AddUniqueItem(batch, "pass-1", "key", _now + 60000, "key", op, _now))
                        return "Duplicate key. Tap Prune after expiry.";
                    status = "One key. Expires in 60s.";
                    break;
                case 15:
                    status = "Expired keys " + _items.PruneExpiredUniqueItems(batch, _now);
                    break;
                default: return "Unknown action";
            }
            return Commit(batch, status);
        }

        private string Commit(ISaveBatch batch, string status)
        {
            var result = _save.Commit(batch);
            return result.Succeeded ? status : "Save failed: " + result.Status;
        }
    }
}
