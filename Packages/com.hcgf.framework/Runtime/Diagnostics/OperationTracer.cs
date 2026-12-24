using System;
using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Time;

namespace HCGF.Runtime.Diagnostics
{
    /// <summary>
    /// Bounded, PII-free in-memory OperationId timeline tracer for rapid diagnosis of interrupted
    /// save, ad, IAP, and UI flows without unbounded memory growth.
    /// </summary>
    public sealed class OperationTracer : IOperationTracer
    {
        private readonly BoundedRingBuffer<OperationTraceEntry> _ring;
        private readonly IClock _clock;

        public long DroppedEntries => _ring.DroppedCount;

        public OperationTracer(IClock clock = null, int capacity = 256)
        {
            _clock = clock;
            _ring = new BoundedRingBuffer<OperationTraceEntry>(capacity);
        }

        public void Record(OperationId operationId, string stage, string detail = null)
        {
            var now = _clock?.UtcNowMilliseconds ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var entry = new OperationTraceEntry(operationId.Value, stage, detail, now);
            _ring.Push(in entry);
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
