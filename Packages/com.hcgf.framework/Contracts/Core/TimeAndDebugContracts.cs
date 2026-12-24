using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Kernel.Time;

namespace HCGF.Contracts.Time
{
    public enum ClockTrustState : byte
    {
        LocalUnverified = 0,
        ServerAnchored = 1,
        RollbackDetected = 2
    }

    public interface ITrustedClock : IClock
    {
        ClockTrustState TrustState { get; }
        long LastServerAnchorUtcMs { get; }
        UniTask<bool> RefreshServerAnchorAsync(CancellationToken ct = default);
    }
}

namespace HCGF.Contracts.Debug
{
    public readonly struct DebugCommandEntry
    {
        public string Group { get; }
        public string Label { get; }
        public Action Callback { get; }

        public DebugCommandEntry(string group, string label, Action callback)
        {
            Group = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
            Label = label ?? string.Empty;
            Callback = callback;
        }
    }

    /// <summary>
    /// In-game GM command registry. Business code registers without #if directives;
    /// Release builds wire a zero-overhead null implementation.
    /// </summary>
    public interface IDebugCommandRegistry
    {
        IDisposable Register(string group, string label, Action callback);
    }

    public readonly struct SimulationFaultSnapshot
    {
        public bool SimulateOffline { get; }
        public int ArtificialLatencyMs { get; }
        public bool ForceBff503 { get; }
        public bool ForceCloud409Conflict { get; }
        public bool WeChatIosPaymentDisabled { get; }
        public long ClockOffsetMs { get; }

        public SimulationFaultSnapshot(
            bool simulateOffline,
            int artificialLatencyMs,
            bool forceBff503,
            bool forceCloud409Conflict,
            bool weChatIosPaymentDisabled,
            long clockOffsetMs)
        {
            SimulateOffline = simulateOffline;
            ArtificialLatencyMs = artificialLatencyMs;
            ForceBff503 = forceBff503;
            ForceCloud409Conflict = forceCloud409Conflict;
            WeChatIosPaymentDisabled = weChatIosPaymentDisabled;
            ClockOffsetMs = clockOffsetMs;
        }
    }

    /// <summary>
    /// Dev-only runtime fault injection source consumed by network/commerce/clock adapters.
    /// </summary>
    public interface ISimulationFaultSource
    {
        bool IsActive { get; }
        SimulationFaultSnapshot Current { get; }
    }

    /// <summary>
    /// Zero-coupling live diagnostics hook connecting PlayMode runtime services (FaultSource,
    /// OperationTracer, Economy Ledger) to HCGF Studio Hub without compile dependencies on optional modules.
    /// </summary>
    public static class HcgfLiveDiagnosticsBridge
    {
        public static Action<SimulationFaultSnapshot> ApplyFaultSnapshot;
        public static Func<SimulationFaultSnapshot> ReadFaultSnapshot;
        public static Action ClearFaults;
        public static Func<string, IReadOnlyList<string>> QueryOperationTraces;
        public static Func<IReadOnlyList<string>> QueryEconomyLedger;

        public static void Reset()
        {
            ApplyFaultSnapshot = null;
            ReadFaultSnapshot = null;
            ClearFaults = null;
            QueryOperationTraces = null;
            QueryEconomyLedger = null;
        }
    }
}
