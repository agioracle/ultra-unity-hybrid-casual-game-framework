using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Privacy;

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
    /// - Stage 0 (Blocking): parallel wave execution before First Interactive (honors AllowDegradedFailure).
    /// - Stage 1 (Background): non-blocking fail-closed consent-gated warmup + resumable ResumeConsentGatedStepsAsync.
    /// - Stage 2 (CommercialReady): independent account-ownership & commercial recovery barrier.
    /// </summary>
    public sealed class StagedBootPipeline
    {
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage0Waves;
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage1Waves;
        private readonly IReadOnlyList<IReadOnlyList<IBootStep>> _stage2Waves;
        private readonly int _stage0Total;
        private readonly int _stage1Total;
        private readonly int _stage2Total;
        private int _stage0Completed;
        private int _stage1Completed;
        private int _stage2Completed;
        private bool _resuming;
        private readonly IPrivacy _consent;
        private readonly IEventBus _eventBus;
        private readonly List<BootStepOutcome> _outcomes = new List<BootStepOutcome>();
        private readonly HashSet<IBootStep> _completedSteps = new HashSet<IBootStep>();
        private readonly HashSet<IBootStep> _inFlightSteps = new HashSet<IBootStep>();
        private readonly HashSet<string> _completedStepIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _skippedStepIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<IBootStep> _consentSkippedSteps = new List<IBootStep>();

        public bool FirstInteractiveReached { get; private set; }
        public bool CommercialReadyReached { get; private set; }
        internal event Action CommercialReady;
        public IReadOnlyList<BootStepOutcome> Outcomes => _outcomes;

        public StagedBootPipeline(IEnumerable<IBootStep> steps, IPrivacy consent = null, IEventBus eventBus = null)
        {
            var all = (steps ?? Array.Empty<IBootStep>()).Where(s => s != null).ToArray();
            var stage0Steps = all.Where(s => s.Stage == BootStage.Stage0_Blocking).ToList();
            var stage1Steps = all.Where(s => s.Stage == BootStage.Stage1_Background).ToList();
            var stage2Steps = all.Where(s => s.Stage == BootStage.Stage2_CommercialReady).ToList();

            _stage0Total = stage0Steps.Count;
            _stage1Total = stage1Steps.Count;
            _stage2Total = stage2Steps.Count;

            var priorIds = new HashSet<string>(StringComparer.Ordinal);
            _stage0Waves = BuildTopologicalWaves(stage0Steps, BootStage.Stage0_Blocking, priorIds);
            AddStepIds(stage0Steps, priorIds);
            _stage1Waves = BuildTopologicalWaves(stage1Steps, BootStage.Stage1_Background, priorIds);
            AddStepIds(stage1Steps, priorIds);
            _stage2Waves = BuildTopologicalWaves(stage2Steps, BootStage.Stage2_CommercialReady, priorIds);
            _consent = consent;
            _eventBus = eventBus;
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
            if (!ct.IsCancellationRequested) TryCompleteCommercialStage();
        }

        private void TryCompleteCommercialStage()
        {
            if (CommercialReadyReached || _stage2Completed != _stage2Total) return;
            CommercialReadyReached = true;
            var ready = CommercialReady;
            CommercialReady = null;
            ready?.Invoke();
        }

        /// <summary>
        /// Runs Stage 1 followed strictly by Stage 2 so any Stage 2 dependency on Stage 1 completes deterministically.
        /// </summary>
        public async UniTask RunBackgroundAndCommercialStagesAsync(CancellationToken ct = default)
        {
            await RunStage1BackgroundAsync(ct);
            await RunStage2CommercialReadyAsync(ct);
        }

        /// <summary>
        /// Resumes previously consent-skipped steps in topological wave order once privacy consent is granted.
        /// Preserves any remaining steps if cancelled mid-resume.
        /// </summary>
        public async UniTask<int> ResumeConsentGatedStepsAsync(CancellationToken ct = default)
        {
            if (_resuming || !ConsentGranted() || _consentSkippedSteps.Count == 0) return 0;
            _resuming = true;
            try
            {
                var executed = 0;
                // Drain until no runnable consent-skipped step remains (including dependents added while resuming).
                while (!ct.IsCancellationRequested && ConsentGranted() && _consentSkippedSteps.Count > 0)
                {
                    var progressed = false;
                    var snapshot = _consentSkippedSteps.ToArray();
                    for (var i = 0; i < snapshot.Length; i++)
                    {
                        if (ct.IsCancellationRequested || !ConsentGranted()) break;
                        var step = snapshot[i];
                        if (_completedSteps.Contains(step))
                        {
                            _consentSkippedSteps.Remove(step);
                            progressed = true;
                            continue;
                        }
                        if (_inFlightSteps.Contains(step)) continue;
                        if (step is IDependentBootStep depStep && depStep.DependsOn != null)
                        {
                            var depsReady = true;
                            for (var d = 0; d < depStep.DependsOn.Count; d++)
                            {
                                var depId = depStep.DependsOn[d]?.Trim();
                                if (!string.IsNullOrEmpty(depId) && !_completedStepIds.Contains(depId))
                                {
                                    depsReady = false;
                                    break;
                                }
                            }
                            if (!depsReady) continue;
                        }

                        await ExecuteSingleStepAsync(step, throwOnCancel: false, ct);
                        if (!_completedSteps.Contains(step))
                        {
                            progressed = false;
                            break;
                        }
                        executed++;
                        _consentSkippedSteps.Remove(step);
                        progressed = true;
                    }
                    if (!progressed) break;
                }
                if (_stage2Total > 0) TryCompleteCommercialStage();
                return executed;
            }
            finally { _resuming = false; }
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
            if (_completedSteps.Contains(step) || !_inFlightSteps.Add(step)) return;

            try
            {
                var depSkipped = false;
                if (step is IDependentBootStep depStep && depStep.DependsOn != null)
                {
                    for (var i = 0; i < depStep.DependsOn.Count; i++)
                    {
                        var d = depStep.DependsOn[i]?.Trim();
                        if (string.IsNullOrEmpty(d) || _completedStepIds.Contains(d)) continue;
                        // A cancelled prerequisite is unfinished, not consent-skipped.
                        // Retry it through the stage runner before starting this step.
                        if (!_skippedStepIds.Contains(d)) return;
                        depSkipped = true;
                    }
                }

                if ((step.RequiresPrivacyConsent && !ConsentGranted()) || depSkipped)
                {
                    if (!_consentSkippedSteps.Contains(step)) _consentSkippedSteps.Add(step);
                    if (step is IDependentBootStep ds && !string.IsNullOrEmpty(ds.StepId))
                        _skippedStepIds.Add(ds.StepId.Trim());
                    _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: false, skippedForConsent: true));
                    return;
                }

                try
                {
                    await step.ExecuteAsync(ct);
                    if (_completedSteps.Add(step))
                    {
                        if (step is IDependentBootStep ds && !string.IsNullOrEmpty(ds.StepId))
                        {
                            _completedStepIds.Add(ds.StepId.Trim());
                            _skippedStepIds.Remove(ds.StepId.Trim());
                        }
                        _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false));
                        PublishProgress(step.Stage, step.Description);
                    }
                }
                catch (OperationCanceledException)
                {
                    if (throwOnCancel) throw;
                }
                catch (Exception ex) when (step.AllowDegradedFailure)
                {
                    if (_completedSteps.Add(step))
                    {
                        if (step is IDependentBootStep ds && !string.IsNullOrEmpty(ds.StepId))
                        {
                            _completedStepIds.Add(ds.StepId.Trim());
                            _skippedStepIds.Remove(ds.StepId.Trim());
                        }
                        _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false, degradedError: ex));
                        PublishProgress(step.Stage, step.Description);
                    }
                }
            }
            finally
            {
                _inFlightSteps.Remove(step);
            }
        }

        private void PublishProgress(BootStage stage, string description)
        {
            int completed;
            int total;
            switch (stage)
            {
                case BootStage.Stage0_Blocking:
                    completed = ++_stage0Completed;
                    total = _stage0Total;
                    break;
                case BootStage.Stage1_Background:
                    completed = ++_stage1Completed;
                    total = _stage1Total;
                    break;
                default:
                    completed = ++_stage2Completed;
                    total = _stage2Total;
                    break;
            }

            if (_eventBus == null) return;
            var progress = total > 0 ? Math.Min(1f, (float)completed / total) : 1f;
            var evt = new BootProgressEvent(stage, completed, total, progress, description);
            _eventBus.Publish(in evt);
        }

        // Strict fail-closed privacy gate: missing IPrivacy NEVER authorizes consent-gated 3rd-party SDKs!
        private bool ConsentGranted() => _consent != null && _consent.AllowsThirdPartySdks;

        private static void AddStepIds(List<IBootStep> steps, HashSet<string> ids)
        {
            for (var i = 0; i < steps.Count; i++)
                if (steps[i] is IDependentBootStep ds && !string.IsNullOrWhiteSpace(ds.StepId))
                    ids.Add(ds.StepId.Trim());
        }

        private static IReadOnlyList<IReadOnlyList<IBootStep>> BuildTopologicalWaves(
            List<IBootStep> steps,
            BootStage stage,
            HashSet<string> priorStageStepIds)
        {
            var count = steps.Count;
            if (count == 0) return Array.Empty<IReadOnlyList<IBootStep>>();

            var idToIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                if (steps[i] is IDependentBootStep ds && !string.IsNullOrWhiteSpace(ds.StepId))
                {
                    var id = ds.StepId.Trim();
                    if (priorStageStepIds.Contains(id) || idToIndex.ContainsKey(id))
                        throw new InvalidOperationException($"Duplicate BootStep StepId '{id}' in {stage}.");
                    idToIndex[id] = i;
                }
            }

            var indegree = new int[count];
            var edges = new List<int>[count];
            for (var i = 0; i < count; i++) edges[i] = new List<int>();

            for (var i = 0; i < count; i++)
            {
                if (!(steps[i] is IDependentBootStep ds) || ds.DependsOn == null) continue;
                var seen = new HashSet<int>();
                for (var d = 0; d < ds.DependsOn.Count; d++)
                {
                    var depId = ds.DependsOn[d];
                    if (string.IsNullOrWhiteSpace(depId)) continue;
                    var trimmed = depId.Trim();
                    if (priorStageStepIds.Contains(trimmed)) continue; // satisfied by an earlier stage
                    if (!idToIndex.TryGetValue(trimmed, out var depIdx))
                        throw new InvalidOperationException($"BootStep '{ds.StepId}' depends on unknown StepId '{trimmed}' in {stage}.");
                    if (depIdx == i)
                        throw new InvalidOperationException($"BootStep '{ds.StepId}' cannot depend on itself.");
                    if (seen.Add(depIdx))
                    {
                        edges[depIdx].Add(i);
                        indegree[i]++;
                    }
                }
            }

            var waves = new List<IReadOnlyList<IBootStep>>();
            var processed = 0;

            var currentWaveIndices = new List<int>();
            for (var i = 0; i < count; i++)
                if (indegree[i] == 0) currentWaveIndices.Add(i);

            while (currentWaveIndices.Count > 0)
            {
                currentWaveIndices.Sort((a, b) =>
                {
                    var cmp = steps[a].Order.CompareTo(steps[b].Order);
                    return cmp != 0 ? cmp : string.CompareOrdinal(steps[a].Description, steps[b].Description);
                });

                var waveSteps = new IBootStep[currentWaveIndices.Count];
                var nextWaveIndices = new List<int>();

                for (var w = 0; w < currentWaveIndices.Count; w++)
                {
                    var idx = currentWaveIndices[w];
                    waveSteps[w] = steps[idx];
                    processed++;
                    for (var e = 0; e < edges[idx].Count; e++)
                    {
                        var next = edges[idx][e];
                        indegree[next]--;
                        if (indegree[next] == 0) nextWaveIndices.Add(next);
                    }
                }

                waves.Add(waveSteps);
                currentWaveIndices = nextWaveIndices;
            }

            if (processed != count)
                throw new InvalidOperationException($"Circular BootStep dependency detected in {stage}.");

            return waves;
        }
    }
}
