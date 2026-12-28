using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Lifecycle
{
    public readonly struct ShutdownError
    {
        public string StepName { get; }
        public Exception Exception { get; }

        public ShutdownError(string stepName, Exception exception)
        {
            StepName = stepName ?? string.Empty;
            Exception = exception;
        }
    }

    /// <summary>
    /// Deterministic, priority-ordered, fault-isolated graceful shutdown coordinator.
    /// Ensures save flushes, analytics drain, scene teardown, and SDK cleanup execute in order
    /// even if an individual step throws.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class ShutdownCoordinator : IShutdownCoordinator
    {
        private readonly struct Registration
        {
            public readonly int Priority;
            public readonly int Sequence;
            public readonly string Name;
            public readonly Func<CancellationToken, UniTask> Step;

            public Registration(int priority, int sequence, string name, Func<CancellationToken, UniTask> step)
            {
                Priority = priority;
                Sequence = sequence;
                Name = name;
                Step = step;
            }
        }

        private readonly List<Registration> _registrations = new List<Registration>(8);
        private readonly List<string> _executedSteps = new List<string>(8);
        private readonly List<ShutdownError> _errors = new List<ShutdownError>();
        private int _nextSequence;
        private bool _isShuttingDown;
        private bool _completed;

        public bool IsShuttingDown => _isShuttingDown;
        public bool IsCompleted => _completed;
        public IReadOnlyList<string> ExecutedSteps => _executedSteps;
        public IReadOnlyList<ShutdownError> Errors => _errors;

        public void Register(int priority, string name, Func<CancellationToken, UniTask> step)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            if (_isShuttingDown || _completed) return;
            var safeName = string.IsNullOrWhiteSpace(name) ? $"Step_{_nextSequence}" : name.Trim();
            _registrations.Add(new Registration(priority, _nextSequence++, safeName, step));
        }

        public async UniTask ShutdownAsync(CancellationToken ct = default)
        {
            if (_isShuttingDown || _completed) return;
            _isShuttingDown = true;

            try
            {
                var ordered = new List<Registration>(_registrations);
                ordered.Sort((a, b) =>
                {
                    var cmp = a.Priority.CompareTo(b.Priority);
                    return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
                });

                for (var i = 0; i < ordered.Count; i++)
                {
                    var reg = ordered[i];
                    try
                    {
                        await reg.Step(ct);
                    }
                    catch (Exception ex)
                    {
                        _errors.Add(new ShutdownError(reg.Name, ex));
                    }
                    _executedSteps.Add(reg.Name);
                }
            }
            finally
            {
                _completed = true;
            }
        }
    }
}
