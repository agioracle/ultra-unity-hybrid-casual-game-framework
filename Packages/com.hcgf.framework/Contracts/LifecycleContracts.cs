using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Lifecycle
{
    public enum BootStage : byte
    {
        /// <summary>Critical blocking steps required before First Interactive.</summary>
        Stage0_Blocking = 0,

        /// <summary>Non-blocking background warmup after First Interactive (consent-gated & fault-isolated).</summary>
        Stage1_Background = 1,

        /// <summary>Independent account ownership & commercial recovery barrier (IAP/FrozenQuote reconciliation).</summary>
        Stage2_CommercialReady = 2
    }

    public interface IBootStep
    {
        string Description { get; }
        BootStage Stage { get; }
        int Order { get; }
        bool RequiresPrivacyConsent { get; }
        bool AllowDegradedFailure { get; }
        UniTask ExecuteAsync(CancellationToken ct);
    }

    /// <summary>
    /// Optional dependency-aware boot step enabling deterministic topological ordering within the same BootStage.
    /// </summary>
    public interface IDependentBootStep : IBootStep
    {
        string StepId { get; }
        IReadOnlyList<string> DependsOn { get; }
    }

    [HcgfCapability(ProviderCardinality.Multiple)]
    public interface IMemoryPressureResponder
    {
        int Order { get; }
        UniTask TrimMemoryAsync(int level, CancellationToken ct);
    }

    public interface IMemoryPressureService
    {
        UniTask TrimMemoryAsync(int level, CancellationToken ct = default);
    }

    public enum CapabilityReadinessStatus : byte
    {
        Ready = 0,
        NotInstalled = 1,
        PlatformUnsupported = 2,
        Initializing = 3,
        ConsentRequired = 4,
        Busy = 5,
        Disabled = 6,
        PendingRecovery = 7,
        Unknown = 8
    }

    public readonly struct CapabilityReadiness
    {
        public CapabilityReadinessStatus Status { get; }
        public ErrorCode Reason { get; }
        public bool IsReady => Status == CapabilityReadinessStatus.Ready;

        public CapabilityReadiness(CapabilityReadinessStatus status, ErrorCode reason = default)
        {
            Status = status;
            Reason = reason;
        }

        public static CapabilityReadiness Ready() => new CapabilityReadiness(CapabilityReadinessStatus.Ready);
        public static CapabilityReadiness Of(CapabilityReadinessStatus status, ErrorCode reason = default)
            => new CapabilityReadiness(status, reason);
    }

    public interface ICapabilityReadiness
    {
        CapabilityReadiness CheckReadiness(string operation = null);
    }

    public readonly struct PlayerSessionSnapshot : IEquatable<PlayerSessionSnapshot>
    {
        public PlatformScope Scope { get; }
        public SessionEpoch Epoch { get; }
        public bool IsAuthenticated { get; }
        public bool IsReady => Scope.IsValid;

        public PlayerSessionSnapshot(PlatformScope scope, SessionEpoch epoch, bool isAuthenticated)
        {
            Scope = scope;
            Epoch = epoch;
            IsAuthenticated = isAuthenticated;
        }

        public bool Equals(PlayerSessionSnapshot other)
            => Scope.Equals(other.Scope) && Epoch.Equals(other.Epoch) && IsAuthenticated == other.IsAuthenticated;

        public override bool Equals(object obj) => obj is PlayerSessionSnapshot other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Scope, Epoch, IsAuthenticated);
        public static bool operator ==(PlayerSessionSnapshot left, PlayerSessionSnapshot right) => left.Equals(right);
        public static bool operator !=(PlayerSessionSnapshot left, PlayerSessionSnapshot right) => !left.Equals(right);
    }

    public interface IPlayerSession
    {
        PlayerSessionSnapshot Current { get; }
        bool IsCurrent(PlayerSessionSnapshot snapshot);
    }

    /// <summary>
    /// Post-commit observer event bus for UI/audio/telemetry notifications.
    /// Never use event subscribers to perform mandatory reward grants or state mutations.
    /// </summary>
    public interface IEventBus
    {
        IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct;
        void Publish<TEvent>(in TEvent evt) where TEvent : struct;
    }

    /// <summary>Raw visibility signal from the active platform adapter. Gameplay consumes AppPauseEvent.</summary>
    public readonly struct PlatformVisibilityEvent
    {
        public bool Hidden { get; }
        public PlatformVisibilityEvent(bool hidden) => Hidden = hidden;
    }

    public readonly struct AppPauseEvent
    {
        public bool IsPaused { get; }
        public AppPauseEvent(bool isPaused) => IsPaused = isPaused;
    }

    public readonly struct AudioInterruptEvent
    {
        public bool IsInterrupted { get; }
        public AudioInterruptEvent(bool isInterrupted) => IsInterrupted = isInterrupted;
    }

    public readonly struct LanguageChangedEvent
    {
        public string LanguageCode { get; }
        public LanguageChangedEvent(string languageCode) => LanguageCode = languageCode ?? string.Empty;
    }

    public readonly struct AppQuitEvent
    {
    }

    public readonly struct BootProgressEvent
    {
        public BootStage Stage { get; }
        public int CompletedSteps { get; }
        public int TotalSteps { get; }
        public float Progress { get; }
        public string StepDescription { get; }

        public BootProgressEvent(BootStage stage, int completedSteps, int totalSteps, float progress, string stepDescription)
        {
            Stage = stage;
            CompletedSteps = completedSteps;
            TotalSteps = totalSteps;
            Progress = progress;
            StepDescription = stepDescription ?? string.Empty;
        }
    }

    public interface IShutdownCoordinator
    {
        bool IsShuttingDown { get; }
        void Register(int priority, string name, Func<CancellationToken, UniTask> step);
        UniTask ShutdownAsync(CancellationToken ct = default);
    }
}
