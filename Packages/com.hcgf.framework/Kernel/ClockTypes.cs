using System;

namespace HCGF.Kernel.Time
{
    public interface IClock
    {
        long UtcNowMilliseconds { get; }
        long MonotonicMilliseconds { get; }
    }

    public static class ClockExtensions
    {
        public const long MillisecondsPerDay = 86_400_000L;

        public static long UtcDayIndex(this IClock clock)
            => clock == null ? 0L : clock.UtcNowMilliseconds / MillisecondsPerDay;
    }

    public sealed class ManualClock : IClock
    {
        public long UtcNowMilliseconds { get; set; }
        public long MonotonicMilliseconds { get; set; }

        public ManualClock(long utcMs = 1_700_000_000_000L, long monotonicMs = 0L)
        {
            UtcNowMilliseconds = utcMs;
            MonotonicMilliseconds = monotonicMs;
        }

        public void AdvanceMilliseconds(long deltaMs)
        {
            UtcNowMilliseconds = checked(UtcNowMilliseconds + deltaMs);
            if (deltaMs > 0)
                MonotonicMilliseconds = checked(MonotonicMilliseconds + deltaMs);
        }

        public void TamperWallClockMilliseconds(long deltaMs)
        {
            UtcNowMilliseconds = checked(UtcNowMilliseconds + deltaMs);
        }
    }

    /// <summary>Half-open UTC time range [StartUtcMs, EndUtcMs).</summary>
    public readonly struct TimeRange : IEquatable<TimeRange>
    {
        public long StartUtcMs { get; }
        public long EndUtcMs { get; }
        public long DurationMs => EndUtcMs - StartUtcMs;

        public TimeRange(long startUtcMs, long endUtcMs)
        {
            if (endUtcMs < startUtcMs)
                throw new ArgumentOutOfRangeException(nameof(endUtcMs), "EndUtcMs must be >= StartUtcMs.");
            StartUtcMs = startUtcMs;
            EndUtcMs = endUtcMs;
        }

        public bool Contains(long utcMs) => utcMs >= StartUtcMs && utcMs < EndUtcMs;
        public bool Overlaps(TimeRange other) => StartUtcMs < other.EndUtcMs && other.StartUtcMs < EndUtcMs;

        public bool Equals(TimeRange other) => StartUtcMs == other.StartUtcMs && EndUtcMs == other.EndUtcMs;
        public override bool Equals(object obj) => obj is TimeRange other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(StartUtcMs, EndUtcMs);
        public static bool operator ==(TimeRange left, TimeRange right) => left.Equals(right);
        public static bool operator !=(TimeRange left, TimeRange right) => !left.Equals(right);
    }

    /// <summary>
    /// Pure integer offline regeneration math (zero floating-point drift, rollback-safe).
    /// </summary>
    public static class OfflineRegenClock
    {
        public readonly struct RegenOutcome
        {
            public long NewAmount { get; }
            public long Gained { get; }
            public long NewAnchorUtcMs { get; }
            public long RemainingMsToNext { get; }

            public RegenOutcome(long newAmount, long gained, long newAnchorUtcMs, long remainingMsToNext)
            {
                NewAmount = newAmount;
                Gained = gained;
                NewAnchorUtcMs = newAnchorUtcMs;
                RemainingMsToNext = remainingMsToNext;
            }
        }

        public static RegenOutcome Compute(long current, long maxCap, long lastAnchorUtcMs, long nowUtcMs, long intervalMs)
        {
            if (intervalMs <= 0)
                throw new ArgumentOutOfRangeException(nameof(intervalMs), "Interval must be positive.");
            if (maxCap < 0)
                throw new ArgumentOutOfRangeException(nameof(maxCap), "Max cap must be non-negative.");

            if (current >= maxCap)
                return new RegenOutcome(current, 0, System.Math.Max(nowUtcMs, lastAnchorUtcMs), 0);

            if (nowUtcMs <= lastAnchorUtcMs)
                return new RegenOutcome(current, 0, lastAnchorUtcMs, intervalMs);

            var elapsed = nowUtcMs - lastAnchorUtcMs;
            var ticks = elapsed / intervalMs;
            var headroom = maxCap - current;

            if (ticks <= 0)
                return new RegenOutcome(current, 0, lastAnchorUtcMs, intervalMs - elapsed);

            if (ticks >= headroom)
                return new RegenOutcome(maxCap, headroom, nowUtcMs, 0);

            var nextAmount = current + ticks;
            var nextAnchor = lastAnchorUtcMs + ticks * intervalMs;
            var remaining = intervalMs - (nowUtcMs - nextAnchor);
            return new RegenOutcome(nextAmount, ticks, nextAnchor, remaining);
        }
    }
}
