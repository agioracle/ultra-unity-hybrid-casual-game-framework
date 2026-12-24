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
    /// Deterministic Staged Boot Pipeline supporting intra-stage dependency topology (IDependentBootStep):
    /// - Stage 0 (Blocking): Kahn topological sort by DependsOn + Order before First Interactive.
    /// - Stage 1 (Background): non-blocking warmup gated by IConsentService with degraded failure isolation.
    /// </summary>
    public sealed class StagedBootPipeline
    {
        private readonly IReadOnlyList<IBootStep> _stage0;
        private readonly IReadOnlyList<IBootStep> _stage1;
        private readonly IConsentService _consent;
        private readonly List<BootStepOutcome> _outcomes = new List<BootStepOutcome>();

        public bool FirstInteractiveReached { get; private set; }
        public IReadOnlyList<BootStepOutcome> Outcomes => _outcomes;

        public StagedBootPipeline(IEnumerable<IBootStep> steps, IConsentService consent = null)
        {
            var all = (steps ?? Array.Empty<IBootStep>()).Where(s => s != null).ToArray();
            _stage0 = OrderStageSteps(all.Where(s => s.Stage == BootStage.Stage0_Blocking).ToList(), BootStage.Stage0_Blocking);
            _stage1 = OrderStageSteps(all.Where(s => s.Stage == BootStage.Stage1_Background).ToList(), BootStage.Stage1_Background);
            _consent = consent;
        }

        public async UniTask RunStage0Async(Func<CancellationToken, UniTask> onFirstInteractive, CancellationToken ct = default)
        {
            for (var i = 0; i < _stage0.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = _stage0[i];

                if (step.RequiresPrivacyConsent && !ConsentGranted())
                {
                    _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: false, skippedForConsent: true));
                    continue;
                }

                await step.ExecuteAsync(ct);
                _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false));
            }

            ct.ThrowIfCancellationRequested();
            FirstInteractiveReached = true;
            if (onFirstInteractive != null)
                await onFirstInteractive(ct);
        }

        public async UniTask RunStage1BackgroundAsync(CancellationToken ct = default)
        {
            for (var i = 0; i < _stage1.Count; i++)
            {
                if (ct.IsCancellationRequested) return;
                var step = _stage1[i];

                if (step.RequiresPrivacyConsent && !ConsentGranted())
                {
                    _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: false, skippedForConsent: true));
                    continue;
                }

                try
                {
                    await step.ExecuteAsync(ct);
                    _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false));
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex) when (step.AllowDegradedFailure)
                {
                    _outcomes.Add(new BootStepOutcome(step.Description, step.Stage, executed: true, skippedForConsent: false, degradedError: ex));
                }
            }
        }

        private bool ConsentGranted() => _consent == null || _consent.AllowsThirdPartySdks;

        private static IReadOnlyList<IBootStep> OrderStageSteps(List<IBootStep> steps, BootStage stage)
        {
            var count = steps.Count;
            if (count <= 1) return steps;

            var byId = new Dictionary<string, int>(StringComparer.Ordinal);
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

            var ready = new List<int>();
            for (var i = 0; i < count; i++)
                if (indegree[i] == 0) ready.Add(i);

            var sorted = new List<IBootStep>(count);
            while (ready.Count > 0)
            {
                ready.Sort((a, b) =>
                {
                    var c = steps[a].Order.CompareTo(steps[b].Order);
                    return c != 0 ? c : string.Compare(steps[a].Description, steps[b].Description, StringComparison.Ordinal);
                });

                var cur = ready[0];
                ready.RemoveAt(0);
                sorted.Add(steps[cur]);

                foreach (var next in edges[cur])
                {
                    indegree[next]--;
                    if (indegree[next] == 0)
                        ready.Add(next);
                }
            }

            if (sorted.Count != count)
                throw new InvalidOperationException($"Circular dependency detected among BootSteps in {stage}.");

            return sorted;
        }
    }
}
