using System;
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

    public interface IServerTimeSyncSink
    {
        void ApplyServerAnchor(long serverUtcMs);
    }

    public interface ITrustedClock : IClock, IServerTimeSyncSink
    {
        ClockTrustState TrustState { get; }
        long LastServerAnchorUtcMs { get; }
        UniTask<bool> RefreshServerAnchorAsync(CancellationToken ct = default);
    }

    public readonly struct TimerHandle : IEquatable<TimerHandle>
    {
        public int Id { get; }
        public int Generation { get; }
        public bool IsValid => Id > 0 && Generation > 0;

        public TimerHandle(int id, int generation)
        {
            Id = id;
            Generation = generation;
        }

        public bool Equals(TimerHandle other) => Id == other.Id && Generation == other.Generation;
        public override bool Equals(object obj) => obj is TimerHandle other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Id, Generation);
        public static bool operator ==(TimerHandle left, TimerHandle right) => left.Equals(right);
        public static bool operator !=(TimerHandle left, TimerHandle right) => !left.Equals(right);
    }

    public interface ITimerService
    {
        int ActiveCount { get; }
        TimerHandle Schedule(float delaySeconds, Action callback, bool unscaled = false);
        TimerHandle ScheduleRepeating(float intervalSeconds, Action callback, float initialDelaySeconds = -1f, bool unscaled = false);
        bool IsActive(TimerHandle handle);
        bool Pause(TimerHandle handle);
        bool Resume(TimerHandle handle);
        bool Cancel(TimerHandle handle);
        void CancelAll();
        void Tick(float scaledDeltaSeconds, float unscaledDeltaSeconds);
    }
}
