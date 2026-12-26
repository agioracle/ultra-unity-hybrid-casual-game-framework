using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Math;
using HCGF.Kernel.Time;

namespace HCGF.Economy
{
    /// <summary>
    /// Focused offline resource/stamina regeneration tracker managing regen rules, anchor timestamps,
    /// read-only affordability projections, and spend-from-full anchor resets.
    /// </summary>
    internal sealed class OfflineRegenTracker
    {
        private readonly Dictionary<string, long> _anchorsMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, RegenResourceConfig> _configs = new Dictionary<string, RegenResourceConfig>(StringComparer.Ordinal);

        public void Configure(RegenResourceConfig cfg)
        {
            if (cfg != null && !string.IsNullOrWhiteSpace(cfg.ItemId))
                _configs[cfg.ItemId] = cfg;
        }

        public bool IsConfigured(string itemId) => !string.IsNullOrWhiteSpace(itemId) && _configs.ContainsKey(itemId);

        public long ProjectFreeBalance(string itemId, DualBalance current, long nowUtcMs)
        {
            if (_configs.TryGetValue(itemId, out var cfg) && _anchorsMs.TryGetValue(itemId, out var anchor))
            {
                var proj = OfflineRegenClock.Compute(current.Total, cfg.MaxCap, anchor, nowUtcMs, cfg.IntervalMs);
                if (proj.Gained > 0)
                    return SafeMath.SaturatingAdd(current.Free, proj.Gained);
            }
            return current.Free;
        }

        public bool TryComputeSync(string itemId, long currentTotal, long nowUtcMs, out long gained, out bool anchorInitializedOrMoved)
        {
            gained = 0;
            anchorInitializedOrMoved = false;
            if (!_configs.TryGetValue(itemId, out var cfg)) return false;

            if (!_anchorsMs.TryGetValue(itemId, out var anchor))
            {
                _anchorsMs[itemId] = nowUtcMs;
                anchorInitializedOrMoved = true;
                return true;
            }

            var result = OfflineRegenClock.Compute(currentTotal, cfg.MaxCap, anchor, nowUtcMs, cfg.IntervalMs);
            if (result.Gained <= 0 && result.NewAnchorUtcMs == anchor)
                return false;

            _anchorsMs[itemId] = result.NewAnchorUtcMs;
            gained = result.Gained;
            anchorInitializedOrMoved = true;
            return true;
        }

        public void ResetAnchorIfDroppedBelowCap(string itemId, long totalBefore, long totalAfter, long nowUtcMs)
        {
            if (_configs.TryGetValue(itemId, out var cfg) && totalBefore >= cfg.MaxCap && totalAfter < cfg.MaxCap)
            {
                // Spending during a clock rollback must not move the persisted anchor backwards.
                _anchorsMs[itemId] = _anchorsMs.TryGetValue(itemId, out var previous)
                    ? System.Math.Max(previous, nowUtcMs) : nowUtcMs;
            }
        }

        public void Clear() => _anchorsMs.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _anchorsMs.Count);
            foreach (var kv in _anchorsMs)
            {
                SaveBinaryIO.WriteString(w, kv.Key);
                SaveBinaryIO.WriteInt64(w, kv.Value);
            }
        }

        public bool TryDeserialize(ReadOnlySpan<byte> p, ref int off)
        {
            _anchorsMs.Clear();
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var rc)) return false;
            for (var i = 0; i < rc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) return false;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var anchor)) return false;
                _anchorsMs[id] = anchor;
            }
            return true;
        }
    }
}
