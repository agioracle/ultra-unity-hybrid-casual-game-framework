using System;
using System.Collections.Generic;

namespace HCGF.Kit.Timeline
{
    public readonly struct TimelineCue
    {
        public readonly float TimeSeconds;
        public readonly int CueId;
        public readonly int Payload;

        public TimelineCue(float timeSeconds, int cueId, int payload = 0)
        {
            TimeSeconds = timeSeconds < 0f ? 0f : timeSeconds;
            CueId = cueId;
            Payload = payload;
        }
    }

    /// <summary>
    /// Deterministic zero-GC cue timeline for attack frames, cutscenes, wave scripts, and skill windows.
    /// </summary>
    public sealed class DeterministicTimeline
    {
        private readonly List<TimelineCue> _cues = new List<TimelineCue>();
        private int _cursor;
        private bool _sorted = true;

        public float Duration { get; }
        public bool Loop { get; set; }
        public float Elapsed { get; private set; }
        public bool IsCompleted => !Loop && Elapsed >= Duration;

        public DeterministicTimeline(float durationSeconds, bool loop = false)
        {
            if (durationSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            Duration = durationSeconds;
            Loop = loop;
        }

        public void AddCue(float timeSeconds, int cueId, int payload = 0)
        {
            _cues.Add(new TimelineCue(timeSeconds, cueId, payload));
            _sorted = false;
        }

        public void Reset()
        {
            Elapsed = 0f;
            _cursor = 0;
        }

        public int Advance(float deltaSeconds, Span<TimelineCue> firedOut)
        {
            if (!(deltaSeconds > 0f) || float.IsInfinity(deltaSeconds) || IsCompleted) return 0;
            if (!_sorted)
            {
                _cues.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
                _sorted = true;
            }

            var fired = 0;
            var remaining = deltaSeconds;
            while (remaining > 0f && fired < firedOut.Length)
            {
                var stepToEnd = Duration - Elapsed;
                if (remaining < stepToEnd)
                {
                    Elapsed += remaining;
                    remaining = 0f;
                    DrainDueCues(Elapsed, firedOut, ref fired);
                }
                else
                {
                    Elapsed = Duration;
                    remaining -= stepToEnd;
                    DrainDueCues(Duration, firedOut, ref fired);
                    if (_cursor < _cues.Count && _cues[_cursor].TimeSeconds <= Duration)
                        break; // buffer full before draining end-of-cycle cues; resume next call

                    if (Loop)
                    {
                        Elapsed = 0f;
                        _cursor = 0;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            return fired;
        }

        private void DrainDueCues(float upToTime, Span<TimelineCue> firedOut, ref int fired)
        {
            while (_cursor < _cues.Count && _cues[_cursor].TimeSeconds <= upToTime && fired < firedOut.Length)
                firedOut[fired++] = _cues[_cursor++];
        }
    }
}
