using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Time;
using HCGF.Kernel.Time;

namespace HCGF.Runtime.Time
{
    /// <summary>
    /// Server-anchored trusted clock immune to device wall-clock tampering.
    /// Computes trusted UTC as (serverAnchorUtcMs + monotonicElapsedMs) once anchored,
    /// flags wall-clock rollback, and honors Dev-only ISimulationFaultSource.Current.ClockOffsetMs.
    /// </summary>
    public sealed class TrustedClockService : ITrustedClock
    {
        private const long RollbackToleranceMs = 60_000L; // 60s NTP drift tolerance
        private readonly IClock _baseClock;
        private readonly Func<CancellationToken, UniTask<long?>> _serverTimeFetcher;
        private readonly ISimulationFaultSource _faultSource;

        private long _anchorServerUtcMs;
        private long _anchorMonotonicMs;
        private long _highestObservedUtcMs;

        public ClockTrustState TrustState { get; private set; } = ClockTrustState.LocalUnverified;
        public long LastServerAnchorUtcMs => _anchorServerUtcMs;

        public TrustedClockService(
            IClock baseClock,
            Func<CancellationToken, UniTask<long?>> serverTimeFetcher = null,
            ISimulationFaultSource faultSource = null)
        {
            _baseClock = baseClock ?? throw new ArgumentNullException(nameof(baseClock));
            _serverTimeFetcher = serverTimeFetcher;
            _faultSource = faultSource;
            _highestObservedUtcMs = _baseClock.UtcNowMilliseconds;
        }

        public long MonotonicMilliseconds => _baseClock.MonotonicMilliseconds;

        public long UtcNowMilliseconds
        {
            get
            {
                var devOffset = _faultSource != null && _faultSource.IsActive ? _faultSource.Current.ClockOffsetMs : 0L;

                if (TrustState == ClockTrustState.ServerAnchored)
                {
                    var elapsed = Math.Max(0L, _baseClock.MonotonicMilliseconds - _anchorMonotonicMs);
                    return _anchorServerUtcMs + elapsed + devOffset;
                }

                var rawUtc = _baseClock.UtcNowMilliseconds;
                if (rawUtc + RollbackToleranceMs < _highestObservedUtcMs)
                {
                    TrustState = ClockTrustState.RollbackDetected;
                    return _highestObservedUtcMs + devOffset;
                }
                if (rawUtc > _highestObservedUtcMs)
                    _highestObservedUtcMs = rawUtc;

                return rawUtc + devOffset;
            }
        }

        public void ApplyServerAnchor(long serverUtcMs)
        {
            if (serverUtcMs <= 0) return;
            _anchorServerUtcMs = serverUtcMs;
            _anchorMonotonicMs = _baseClock.MonotonicMilliseconds;
            _highestObservedUtcMs = Math.Max(_highestObservedUtcMs, serverUtcMs);
            TrustState = ClockTrustState.ServerAnchored;
        }

        public async UniTask<bool> RefreshServerAnchorAsync(CancellationToken ct = default)
        {
            if (_serverTimeFetcher == null) return false;
            var serverMs = await _serverTimeFetcher(ct);
            if (!serverMs.HasValue || serverMs.Value <= 0) return false;
            ApplyServerAnchor(serverMs.Value);
            return true;
        }
    }
}
