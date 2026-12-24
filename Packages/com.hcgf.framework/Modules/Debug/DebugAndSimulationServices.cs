using System;
using System.Collections.Generic;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;

[assembly: HcgfModuleAssembly]

namespace HCGF.Debug
{
    public sealed class DebugCommandRegistry : IDebugCommandRegistry
    {
        private readonly List<DebugCommandEntry> _commands = new List<DebugCommandEntry>();
        public IReadOnlyList<DebugCommandEntry> Commands => _commands;

        public IDisposable Register(string group, string label, Action callback)
        {
            if (string.IsNullOrWhiteSpace(label) || callback == null) return EmptyDisposable.Instance;
            var entry = new DebugCommandEntry(group, label.Trim(), callback);
            Unregister(entry.Label);
            _commands.Add(entry);
            return new Registration(this, entry.Label);
        }

        public void Unregister(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            for (var i = _commands.Count - 1; i >= 0; i--)
                if (string.Equals(_commands[i].Label, label.Trim(), StringComparison.Ordinal))
                    _commands.RemoveAt(i);
        }

        public bool TryInvoke(string label)
        {
            for (var i = 0; i < _commands.Count; i++)
            {
                if (string.Equals(_commands[i].Label, label, StringComparison.Ordinal))
                {
                    _commands[i].Callback();
                    return true;
                }
            }
            return false;
        }

        private sealed class Registration : IDisposable
        {
            private DebugCommandRegistry _owner;
            private string _label;
            public Registration(DebugCommandRegistry owner, string label) { _owner = owner; _label = label; }
            public void Dispose() { _owner?.Unregister(_label); _owner = null; }
        }

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new EmptyDisposable();
            public void Dispose() { }
        }
    }

    /// <summary>Zero-overhead Release no-op registry so business code needs zero #if guards.</summary>
    public sealed class NullDebugCommandRegistry : IDebugCommandRegistry
    {
        private sealed class NoOpDisposable : IDisposable
        {
            public static readonly NoOpDisposable Instance = new NoOpDisposable();
            public void Dispose() { }
        }

        public IDisposable Register(string group, string label, Action callback) => NoOpDisposable.Instance;
    }

    /// <summary>
    /// Live runtime-consumed fault injection source powering Simulation Center (zero disconnected JSON stubs).
    /// Exposes both typed SimulationFaultSnapshot and keyed domain faults (identity/network/ads/iap/storage/clock/remote_config).
    /// </summary>
    public sealed class RuntimeSimulationFaultSource : ISimulationFaultSource
    {
        private readonly Dictionary<string, string> _domainFaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool IsActive { get; private set; }
        public SimulationFaultSnapshot Current { get; private set; }

        public void SetSnapshot(SimulationFaultSnapshot snapshot)
        {
            Current = snapshot;
            IsActive = snapshot.SimulateOffline || snapshot.ArtificialLatencyMs > 0 ||
                       snapshot.ForceBff503 || snapshot.ForceCloud409Conflict ||
                       snapshot.WeChatIosPaymentDisabled || snapshot.ClockOffsetMs != 0 ||
                       _domainFaults.Count > 0;
        }

        public void SetFault(string domain, string faultKey)
        {
            if (string.IsNullOrWhiteSpace(domain)) return;
            if (string.IsNullOrWhiteSpace(faultKey)) _domainFaults.Remove(domain.Trim());
            else _domainFaults[domain.Trim()] = faultKey.Trim();
            IsActive = _domainFaults.Count > 0 || Current.SimulateOffline || Current.ForceBff503 || Current.ForceCloud409Conflict;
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
            HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = SetSnapshot;
            HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = () => Current;
            HcgfLiveDiagnosticsBridge.ClearFaults = ClearAll;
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

    [HcgfModule(Id = "hcgf.debug", DisplayName = "HCGF Debug & Simulation Center", Order = 200, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Debug)]
    [HcgfProvidesCapability(typeof(IDebugCommandRegistry))]
    [HcgfProvidesCapability(typeof(ISimulationFaultSource))]
    internal sealed class DebugModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            if (context.IsDevelopmentBuild)
            {
                registrar.RegisterSingletonAsSelfAnd<DebugCommandRegistry, IDebugCommandRegistry>();
                var faults = new RuntimeSimulationFaultSource();
                faults.AttachToLiveDiagnosticsBridge();
                registrar.RegisterInstance<RuntimeSimulationFaultSource>(faults);
                registrar.RegisterInstance<ISimulationFaultSource>(faults);
            }
            else
            {
                registrar.RegisterSingleton<NullDebugCommandRegistry, IDebugCommandRegistry>();
                registrar.RegisterInstance<ISimulationFaultSource>(new RuntimeSimulationFaultSource());
            }
        }
    }
}
