using System;

namespace HCGF.Economy
{
    public sealed class UniqueItemInstance
    {
        public string InstanceId { get; }
        public string ItemId { get; }
        public long ExpiresAtUtcMs { get; } // 0 = permanent

        public UniqueItemInstance(string instanceId, string itemId, long expiresAtUtcMs = 0)
        {
            InstanceId = instanceId ?? string.Empty;
            ItemId = itemId ?? string.Empty;
            ExpiresAtUtcMs = expiresAtUtcMs;
        }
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

        public EconomyLedgerEntry(
            string itemId,
            long deltaFree,
            long deltaPaid,
            string source,
            string operationId,
            string policyVersion,
            long timestampUtcMs)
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
}
