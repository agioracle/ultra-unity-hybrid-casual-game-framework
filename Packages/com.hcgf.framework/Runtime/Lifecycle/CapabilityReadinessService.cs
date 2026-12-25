using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Runtime.Lifecycle
{
    /// <summary>
    /// Tracks the 5+1 module lifecycle states (Available/Installed/Registered/Ready/Enabled/Deactivated)
    /// and answers capability readiness queries deterministically without runtime reflection.
    /// </summary>
    public sealed class CapabilityReadinessService : IModuleReadinessRegistry
    {
        private readonly Dictionary<string, ModuleLifecycleState> _moduleStates =
            new Dictionary<string, ModuleLifecycleState>(StringComparer.Ordinal);
        private readonly Dictionary<string, Func<bool>> _policyPredicates =
            new Dictionary<string, Func<bool>>(StringComparer.Ordinal);
        private readonly Dictionary<Type, (string ModuleId, Func<bool> Gate)> _capabilityBindings =
            new Dictionary<Type, (string, Func<bool>)>();
        private readonly List<string> _registeredIds = new List<string>();
        private readonly List<string> _deactivatedIds = new List<string>();

        public void SeedFromBootstrap(IEnumerable<string> registeredModuleIds, IEnumerable<string> deactivatedModuleIds = null)
        {
            if (registeredModuleIds != null)
            {
                foreach (var id in registeredModuleIds)
                {
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (!_registeredIds.Contains(id)) _registeredIds.Add(id);
                    _moduleStates[id] = ModuleLifecycleState.Registered;
                }
            }

            if (deactivatedModuleIds != null)
            {
                foreach (var id in deactivatedModuleIds)
                {
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (!_deactivatedIds.Contains(id)) _deactivatedIds.Add(id);
                    _moduleStates[id] = ModuleLifecycleState.Deactivated;
                }
            }
        }

        public void RegisterKnownInstalled(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId)) return;
            if (!_moduleStates.ContainsKey(moduleId))
                _moduleStates[moduleId] = ModuleLifecycleState.Installed;
        }

        public void SetModuleState(string moduleId, ModuleLifecycleState state)
        {
            if (string.IsNullOrWhiteSpace(moduleId)) return;
            _moduleStates[moduleId] = state;
        }

        public void MarkAllRegisteredReady()
        {
            for (var i = 0; i < _registeredIds.Count; i++)
            {
                var id = _registeredIds[i];
                if (_moduleStates.TryGetValue(id, out var st) && st == ModuleLifecycleState.Registered)
                    _moduleStates[id] = ModuleLifecycleState.Ready;
            }
        }

        public void SetProductPolicyPredicate(string moduleId, Func<bool> policyAllows)
        {
            if (string.IsNullOrWhiteSpace(moduleId)) return;
            if (policyAllows == null) _policyPredicates.Remove(moduleId);
            else _policyPredicates[moduleId] = policyAllows;
        }

        public void MarkAllReadyEnabled()
        {
            for (var i = 0; i < _registeredIds.Count; i++)
            {
                var id = _registeredIds[i];
                if (_moduleStates.TryGetValue(id, out var st) && st == ModuleLifecycleState.Ready)
                {
                    if (!_policyPredicates.TryGetValue(id, out var policy) || policy())
                        _moduleStates[id] = ModuleLifecycleState.Enabled;
                }
            }
        }

        public void BindCapability<TCapability>(string moduleId, Func<bool> operationalGate = null) where TCapability : class
            => BindCapability(typeof(TCapability), moduleId, operationalGate);

        public void BindCapability(Type capabilityContract, string moduleId, Func<bool> operationalGate = null)
        {
            if (capabilityContract != null)
                _capabilityBindings[capabilityContract] = (moduleId ?? string.Empty, operationalGate);
        }

        public ModuleLifecycleState GetModuleState(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId)) return ModuleLifecycleState.Available;
            if (!_moduleStates.TryGetValue(moduleId, out var state)) return ModuleLifecycleState.Available;
            // Live product policy enforcement: Enabled degrades cleanly to Ready if product policy turns off
            if (state == ModuleLifecycleState.Enabled && _policyPredicates.TryGetValue(moduleId, out var policy) && !policy())
                return ModuleLifecycleState.Ready;
            return state;
        }

        /// <summary>Strictly enforces Ch 4.4: Ready (technical) != Enabled (product policy allowed).</summary>
        public bool IsModuleOperational(string moduleId)
            => GetModuleState(moduleId) == ModuleLifecycleState.Enabled;

        public ModuleCapabilityStatus QueryCapability(Type capabilityContract)
        {
            if (capabilityContract == null)
                return new ModuleCapabilityStatus(ModuleLifecycleState.Available, string.Empty, "null_contract");

            if (!_capabilityBindings.TryGetValue(capabilityContract, out var binding))
                return new ModuleCapabilityStatus(ModuleLifecycleState.Available, string.Empty, "capability_not_bound");

            var state = GetModuleState(binding.ModuleId);
            if (state == ModuleLifecycleState.Deactivated)
                return new ModuleCapabilityStatus(ModuleLifecycleState.Deactivated, binding.ModuleId, "module_deactivated");

            if (state == ModuleLifecycleState.Ready)
            {
                var blockedByPolicy = _policyPredicates.TryGetValue(binding.ModuleId, out var p) && !p();
                return new ModuleCapabilityStatus(ModuleLifecycleState.Ready, binding.ModuleId, blockedByPolicy ? "disabled_by_policy" : "not_yet_enabled");
            }

            if (state == ModuleLifecycleState.Enabled && binding.Gate != null && !binding.Gate())
                return new ModuleCapabilityStatus(ModuleLifecycleState.Ready, binding.ModuleId, "runtime_gate_closed");

            return new ModuleCapabilityStatus(state, binding.ModuleId, state == ModuleLifecycleState.Enabled ? "ok" : state.ToString());
        }

        public ModuleCapabilityStatus QueryCapability<TCapability>() where TCapability : class
            => QueryCapability(typeof(TCapability));

        public IReadOnlyList<string> GetRegisteredModuleIds() => _registeredIds;
        public IReadOnlyList<string> GetDeactivatedModuleIds() => _deactivatedIds;
    }

    /// <summary>
    /// Fault-isolated 1:N fanout helper for ProviderCardinality.Multiple capabilities
    /// (e.g., IAnalyticsSink, IMemoryPressureResponder). One failing provider never blocks siblings.
    /// </summary>
    public static class MultiProviderFanout
    {
        public static int InvokeEach<TProvider>(
            IReadOnlyList<TProvider> providers,
            Action<TProvider> action,
            Action<TProvider, Exception> onError = null) where TProvider : class
        {
            if (providers == null || action == null) return 0;
            var succeeded = 0;
            for (var i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                if (p == null) continue;
                try
                {
                    action(p);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    onError?.Invoke(p, ex);
                }
            }
            return succeeded;
        }

        public static async UniTask<int> InvokeEachAsync<TProvider>(
            IReadOnlyList<TProvider> providers,
            Func<TProvider, CancellationToken, UniTask> action,
            Action<TProvider, Exception> onError = null,
            CancellationToken ct = default) where TProvider : class
        {
            if (providers == null || action == null) return 0;
            var succeeded = 0;
            for (var i = 0; i < providers.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var p = providers[i];
                if (p == null) continue;
                try
                {
                    await action(p, ct);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    onError?.Invoke(p, ex);
                }
            }
            return succeeded;
        }
    }
}
