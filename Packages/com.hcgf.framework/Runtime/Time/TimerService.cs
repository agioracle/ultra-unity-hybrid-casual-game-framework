using System;
using HCGF.Contracts.Time;

namespace HCGF.Runtime.Time
{
    /// <summary>
    /// Generation-fenced, low-allocation runtime timer service supporting scaled and unscaled delta ticking,
    /// one-shot and repeating timers, pause/resume, and re-entrant callback safety.
    /// </summary>
    public sealed class TimerService : ITimerService
    {
        private struct TimerSlot
        {
            public int Generation;
            public ulong CreatedAtTick;
            public bool Active;
            public bool Paused;
            public bool Repeating;
            public bool Unscaled;
            public float Interval;
            public float Remaining;
            public Action Callback;
        }

        private TimerSlot[] _slots;
        private int[] _freeIndices;
        private int _freeCount;
        private int _highWaterMark;
        private int _activeCount;
        private ulong _tick;

        public int ActiveCount => _activeCount;

        public TimerService(int initialCapacity = 32)
        {
            var cap = initialCapacity < 4 ? 4 : initialCapacity;
            _slots = new TimerSlot[cap];
            _freeIndices = new int[cap];
        }

        public TimerHandle Schedule(float delaySeconds, Action callback, bool unscaled = false)
        {
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            var delay = delaySeconds < 0f ? 0f : delaySeconds;
            return AllocateSlot(delay, 0f, repeating: false, unscaled, callback);
        }

        public TimerHandle ScheduleRepeating(
            float intervalSeconds,
            Action callback,
            float initialDelaySeconds = -1f,
            bool unscaled = false)
        {
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            if (intervalSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(intervalSeconds), "Interval must be > 0.");

            var firstDelay = initialDelaySeconds < 0f ? intervalSeconds : initialDelaySeconds;
            return AllocateSlot(firstDelay, intervalSeconds, repeating: true, unscaled, callback);
        }

        public bool IsActive(TimerHandle handle)
        {
            if (!TryGetValidIndex(handle, out var idx)) return false;
            return _slots[idx].Active;
        }

        public bool Pause(TimerHandle handle)
        {
            if (!TryGetValidIndex(handle, out var idx)) return false;
            if (_slots[idx].Paused) return false;
            _slots[idx].Paused = true;
            return true;
        }

        public bool Resume(TimerHandle handle)
        {
            if (!TryGetValidIndex(handle, out var idx)) return false;
            if (!_slots[idx].Paused) return false;
            _slots[idx].Paused = false;
            return true;
        }

        public bool Cancel(TimerHandle handle)
        {
            if (!TryGetValidIndex(handle, out var idx)) return false;
            ReleaseSlot(idx);
            return true;
        }

        public void CancelAll()
        {
            for (var i = 0; i < _highWaterMark; i++)
            {
                if (_slots[i].Active)
                    ReleaseSlot(i);
            }
        }

        public void Tick(float scaledDeltaSeconds, float unscaledDeltaSeconds)
        {
            var scaledDt = scaledDeltaSeconds < 0f ? 0f : scaledDeltaSeconds;
            var unscaledDt = unscaledDeltaSeconds < 0f ? 0f : unscaledDeltaSeconds;
            var count = _highWaterMark;
            var tick = ++_tick;

            for (var i = 0; i < count; i++)
            {
                ref var slot = ref _slots[i];
                // Timers born in callbacks must not inherit this frame's delta,
                // even if the free list puts them ahead of the cursor.
                if (!slot.Active || slot.Paused || slot.CreatedAtTick >= tick) continue;

                var dt = slot.Unscaled ? unscaledDt : scaledDt;
                slot.Remaining -= dt;
                if (slot.Remaining > 0f) continue;

                var cb = slot.Callback;

                if (slot.Repeating)
                {
                    var next = slot.Remaining + slot.Interval;
                    slot.Remaining = next > 0f ? next : slot.Interval;
                }
                else
                {
                    ReleaseSlot(i);
                }

                // Invoke outside slot state mutation; re-entrant Cancel/Schedule is safe
                cb?.Invoke();
            }
        }

        private TimerHandle AllocateSlot(float delay, float interval, bool repeating, bool unscaled, Action callback)
        {
            int idx;
            if (_freeCount > 0)
            {
                idx = _freeIndices[--_freeCount];
            }
            else
            {
                if (_highWaterMark >= _slots.Length)
                    Grow();
                idx = _highWaterMark++;
            }

            ref var slot = ref _slots[idx];
            slot.Generation = slot.Generation == int.MaxValue ? 1 : slot.Generation + 1;
            slot.CreatedAtTick = _tick;
            slot.Active = true;
            slot.Paused = false;
            slot.Repeating = repeating;
            slot.Unscaled = unscaled;
            slot.Interval = interval;
            slot.Remaining = delay;
            slot.Callback = callback;
            _activeCount++;

            return new TimerHandle(idx + 1, slot.Generation);
        }

        private void ReleaseSlot(int idx)
        {
            ref var slot = ref _slots[idx];
            if (!slot.Active) return;

            slot.Active = false;
            slot.Paused = false;
            slot.Repeating = false;
            slot.Callback = null;
            slot.Generation = slot.Generation == int.MaxValue ? 1 : slot.Generation + 1;
            _activeCount--;

            if (_freeCount >= _freeIndices.Length)
                Array.Resize(ref _freeIndices, _freeIndices.Length * 2);
            _freeIndices[_freeCount++] = idx;
        }

        private bool TryGetValidIndex(TimerHandle handle, out int idx)
        {
            idx = handle.Id - 1;
            if (!handle.IsValid || idx < 0 || idx >= _highWaterMark)
                return false;
            ref var slot = ref _slots[idx];
            return slot.Active && slot.Generation == handle.Generation;
        }

        private void Grow()
        {
            var nextCap = _slots.Length * 2;
            Array.Resize(ref _slots, nextCap);
            Array.Resize(ref _freeIndices, nextCap);
        }
    }
}
