using System;
using System.Collections.Generic;

namespace HCGF.Runtime.StateMachine
{
    public interface IState<in TContext>
    {
        void OnEnter(TContext context);
        void OnTick(TContext context, float deltaTime);
        void OnExit(TContext context);
    }

    /// <summary>
    /// Zero-allocation finite state machine with deferred reentrant transition safety.
    /// </summary>
    public sealed class StateMachine<TStateId, TContext> where TStateId : struct, IEquatable<TStateId>
    {
        private readonly Dictionary<TStateId, IState<TContext>> _states = new Dictionary<TStateId, IState<TContext>>();
        private readonly TContext _context;
        private IState<TContext> _current;
        private bool _hasCurrent;
        private bool _inTransition;
        private bool _hasDeferred;
        private TStateId _deferredTarget;

        public TStateId CurrentId { get; private set; }
        public long TransitionCount { get; private set; }

        public StateMachine(TContext context) => _context = context;

        public void Register(TStateId id, IState<TContext> state)
        {
            _states[id] = state ?? throw new ArgumentNullException(nameof(state));
        }

        public bool TryTransition(TStateId targetId)
        {
            if (!_states.ContainsKey(targetId))
                return false;

            if (_inTransition)
            {
                _hasDeferred = true;
                _deferredTarget = targetId;
                return true;
            }

            ExecuteTransition(targetId);
            var hops = 0;
            while (_hasDeferred)
            {
                if (++hops > 16)
                {
                    _hasDeferred = false;
                    throw new InvalidOperationException("StateMachine exceeded max re-entrant transition depth (16); cycle detected.");
                }
                var next = _deferredTarget;
                _hasDeferred = false;
                ExecuteTransition(next);
            }
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (_hasCurrent)
                _current.OnTick(_context, deltaTime);
        }

        private void ExecuteTransition(TStateId targetId)
        {
            _inTransition = true;
            try
            {
                if (_hasCurrent)
                    _current.OnExit(_context);

                CurrentId = targetId;
                _current = _states[targetId];
                _hasCurrent = true;
                TransitionCount++;
                _current.OnEnter(_context);
            }
            catch
            {
                _hasDeferred = false;
                throw;
            }
            finally
            {
                _inTransition = false;
            }
        }
    }
}
