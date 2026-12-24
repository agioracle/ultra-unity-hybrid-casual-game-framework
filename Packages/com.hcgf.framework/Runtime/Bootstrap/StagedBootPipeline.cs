using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Bootstrap
{
    public sealed class BootStepOutcome
    {
        public string Description { get; }
        public BootStage Stage { get; }
        public bool Executed { get; }
        public bool SkippedForConsent { get; }
        public Exception DegradedError { get; }

        public BootStepOutcome(string description, BootStage stage, bool executed, bool skippedForConsent, Exception degradedError = null)
        {
            Description = description;
            Stage = stage;
            Executed = executed;
            SkippedForConsent = skippedForConsent;
            DegradedError = degradedError;
        }
    }

    /// <summary>
    /// Deterministic DAG Wave-Parallel Staged Boot Pipeline (Ch 8):
    /// - Stage 0 (Blocking): parallel wave execution of independent IDependentBootStep branches before First Interactive,
    ///   honoring AllowDegradedFailure where declared.
    /// - Stage 1 (Background): non-blocking consent-gated warmup with resumable ResumeConsentGatedStepsAsync.
    /// - Stage 2 (CommercialReady): independent account-ownership & commercial recovery barrier.
    /// </summary>
    public sealed class StagedBootPipeline
    {
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage0Waves;
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage1Waves;
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage2Waves;
        private readonly IConsentService _consent;
        private readonly List<BootStepOutcome> _outcomes = new List<BootStepOutcome>();
        private readonly HashSet<IBootStep> _completedSteps = new HashSet<IBootStep>();
        private readonly List<IBootStep> _consentSkippedSteps = new List<IBootStep>();

        public bool FirstInteractiveReached { get; private set; }
        public bool CommercialReadyReached { get; private set; }
        public IReadOnlyList<BootStepOutcome> Outcomes => _outcomes;

        public StagedBootPipeline(IEnumerable<IBootStep> steps, IConsentService consent = null)
        {
            var all = (steps ?? Array.Empty<IBootStep>()).Where(s => s != null).ToArray();
            _stage0Waves = BuildTopologicalWaves(all.Where(s => s.Stage == BootStage.Stage0_Blocking).ToList(), BootStage.Stage0_Blocking);
            _stage1Waves = BuildTopologicalWaves(all.Where(s => s.Stage == BootStage.Stage1_Background).ToList(), BootStage.Stage1_Background);
            _stage2Waves = BuildTopologicalWaves(all.Where(s => s.Stage == BootStage.Stage2_CommercialReady).ToList(), BootStage.Stage2_CommercialReady);
            _consent = consent;
        }

        public async UniTask RunStage0Async(Func<CancellationToken, UniTask> onFirstInteractive, CancellationToken ct = default)
        {
            await RunWavesAsync(_stage0Waves, throwOnCancel: true, ct);
            ct.ThrowIfCancellationRequested();
            FirstInteractiveReached = true;
            if (onFirstInteractive != null)
                await onFirstInteractive(ct);
        }

        public UniTask RunStage1BackgroundAsync(CancellationToken ct = default)
            => RunWavesAsync(_stage1Waves, throwOnCancel: false, ct);

        public async UniTask RunStage2CommercialReadyAsync(CancellationToken ct = default)
        {
            await RunWavesAsync(_stage2Waves, throwOnCancel: false, ct);
            CommercialReadyReached = true;
        }

        /// <summary>
        /// Resumes ONLY previously consent-skipped steps once privacy consent is granted,
        /// without re-executing already completed steps.
        /// </summary>
        public async UniTask<int> ResumeConsentGatedStepsAsync(CancellationToken ct = default)
        {
            if (!ConsentGranted() || _consentSkippedSteps.Count == 0) return 0;
            var toRun = _consentSkippedSteps.ToArray();
            _consentSkippedSteps.Clear();
            var executed = 0;
            for (var i = 0; i < toRun.Length; i++)
            {
                if (ct.IsCancellationRequested) break;
                var step = toRun[i];
                if (_completedSteps.Contains(step)) continue;
                await ExecuteSingleStepAsync(step, throwOnCancel: false, ct);
                executed++;
            }
            return executed;
        }

        private async UniTask RunWavesAsync(IReadOnlyList<IReadOnlyList<IBootStep>> waves, bool throwOnCancel, CancellationToken ct)
        {
            for (var w = 0; w < waves.Count; w++)
            {
                if (throwOnCancel) ct.ThrowIfCancellationRequested();
                else if (ct.IsCancellationRequested) return;

                var wave = waves[w];
                if (wave.Count == 1)
                {
                    await ExecuteSingleStepAsync(wave[0], throwOnCancel, ct);
                }
                else
                {
                    var tasks = new UniTask[wave.Count];
                    for (var i = 0; i < wave.Count; i++)
                        tasks[i] = ExecuteSingleStepAsync(wave[i], throwOnCancel, ct);
                    await UniTask.WhenAll(tasks);
                }
            }
        }

        private async UniTask ExecuteSingleStepAsync(IBootStep step, bool throwOnCancel, CancellationToken ct)
        {
            if (_completedSteps.Contains(step)) return;

            if (step.RequiresPrivacyConsent && !ConsentGranted())
            {
                if (!_consentSkippedSteps.Contains(step)) _consentSkippedSteps.Add(step);
                _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: false, skippedForConsent: true));
                return;
            }

            try
            {
                await step.ExecuteAsync(ct);
                _completedSteps.Add(step);
                _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false));
            }
            catch (OperationCanceledException)
            {
                if (throwOnCancel) throw;
            }
            catch (Exception ex) when (step.AllowDegradedFailure)
            {
                _completedSteps.Add(step);
                _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false, degradedError: ex));
            }
        }

        private bool ConsentGranted() => _consent == null || _consent.AllowsThirdPartySdks;

        private static IReadOnlyList<IReadOnlyList<IBootStep>> BuildTopologicalWaves(List<IBootStep> steps, BootStage stage)
        {
            var count = steps.Count;
            if (count == 0) return Array.Empty<IReadOnlyList<IBootStep>>();
            if (count == 1) return new IReadOnlyList<IBootStep>[] { new[] { steps[0] } };

            var byId = new Dictionary<string, int>(StringComparer.Ordinal);
            var hasAnyDeps = false;
            for (var i = 0; i < count; i++)
            {
                if (steps[i] is IDependentBootStep dep && !string.IsNullOrWhiteSpace(dep.StepId))
                {
                    if (byId.ContainsKey(dep.StepId))
                        throw new InvalidOperationException($"Duplicate BootStep StepId '{dep.StepId}' in {stage}.");
                    byId[dep.StepId] = i;
                }
            }

            var indegree = new int[count];
            var edges = new List<int>[count];
            for (var i = 0; i < count; i++) edges[i] = new List<int>();

            for (var i = 0; i < count; i++)
            {
                if (!(steps[i] is IDependentBootStep dep) || dep.DependsOn == null) continue;
                var seen = new HashSet<int>();
                for (var d = 0; d < dep.DependsOn.Count; d++)
                {
                    var reqId = dep.DependsOn[d];
                    if (string.IsNullOrWhiteSpace(reqId)) continue;
                    hasAnyDeps = true;
                    if (!byId.TryGetValue(reqId, out var depIdx))
                        throw new InvalidOperationException($"BootStep '{dep.StepId}' depends on unknown StepId '{reqId}' in {stage}.");
                    if (depIdx == i)
                        throw new InvalidOperationException($"BootStep '{dep.StepId}' cannot depend on itself.");
                    if (seen.Add(depIdx))
                    {
                        edges[depIdx].Add(i);
                        indegree[i]++;
                    }
                }
            }

            // If no explicit DAG edges exist, preserve strict Order serialization for legacy non-dependent IBootSteps
            if (!hasAnyDeps)
            {
                var ordered = steps
                    .OrderBy(s => s.Order)
                    .ThenBy(s => s.Description, StringComparer.Ordinal)
                    .Select(s => (IReadOnlyList<IBootStep>)new[] { s })
                    .ToList();
                return ordered;
            }

            var ready = new List<int>();
            for (var i = 0; i < count; i++)
                if (indegree[i] == 0) ready.Add(i);

            var waves = new List<IReadOnlyList<IBootStep>>();
            var processed = 0;

            while (ready.Count > 0)
            {
                ready.Sort((a, b) =>
                {
                    var c = steps[a].Order.CompareTo(steps[b].Order);
                    return c != 0 ? c : string.Compare(steps[a].Description, steps[b].Description, StringComparison.Ordinal);
                });

                var currentWave = new List<IBootStep>(ready.Count);
                var nextReady = new List<int>();
                for (var r = 0; r < ready.Count; r++)
                {
                    var cur = ready[r];
                    currentWave.Add(steps[cur]);
                    processed++;
                    foreach (var next in edges[cur])
                    {
                        indegree[next]--;
                        if (indegree[next] == 0)
                            nextReady.Add(next);
                    }
                }
                waves.Add(currentWave);
                ready = nextReady;
            }

            if (processed != count)
                throw new InvalidOperationException($"Circular dependency detected among BootSteps in {stage}.");

            return waves;
        }
    }
}
