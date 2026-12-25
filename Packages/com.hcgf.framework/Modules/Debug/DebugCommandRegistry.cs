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
            Unregister(entry.Group, entry.Label);
            _commands.Add(entry);
            return new Registration(this, entry.Group, entry.Label);
        }

        public void Unregister(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            for (var i = _commands.Count - 1; i >= 0; i--)
                if (string.Equals(_commands[i].Label, label.Trim(), StringComparison.Ordinal))
                    _commands.RemoveAt(i);
        }

        public void Unregister(string group, string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            var normGroup = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
            for (var i = _commands.Count - 1; i >= 0; i--)
                if (string.Equals(_commands[i].Group, normGroup, StringComparison.Ordinal) &&
                    string.Equals(_commands[i].Label, label.Trim(), StringComparison.Ordinal))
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
            private readonly string _group;
            private readonly string _label;
            public Registration(DebugCommandRegistry owner, string group, string label) { _owner = owner; _group = group; _label = label; }
            public void Dispose() { _owner?.Unregister(_group, _label); _owner = null; }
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
                registrar.RegisterInstance<ISimulationFaultSource>(NullSimulationFaultSource.Instance);
            }
        }
    }
}
