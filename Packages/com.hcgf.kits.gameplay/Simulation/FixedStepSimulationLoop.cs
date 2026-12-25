using System;

namespace HCGF.Kit.Simulation
{
    public interface IFixedTickable
    {
        void FixedTick(long tickIndex, float fixedDeltaTime);
    }

    /// <summary>
    /// Deterministic fixed-timestep simulation accumulator with spiral-of-death clamping,
    /// NaN/Infinity defense, pause/time-scale control, and zero per-frame allocations.
    /// </summary>
    public sealed class FixedStepSimulationLoop
    {
        private readonly float _fixedDeltaTime;
        private readonly int _maxStepsPerFrame;
        private float _accumulator;

        public long TickIndex { get; private set; }
        public float FixedDeltaTime => _fixedDeltaTime;
        public float TimeScale { get; set; } = 1f;
        public bool IsPaused { get; set; }
        public float InterpolationAlpha => _fixedDeltaTime > 0f ? _accumulator / _fixedDeltaTime : 0f;

        public FixedStepSimulationLoop(float fixedDeltaTime = 1f / 60f, int maxStepsPerFrame = 8)
        {
            if (!(fixedDeltaTime > 0f) || float.IsInfinity(fixedDeltaTime))
                throw new ArgumentOutOfRangeException(nameof(fixedDeltaTime));
            _fixedDeltaTime = fixedDeltaTime;
            _maxStepsPerFrame = Math.Max(1, maxStepsPerFrame);
        }

        public int Step(float frameDeltaSeconds, Action<long, float> onFixedTick)
        {
            if (!Accumulate(frameDeltaSeconds)) return 0;
            var steps = 0;
            while (_accumulator >= _fixedDeltaTime && steps < _maxStepsPerFrame)
            {
                _accumulator -= _fixedDeltaTime;
                TickIndex++;
                onFixedTick?.Invoke(TickIndex, _fixedDeltaTime);
                steps++;
            }
            return steps;
        }

        public int Step(float frameDeltaSeconds, IFixedTickable tickable)
        {
            if (tickable == null || !Accumulate(frameDeltaSeconds)) return 0;
            var steps = 0;
            while (_accumulator >= _fixedDeltaTime && steps < _maxStepsPerFrame)
            {
                _accumulator -= _fixedDeltaTime;
                TickIndex++;
                tickable.FixedTick(TickIndex, _fixedDeltaTime);
                steps++;
            }
            return steps;
        }

        private bool Accumulate(float frameDeltaSeconds)
        {
            if (IsPaused || !(frameDeltaSeconds > 0f) || float.IsInfinity(frameDeltaSeconds) || !(TimeScale > 0f) || float.IsInfinity(TimeScale))
                return false;
            var scaled = frameDeltaSeconds * TimeScale;
            var maxDelta = _fixedDeltaTime * _maxStepsPerFrame;
            if (scaled > maxDelta) scaled = maxDelta;
            _accumulator += scaled;
            return true;
        }

        public void Reset()
        {
            TickIndex = 0;
            _accumulator = 0f;
        }
    }
}
