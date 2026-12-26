using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HCGF.Contracts.Analytics;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Time;

namespace HCGF.Runtime.Diagnostics
{
    /// <summary>
    /// Bounded, PII-redacted, on-demand in-memory OperationId timeline tracer correlating
    /// save, ad, IAP, and UI phases without unbounded memory growth or raw credential leaks (Ch 16.2).
    /// </summary>
    public sealed class OperationTracer : IOperationTracer
    {
        private const int MaxDetailLength = 256;
        private static readonly Regex EmailRx = new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}");
        private static readonly Regex SecretKvRx = new Regex(
            @"(?i)\b((?:(?:access|refresh|session|receipt|id)[_-]?)?token|password|passwd|secret|authorization|bearer|receipt|openid|unionid|phone|id_card|device_id|idfa|gaid|oaid|imei)([""']?\s*[:=]\s*[""']?|\s+)(?:(?:bearer|basic)\s+)?([^""',;\s\}]+)");

        private readonly BoundedRingBuffer<OperationTraceEntry> _ring;
        private readonly IClock _clock;

        public bool IsEnabled { get; set; } = true;
        public long DroppedEntries => _ring.DroppedCount;

        public OperationTracer(IClock clock = null, int capacity = 256)
        {
            _clock = clock;
            _ring = new BoundedRingBuffer<OperationTraceEntry>(capacity);
        }

        public void Record(OperationId operationId, string stage, string detail = null)
        {
            if (!IsEnabled) return;
            var now = _clock?.UtcNowMilliseconds ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var sanitized = SanitizeDetail(detail);
            var entry = new OperationTraceEntry(operationId.Value, stage, sanitized, now);
            _ring.Push(in entry);
        }

        public static string SanitizeDetail(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var s = EmailRx.Replace(raw, "[REDACTED_EMAIL]");
            s = SecretKvRx.Replace(s, "$1$2[REDACTED]");
            if (s.Length > MaxDetailLength)
                s = s.Substring(0, MaxDetailLength) + "...";
            return s;
        }

        public IReadOnlyList<OperationTraceEntry> GetEntries(OperationId operationId)
        {
            var result = new List<OperationTraceEntry>();
            if (!operationId.IsValid) return result;
            for (var i = 0; i < _ring.Count; i++)
            {
                ref readonly var e = ref _ring[i];
                if (string.Equals(e.OperationId, operationId.Value, StringComparison.Ordinal))
                    result.Add(e);
            }
            return result;
        }

        public IReadOnlyList<OperationTraceEntry> GetRecent(int maxCount = 64)
        {
            var count = Math.Min(Math.Max(0, maxCount), _ring.Count);
            var result = new List<OperationTraceEntry>(count);
            var start = _ring.Count - count;
            for (var i = start; i < _ring.Count; i++)
                result.Add(_ring[i]);
            return result;
        }
    }
}
