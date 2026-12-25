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
        public bool TryGetActiveFault(string domain, out string faultKey) { faultKey = null; return false; }
    }

    /// <summary>
    /// Live runtime-consumed 7-domain fault injection source powering Simulation Center (Ch 18).
    /// </summary>
    public sealed class RuntimeSimulationFaultSource : ISimulationFaultSource, IDisposable
    {
        private readonly Dictionary<string, string> _domainFaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool IsActive { get; private set; }
        public SimulationFaultSnapshot Current { get; private set; }

        public void SetSnapshot(SimulationFaultSnapshot snapshot)
        {
            Current = snapshot;
            IsActive = snapshot.HasAnyActiveFault || _domainFaults.Count > 0;
        }

        public void SetFault(string domain, string faultKey)
        {
            if (string.IsNullOrWhiteSpace(domain)) return;
            if (string.IsNullOrWhiteSpace(faultKey)) _domainFaults.Remove(domain.Trim());
            else _domainFaults[domain.Trim()] = faultKey.Trim();
            IsActive = _domainFaults.Count > 0 || Current.HasAnyActiveFault;
        }

        public void ClearAll()
        {
            _domainFaults.Clear();
            Current = default;
            IsActive = false;
        }

        public bool TryGetActiveFault(string domain, out string faultKey)
        {
            if (string.IsNullOrWhiteSpace(domain)) { faultKey = null; return false; }
            return _domainFaults.TryGetValue(domain.Trim(), out faultKey);
        }

        public void AttachToLiveDiagnosticsBridge()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = SetSnapshot;
            HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = () => Current;
            HcgfLiveDiagnosticsBridge.ClearFaults = ClearAll;
#endif
        }

        public void Dispose()
        {
            ClearAll();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = null;
            HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = null;
            HcgfLiveDiagnosticsBridge.ClearFaults = null;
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
