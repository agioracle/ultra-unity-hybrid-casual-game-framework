using System;

namespace HCGF.Kit.UtilityAI
{
    public interface IUtilityConsideration<TContext>
    {
        float Evaluate(in TContext context);
    }

    public interface IUtilityAction<TContext>
    {
        string Id { get; }
        float Weight { get; }
        IUtilityConsideration<TContext>[] Considerations { get; }
        void Enter(ref TContext context);
        void Tick(ref TContext context, float dt);
        void Exit(ref TContext context);
    }

    /// <summary>
    /// Zero-GC Utility AI selector featuring:
    /// - 0 / NaN / Infinity short-circuit rejection
    /// - Compensation factor geometric scoring
    /// - Hysteresis bonus to prevent frame-to-frame action thrashing
    /// - Safe Enter() exception recovery (marks failed action temporarily skipped and retries next best)
    /// </summary>
    public sealed class UtilityAiAgent<TContext>
    {
        private readonly IUtilityAction<TContext>[] _actions;
        private readonly bool[] _failedMask;
        private readonly float _hysteresisBonus;
        private int _currentIndex = -1;

        public IUtilityAction<TContext> CurrentAction => _currentIndex >= 0 ? _actions[_currentIndex] : null;
        public int EnterExceptionCount { get; private set; }

        public UtilityAiAgent(IUtilityAction<TContext>[] actions, float hysteresisBonus = 0.05f)
        {
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _failedMask = new bool[_actions.Length];
            _hysteresisBonus = hysteresisBonus < 0f ? 0f : hysteresisBonus;
        }

        public void Tick(ref TContext context, float dt)
        {
            for (var i = 0; i < _failedMask.Length; i++) _failedMask[i] = false;

            for (var attempt = 0; attempt < _actions.Length; attempt++)
            {
                var bestIdx = SelectBestIndex(in context);
                if (bestIdx < 0)
                {
                    if (_currentIndex >= 0)
                    {
                        _actions[_currentIndex].Exit(ref context);
                        _currentIndex = -1;
                    }
                    return;
                }

                if (bestIdx != _currentIndex)
                {
                    if (_currentIndex >= 0)
                        _actions[_currentIndex].Exit(ref context);

                    try
                    {
                        _actions[bestIdx].Enter(ref context);
                        _currentIndex = bestIdx;
                    }
                    catch
                    {
                        EnterExceptionCount++;
                        _failedMask[bestIdx] = true;
                        _currentIndex = -1;
                        continue; // Safely fall through to next-best eligible action!
                    }
                }

                _actions[_currentIndex].Tick(ref context, dt);
                return;
            }
        }

        private int SelectBestIndex(in TContext context)
        {
            var bestIdx = -1;
            var bestScore = 0f;

            for (var i = 0; i < _actions.Length; i++)
            {
                if (_failedMask[i]) continue;
                var score = ScoreAction(_actions[i], in context);
                if (score <= 0f) continue;
                if (i == _currentIndex) score += _hysteresisBonus;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public static float ScoreAction(IUtilityAction<TContext> action, in TContext context)
        {
            if (action == null || action.Weight <= 0f || float.IsNaN(action.Weight) || float.IsInfinity(action.Weight))
                return 0f;

            var considerations = action.Considerations;
            if (considerations == null || considerations.Length == 0)
                return action.Weight;

            var combined = 1f;
            for (var i = 0; i < considerations.Length; i++)
            {
                var v = considerations[i].Evaluate(in context);
                if (float.IsNaN(v) || float.IsInfinity(v) || v <= 0f)
                    return 0f; // Immediate 0/NaN short-circuit
                if (v > 1f) v = 1f;
                combined *= v;
            }

            // Geometric compensation so multi-consideration actions are not unfairly penalized
            var modFactor = 1f - (1f / considerations.Length);
            var makeup = (1f - combined) * modFactor;
            var compensated = combined + (makeup * combined);
            return compensated * action.Weight;
        }
    }
}
