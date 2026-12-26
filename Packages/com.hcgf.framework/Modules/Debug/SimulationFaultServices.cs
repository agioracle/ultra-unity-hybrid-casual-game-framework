using System;
using System.Collections.Generic;
using HCGF.Contracts.Debug;

namespace HCGF.Debug
{
    /// <summary>Zero-overhead immutable Release fault source guaranteeing faults can never activate in Release builds.</summary>
    public sealed class NullSimulationFaultSource : ISimulationFaultSource
    {
        public static readonly NullSimulationFaultSource Instance = new NullSimulationFaultSource();
        public bool IsActive => false;
        public SimulationFaultSnapshot Current => default;
    }

    /// <summary>
    /// Live runtime-consumed 7-domain fault injection source powering Simulation Center (Ch 18).
    /// </summary>
    public sealed class RuntimeSimulationFaultSource : ISimulationFaultSource, IDisposable
    {
        public bool IsActive { get; private set; }
        public SimulationFaultSnapshot Current { get; private set; }

        public void SetSnapshot(SimulationFaultSnapshot snapshot)
        {
            Current = snapshot;
            IsActive = snapshot.HasAnyActiveFault;
        }

        public void ClearAll()
        {
            Current = default;
            IsActive = false;
        }

        private SimulationFaultSnapshot ReadSnapshot() => Current;

        public void AttachToLiveDiagnosticsBridge()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = SetSnapshot;
            HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = ReadSnapshot;
            HcgfLiveDiagnosticsBridge.ClearFaults = ClearAll;
#endif
        }

        public void Dispose()
        {
            ClearAll();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot == SetSnapshot) HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = null;
            if (HcgfLiveDiagnosticsBridge.ReadFaultSnapshot == ReadSnapshot) HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = null;
            if (HcgfLiveDiagnosticsBridge.ClearFaults == ClearAll) HcgfLiveDiagnosticsBridge.ClearFaults = null;
#endif
        }
    }

    public sealed class SimulationStep
    {
        public string Name { get; }
        public Action<RuntimeSimulationFaultSource> Arrange { get; }
        public Func<bool> ActAndAssert { get; }

        public SimulationStep(string name, Action<RuntimeSimulationFaultSource> arrange, Func<bool> actAndAssert)
        {
            Name = name;
            Arrange = arrange;
            ActAndAssert = actAndAssert ?? throw new ArgumentNullException(nameof(actAndAssert));
        }
    }

    public sealed class SimulationScriptReport
    {
        public string ScriptName { get; set; }
        public int PassedSteps { get; set; }
        public int FailedSteps { get; set; }
        public List<string> FailureMessages { get; } = new List<string>();
        public bool Succeeded => FailedSteps == 0;
    }

    /// <summary>
    /// Replays multi-step Simulation Center fault scripts against real runtime services and asserts invariants.
    /// </summary>
    public static class SimulationScenarioRunner
    {
        public static SimulationScriptReport Run(string scriptName, RuntimeSimulationFaultSource faultSource, IReadOnlyList<SimulationStep> steps)
        {
            var report = new SimulationScriptReport { ScriptName = scriptName ?? "unnamed" };
            faultSource.ClearAll();
            try
            {
                for (var i = 0; i < steps.Count; i++)
                {
                    var step = steps[i];
                    try
                    {
                        step.Arrange?.Invoke(faultSource);
                        if (step.ActAndAssert())
                            report.PassedSteps++;
                        else
                        {
                            report.FailedSteps++;
                            report.FailureMessages.Add($"Step '{step.Name}' assertion returned false.");
                        }
                    }
                    catch (Exception ex)
                    {
                        report.FailedSteps++;
                        report.FailureMessages.Add($"Step '{step.Name}' threw: {ex.Message}");
                    }
                }
            }
            finally
            {
                faultSource.ClearAll();
            }
            return report;
        }
    }
}
