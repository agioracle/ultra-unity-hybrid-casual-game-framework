using System;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Time;

namespace HCGF.Monetization.Ads.Policy
{
    /// <summary>
    /// Single source of truth for ad frequency capping, session counters, and monotonic/persisted cooldowns.
    /// Automatically resets in-memory session counters when the active player session switches.
    /// </summary>
    public sealed class AdFrequencyTracker
    {
        private readonly ISaveService _save;
        private readonly AdPolicyStateModel _state;
        private readonly IClock _clock;
        private readonly IPlayerSession _session;
        private PlayerSessionSnapshot _lastObservedSession;

        private long _lastInterstitialMonoMs = long.MinValue;
        private long _lastRewardedMonoMs = long.MinValue;
        private int _sessionInterstitialCount;
        private int _dailyInterstitialCount;
        private long _dailyBucketDay = -1;

        public AdFrequencyTracker(
            ISaveService save,
            AdPolicyStateModel state = null,
            IClock clock = null,
            IPlayerSession session = null)
        {
            _save = save;
            _state = state;
            _clock = clock;
            _session = session;
            if (_session != null)
                _lastObservedSession = _session.Current;
        }

        public int SessionInterstitialCount
        {
            get
            {
                SyncSession();
                return _sessionInterstitialCount;
            }
        }

        public int GetDailyInterstitialCount(long utcMs)
        {
            SyncSession();
            RefreshDayBucket(utcMs);
            if (_state != null && _state.DailyBucketDay == _dailyBucketDay)
                return Math.Max(_dailyInterstitialCount, _state.DailyInterstitialCount);
            return _dailyInterstitialCount;
        }

        public bool IsInterstitialCooldownSatisfied(long monoMs, long utcMs, int cooldownSec)
        {
            SyncSession();
            var threshold = cooldownSec * 1000L;
            if (_lastInterstitialMonoMs != long.MinValue && (monoMs - _lastInterstitialMonoMs) < threshold)
                return false;
            if (_clock != null && _state != null && _state.LastInterstitialUtcMs != long.MinValue)
            {
                // Fail conservative on wall-clock rollback
                if (utcMs < _state.LastInterstitialUtcMs || (utcMs - _state.LastInterstitialUtcMs) < threshold)
                    return false;
            }
            return true;
        }

        public bool IsPostRewardedCooldownSatisfied(long monoMs, long utcMs, int postRewardedSec)
        {
            SyncSession();
            var threshold = postRewardedSec * 1000L;
            if (_lastRewardedMonoMs != long.MinValue && (monoMs - _lastRewardedMonoMs) < threshold)
                return false;
            if (_clock != null && _state != null && _state.LastRewardedUtcMs != long.MinValue)
            {
                if (utcMs < _state.LastRewardedUtcMs || (utcMs - _state.LastRewardedUtcMs) < threshold)
                    return false;
            }
            return true;
        }

        public void RecordInterstitialShown()
        {
            SyncSession();
            var monoMs = _clock?.MonotonicMilliseconds ?? 0L;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            var day = utcMs / 86_400_000L;
            RefreshDayBucket(utcMs);

            _lastInterstitialMonoMs = monoMs;
            _sessionInterstitialCount++;
            _dailyInterstitialCount++;

            if (_save != null && _state != null)
            {
                using var batch = _save.BeginBatch(SaveBucket.HotProgress);
                _state.RecordInterstitial(batch, day, utcMs);
                _save.Commit(batch);
            }
        }

        /// <summary>
        /// Records rewarded ad completion inside an existing SaveBucket.HotProgress batch
        /// so post-rewarded cooldown persists atomically alongside reward delivery (zero extra fsync).
        /// </summary>
        public void RecordRewardedInBatch(ISaveBatch hotBatch)
        {
            SyncSession();
            var monoMs = _clock?.MonotonicMilliseconds ?? 0L;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            _lastRewardedMonoMs = monoMs;
            _state?.RecordRewarded(hotBatch, utcMs);
        }

        public void RecordRewardedShown()
        {
            SyncSession();
            var monoMs = _clock?.MonotonicMilliseconds ?? 0L;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            _lastRewardedMonoMs = monoMs;

            if (_save != null && _state != null)
            {
                using var batch = _save.BeginBatch(SaveBucket.HotProgress);
                _state.RecordRewarded(batch, utcMs);
                _save.Commit(batch);
            }
        }

        private void SyncSession()
        {
            if (_session == null) return;
            var cur = _session.Current;
            if (cur.Equals(_lastObservedSession)) return;
            _lastObservedSession = cur;
            _sessionInterstitialCount = 0;
            _dailyInterstitialCount = 0;
            _dailyBucketDay = -1;
            _lastInterstitialMonoMs = long.MinValue;
            _lastRewardedMonoMs = long.MinValue;
        }

        private void RefreshDayBucket(long utcMs)
        {
            var day = utcMs / 86_400_000L;
            if (day != _dailyBucketDay)
            {
                _dailyBucketDay = day;
                _dailyInterstitialCount = (_state != null && _state.DailyBucketDay == day)
                    ? _state.DailyInterstitialCount
                    : 0;
            }
        }
    }
}
