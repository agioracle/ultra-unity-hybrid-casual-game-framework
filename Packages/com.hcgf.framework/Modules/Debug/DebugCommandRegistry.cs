using System;
using System.Collections.Generic;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;

[assembly: HcgfModuleAssembly]

namespace HCGF.Debug
{
    [HCGF.Contracts.Modules.Preserve]
    public sealed class DebugCommandRegistry : IParameterizedDebugCommandRegistry
    {
        private readonly List<DebugCommandEntry> _commands = new List<DebugCommandEntry>();
        private readonly List<Registration> _owners = new List<Registration>();

        private void RemoveAt(int index)
        {
            _owners[index].Detach();
            _owners.RemoveAt(index);
            _commands.RemoveAt(index);
        }

        public IReadOnlyList<DebugCommandEntry> Commands => _commands;

        public IDisposable Register(string group, string label, Action callback)
        {
            if (string.IsNullOrWhiteSpace(label) || callback == null) return EmptyDisposable.Instance;
            var entry = new DebugCommandEntry(group, label.Trim(), callback);
            Unregister(entry.Group, entry.Label);
            _commands.Add(entry);
            var owner = new Registration(this);
            _owners.Add(owner);
            return owner;
        }

        public IDisposable Register(string group, string label, Action<string> callback, string defaultArgument = "")
        {
            if (string.IsNullOrWhiteSpace(label) || callback == null) return EmptyDisposable.Instance;
            var entry = new DebugCommandEntry(group, label.Trim(), callback, defaultArgument);
            Unregister(entry.Group, entry.Label);
            _commands.Add(entry);
            var owner = new Registration(this);
            _owners.Add(owner);
            return owner;
        }

        public void Unregister(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            for (var i = _commands.Count - 1; i >= 0; i--)
                if (string.Equals(_commands[i].Label, label.Trim(), StringComparison.Ordinal))
                    RemoveAt(i);
        }

        public void Unregister(string group, string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            var normGroup = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
            for (var i = _commands.Count - 1; i >= 0; i--)
                if (string.Equals(_commands[i].Group, normGroup, StringComparison.Ordinal) &&
                    string.Equals(_commands[i].Label, label.Trim(), StringComparison.Ordinal))
                    RemoveAt(i);
        }

        public bool TryInvoke(string label) => Invoke(null, label, hasExplicitArg: false, arg: null);

        public bool TryInvoke(string group, string label)
            => Invoke(string.IsNullOrWhiteSpace(group) ? "General" : group.Trim(), label?.Trim(), hasExplicitArg: false, arg: null);

        public bool TryInvokeWithArg(string label, string argument) => Invoke(null, label, hasExplicitArg: true, arg: argument);

        public bool TryInvoke(string group, string label, string argument)
            => Invoke(string.IsNullOrWhiteSpace(group) ? "General" : group.Trim(), label?.Trim(), hasExplicitArg: true, arg: argument);

        private bool Invoke(string group, string label, bool hasExplicitArg, string arg)
        {
            for (var i = 0; i < _commands.Count; i++)
            {
                if ((group == null || _commands[i].Group == group) && string.Equals(_commands[i].Label, label, StringComparison.Ordinal))
                {
                    if (_commands[i].HasArgument)
                        _commands[i].ParameterizedCallback(hasExplicitArg ? (arg ?? string.Empty) : _commands[i].DefaultArgument);
                    else
                        _commands[i].Callback();
                    return true;
                }
            }
            return false;
        }

        private sealed class Registration : IDisposable
        {
            private DebugCommandRegistry _owner;
            public Registration(DebugCommandRegistry owner) => _owner = owner;
            public void Detach() => _owner = null;
            public void Dispose()
            {
                if (_owner != null) _owner.RemoveAt(_owner._owners.IndexOf(this));
            }
        }

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new EmptyDisposable();
            public void Dispose() { }
        }
    }

    /// <summary>Zero-overhead Release no-op registry so business code needs zero #if guards.</summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class NullDebugCommandRegistry : IParameterizedDebugCommandRegistry
    {
        private sealed class NoOpDisposable : IDisposable
        {
            public static readonly NoOpDisposable Instance = new NoOpDisposable();
            public void Dispose() { }
        }

        public IDisposable Register(string group, string label, Action callback) => NoOpDisposable.Instance;
        public IDisposable Register(string group, string label, Action<string> callback, string defaultArgument = "") => NoOpDisposable.Instance;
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
                registrar.RegisterSingletonAsSelfAnd<DebugCommandRegistry, IDebugCommandRegistry, IParameterizedDebugCommandRegistry>();
                // RegisterInstance does not transfer ownership to VContainer.
                registrar.RegisterFactory<RuntimeSimulationFaultSource>(_ =>
                {
                    var faults = new RuntimeSimulationFaultSource();
                    faults.AttachToLiveDiagnosticsBridge();
                    return faults;
                });
                registrar.RegisterFactory<ISimulationFaultSource>(r => r.Resolve<RuntimeSimulationFaultSource>());
            }
            else
            {
                registrar.RegisterSingleton<NullDebugCommandRegistry, IDebugCommandRegistry>();
                registrar.RegisterInstance<ISimulationFaultSource>(NullSimulationFaultSource.Instance);
            }
        }
    }
}
