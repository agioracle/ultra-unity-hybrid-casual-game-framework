using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Math;

namespace HCGF.Economy
{
    /// <summary>
    /// Focused fungible currency &amp; stackable-item dual-ledger store (Free / Paid balances + dynamic caps).
    /// </summary>
    internal sealed class CurrencyWalletStore
    {
        private readonly Dictionary<string, DualBalance> _balances = new Dictionary<string, DualBalance>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _dynamicCaps = new Dictionary<string, long>(StringComparer.Ordinal);

        public void SetDynamicCap(string itemId, long cap)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
                _dynamicCaps[itemId] = Math.Max(0, cap);
        }

        public DualBalance GetBalance(string itemId)
            => !string.IsNullOrWhiteSpace(itemId) && _balances.TryGetValue(itemId, out var b) ? b : default;

        public long GetTotal(string itemId) => GetBalance(itemId).Total;

        public long ComputeEffectiveGrant(string itemId, long amount, bool allowOverflow, out long overflow)
        {
            overflow = 0;
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0) return 0;

            var cur = GetBalance(itemId);
            var effective = amount;
            if (!allowOverflow && _dynamicCaps.TryGetValue(itemId, out var cap))
            {
                var room = Math.Max(0L, cap - cur.Total);
                if (effective > room)
                {
                    overflow = effective - room;
                    effective = room;
                }
            }
            return effective;
        }

        public void ApplyGrant(string itemId, long effectiveAmount, bool isPaid)
        {
            var cur = GetBalance(itemId);
            _balances[itemId] = isPaid
                ? new DualBalance(cur.Free, SafeMath.SaturatingAdd(cur.Paid, effectiveAmount))
                : new DualBalance(SafeMath.SaturatingAdd(cur.Free, effectiveAmount), cur.Paid);
        }

        public long ApplyClawbackPaid(string itemId, long amount)
        {
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0) return 0;
            var cur = GetBalance(itemId);
            var deducted = Math.Min(cur.Paid, amount);
            if (deducted <= 0) return 0;
            _balances[itemId] = new DualBalance(cur.Free, cur.Paid - deducted);
            return deducted;
        }

        public (long SpendFree, long SpendPaid, DualBalance Before, DualBalance After) ApplySpend(string itemId, long need, SpendOrder order)
        {
            var cur = GetBalance(itemId);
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
            var next = new DualBalance(cur.Free - spendFree, cur.Paid - spendPaid);
            _balances[itemId] = next;
            return (spendFree, spendPaid, cur, next);
        }

        public void Clear() => _balances.Clear();

        public void ClearFreePreservingPaid()
        {
            if (_balances.Count == 0) return;
            var keep = new List<KeyValuePair<string, DualBalance>>();
            foreach (var kv in _balances)
            {
                if (kv.Value.Paid > 0)
                    keep.Add(new KeyValuePair<string, DualBalance>(kv.Key, new DualBalance(0, kv.Value.Paid)));
            }
            _balances.Clear();
            for (var i = 0; i < keep.Count; i++)
                _balances[keep[i].Key] = keep[i].Value;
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
        }

        public bool TryDeserialize(ReadOnlySpan<byte> p, ref int off)
        {
            _balances.Clear();
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var bc)) return false;
            for (var i = 0; i < bc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) return false;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var free)) return false;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var paid)) return false;
                _balances[id] = new DualBalance(free, paid);
            }
            return true;
        }
    }
}
