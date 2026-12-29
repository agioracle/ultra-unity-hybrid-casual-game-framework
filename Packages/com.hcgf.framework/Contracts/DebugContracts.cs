using System;
using System.Collections.Generic;

namespace HCGF.Contracts.Debug
{
    public readonly struct DebugCommandEntry
    {
        public string Group { get; }
        public string Label { get; }
        public Action Callback { get; }
        public Action<string> ParameterizedCallback { get; }
        public string DefaultArgument { get; }
        public bool HasArgument => ParameterizedCallback != null;

        public DebugCommandEntry(string group, string label, Action callback)
        {
            Group = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
            Label = label ?? string.Empty;
            Callback = callback;
            ParameterizedCallback = null;
            DefaultArgument = string.Empty;
        }

        public DebugCommandEntry(string group, string label, Action<string> callback, string defaultArgument = "")
        {
            Group = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
            Label = label ?? string.Empty;
            Callback = callback == null ? (Action)null : () => callback(defaultArgument ?? string.Empty);
            ParameterizedCallback = callback;
            DefaultArgument = defaultArgument ?? string.Empty;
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

    /// <summary>
    /// Optional additive GM command registry supporting parameterized commands (e.g. "coins 1000").
    /// </summary>
    public interface IParameterizedDebugCommandRegistry : IDebugCommandRegistry
    {
        IDisposable Register(string group, string label, Action<string> callback, string defaultArgument = "");
    }

    public static class DebugCommandRegistryExtensions
    {
        public static IDisposable Register(
            this IDebugCommandRegistry registry,
            string group,
            string label,
            Action<string> callback,
            string defaultArgument = "")
        {
            if (registry is IParameterizedDebugCommandRegistry parameterized)
                return parameterized.Register(group, label, callback, defaultArgument);
            return registry?.Register(group, label, callback == null ? (Action)null : () => callback(defaultArgument ?? string.Empty));
        }
    }

    public enum SimulatedIdentityMode : byte { Normal = 0, Guest = 1, AccountA = 2, AccountB = 3 }
    public enum SimulatedAdOutcome : byte { Success = 0, Cancel = 1, Failed = 2, NoFill = 3 }
    public enum SimulatedAdCallbackMode : byte { Normal = 0, Duplicate = 1, Delayed = 2, Lost = 3 }
    public enum SimulatedPurchaseOutcome : byte { Success = 0, Pending = 1, Rejected = 2 }
    public enum SimulatedConfirmOutcome : byte { Success = 0, ResponseLost = 1 }
    public enum SimulatedStorageCapacity : byte { Normal = 0, Full = 1 }
    public enum SimulatedStorageCommitMode : byte { Normal = 0, Failed = 1, Indeterminate = 2 }
    public enum SimulatedRemoteConfigMode : byte { Default = 0, ForceExperimentVariant = 1, EmergencyStopAll = 2 }

    /// <summary>
    /// Complete 7-domain Simulation Center fault snapshot (Ch 18):
    /// Identity / Network / Advertising / Purchase / Storage / Time / Remote Config.
    /// </summary>
    public readonly struct SimulationFaultSnapshot
    {
        // Core 6 fields (preserved for v1 binary/source compatibility)
        public bool SimulateOffline { get; }
        public int ArtificialLatencyMs { get; }
        public bool ForceBff503 { get; }
        public bool ForceCloud409Conflict { get; }
        public bool WeChatIosPaymentDisabled { get; }
        public long ClockOffsetMs { get; }

        // Extended Ch 18 7-domain controls
        /// <summary>Host opt-in at development sign-in. Setting this never changes the current session.</summary>
        public SimulatedIdentityMode IdentityMode { get; }
        public bool SimulateNetworkTimeout { get; }
        public SimulatedAdOutcome AdOutcome { get; }
        public SimulatedAdCallbackMode AdCallbackMode { get; }
        public SimulatedPurchaseOutcome PurchaseOutcome { get; }
        public SimulatedConfirmOutcome ConfirmOutcome { get; }
        public SimulatedStorageCapacity StorageCapacity { get; }
        public SimulatedStorageCommitMode StorageCommitMode { get; }
        public SimulatedRemoteConfigMode RemoteConfigMode { get; }
        public string ForcedExperimentVariant { get; }

        public bool HasAnyActiveFault =>
            SimulateOffline || ArtificialLatencyMs > 0 || ForceBff503 || ForceCloud409Conflict ||
            WeChatIosPaymentDisabled || ClockOffsetMs != 0 ||
            IdentityMode != SimulatedIdentityMode.Normal || SimulateNetworkTimeout ||
            AdOutcome != SimulatedAdOutcome.Success || AdCallbackMode != SimulatedAdCallbackMode.Normal ||
            PurchaseOutcome != SimulatedPurchaseOutcome.Success || ConfirmOutcome != SimulatedConfirmOutcome.Success ||
            StorageCapacity != SimulatedStorageCapacity.Normal || StorageCommitMode != SimulatedStorageCommitMode.Normal ||
            RemoteConfigMode != SimulatedRemoteConfigMode.Default || !string.IsNullOrEmpty(ForcedExperimentVariant);

        public SimulationFaultSnapshot(
            bool simulateOffline,
            int artificialLatencyMs,
            bool forceBff503,
            bool forceCloud409Conflict,
            bool weChatIosPaymentDisabled,
            long clockOffsetMs)
            : this(simulateOffline, artificialLatencyMs, forceBff503, forceCloud409Conflict, weChatIosPaymentDisabled, clockOffsetMs,
                SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal,
                SimulatedPurchaseOutcome.Success, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal,
                SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.Default, null)
        { }

        public SimulationFaultSnapshot(
            bool simulateOffline,
            int artificialLatencyMs,
            bool forceBff503,
            bool forceCloud409Conflict,
            bool weChatIosPaymentDisabled,
            long clockOffsetMs,
            SimulatedIdentityMode identityMode,
            bool simulateNetworkTimeout,
            SimulatedAdOutcome adOutcome,
            SimulatedAdCallbackMode adCallbackMode,
            SimulatedPurchaseOutcome purchaseOutcome,
            SimulatedConfirmOutcome confirmOutcome,
            SimulatedStorageCapacity storageCapacity,
            SimulatedStorageCommitMode storageCommitMode,
            SimulatedRemoteConfigMode remoteConfigMode,
            string forcedExperimentVariant = null)
        {
            SimulateOffline = simulateOffline;
            ArtificialLatencyMs = artificialLatencyMs;
            ForceBff503 = forceBff503;
            ForceCloud409Conflict = forceCloud409Conflict;
            WeChatIosPaymentDisabled = weChatIosPaymentDisabled;
            ClockOffsetMs = clockOffsetMs;
            IdentityMode = identityMode;
            SimulateNetworkTimeout = simulateNetworkTimeout;
            AdOutcome = adOutcome;
            AdCallbackMode = adCallbackMode;
            PurchaseOutcome = purchaseOutcome;
            ConfirmOutcome = confirmOutcome;
            StorageCapacity = storageCapacity;
            StorageCommitMode = storageCommitMode;
            RemoteConfigMode = remoteConfigMode;
            ForcedExperimentVariant = forcedExperimentVariant ?? string.Empty;
        }
    }

    /// <summary>
    /// Dev-only runtime fault injection source consumed by network/commerce/save/config/clock adapters.
    /// </summary>
    public interface ISimulationFaultSource
    {
        bool IsActive { get; }
        SimulationFaultSnapshot Current { get; }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>
    /// Editor/Development-only diagnostics hook connecting PlayMode runtime services to HCGF Studio Hub.
    /// Compiled OUT of Release builds to strictly obey Ch 26 Anti-Pattern #9 (zero Release mutable statics).
    /// </summary>
    public static class HcgfLiveDiagnosticsBridge
    {
        public static Action<SimulationFaultSnapshot> ApplyFaultSnapshot;
        public static Func<SimulationFaultSnapshot> ReadFaultSnapshot;
        public static Action ClearFaults;
        public static Func<string, IReadOnlyList<string>> QueryOperationTraces;
        public static Func<IReadOnlyList<string>> QueryEconomyLedger;
        public static Func<IReadOnlyList<string>> QueryAdDecisionTrace;
        public static Func<IReadOnlyList<string>> QueryAssetLeases;
        public static Func<IReadOnlyList<string>> QuerySaveBuckets;

        public static void Reset()
        {
            ApplyFaultSnapshot = null;
            ReadFaultSnapshot = null;
            ClearFaults = null;
            QueryOperationTraces = null;
            QueryEconomyLedger = null;
            QueryAdDecisionTrace = null;
            QueryAssetLeases = null;
            QuerySaveBuckets = null;
        }
    }
#endif
}
