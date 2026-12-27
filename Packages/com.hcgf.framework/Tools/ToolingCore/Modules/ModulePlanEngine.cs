using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HCGF.Tooling.Core.Modules
{
    public enum ModulePlanOperation : byte
    {
        Install = 0,
        SwitchProvider = 1,
        Deactivate = 2,
        Remove = 3,
        Upgrade = 4
    }

    public sealed class ModuleMutationPlan
    {
        public ModulePlanOperation Operation { get; set; }
        public List<string> RequestedTargets { get; } = new List<string>();
        public List<string> AddedModules { get; } = new List<string>();
        public List<string> AutoPulledDependencies { get; } = new List<string>();
        public List<string> DeactivatedModules { get; } = new List<string>();
        public List<string> ReactivatedModules { get; } = new List<string>();
        public List<string> RemovedModules { get; } = new List<string>();
        public List<string> AddedAssemblyRefs { get; } = new List<string>();
        public List<string> RemovedAssemblyRefs { get; } = new List<string>();
        public Dictionary<string, string> AddedManifestPackages { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> RemovedManifestPackages { get; } = new List<string>();
        public Dictionary<string, string> UpdatedProviderSelections { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        internal string PlayerCondition { get; set; }
        public List<string> PreservedSaveKeys { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Blockers { get; } = new List<string>();
        public string PreviewToken { get; set; } = string.Empty;

        public bool CanApply => Blockers.Count == 0 && !string.IsNullOrEmpty(PreviewToken);

        public string ComputeCanonicalSummary()
        {
            var sb = new StringBuilder(512);
            sb.AppendLine($"OP={Operation}");
            sb.AppendLine($"REQ={string.Join(",", RequestedTargets.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"ADD_MOD={string.Join(",", AddedModules.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"AUTO_DEP={string.Join(",", AutoPulledDependencies.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"DEACT={string.Join(",", DeactivatedModules.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"REACT={string.Join(",", ReactivatedModules.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"REM_MOD={string.Join(",", RemovedModules.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"ADD_REF={string.Join(",", AddedAssemblyRefs.OrderBy(x => x, StringComparer.Ordinal))}");
            sb.AppendLine($"REM_REF={string.Join(",", RemovedAssemblyRefs.OrderBy(x => x, StringComparer.Ordinal))}");
            foreach (var kv in AddedManifestPackages.OrderBy(k => k.Key, StringComparer.Ordinal))
                sb.AppendLine($"PKG={kv.Key}->{kv.Value}");
            foreach (var remPkg in RemovedManifestPackages.OrderBy(x => x, StringComparer.Ordinal))
                sb.AppendLine($"REM_PKG={remPkg}");
            foreach (var kv in UpdatedProviderSelections.OrderBy(k => k.Key, StringComparer.Ordinal))
                sb.AppendLine($"PROV={kv.Key}->{kv.Value}");
            if (PlayerCondition != null) sb.AppendLine("WHEN=" + PlayerCondition);
            return sb.ToString();
        }

        public void FinalizePreviewToken()
        {
            if (Blockers.Count > 0)
            {
                PreviewToken = string.Empty;
                return;
            }
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(ComputeCanonicalSummary()));
                var sb = new StringBuilder(16);
                for (var i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
                PreviewToken = "plan-" + sb;
            }
        }
    }

    /// <summary>
    /// Zero-hardcoding generic dependency, reverse-dependency, provider conflict, platform compatibility,
    /// module upgrade, and save-impact planner. Identical behavior in Unity Studio UI and HCGF.Cli.
    /// </summary>
    public static class ModulePlanEngine
    {
        public static ModuleMutationPlan PlanInstall(
            string projectRoot,
            IEnumerable<string> moduleIds,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new ModuleMutationPlan { Operation = ModulePlanOperation.Install };
            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var byId = catalog.Modules.ToDictionary(m => m.Id, StringComparer.Ordinal);
            var requested = (moduleIds ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();
            plan.RequestedTargets.AddRange(requested);

            if (requested.Count == 0)
            {
                plan.Blockers.Add("No module IDs specified for installation.");
                return plan;
            }

            var targetPlatforms = ProjectLockManager.ReadPlatforms(projectRoot)?.TargetPlatforms ?? new List<string>();
            var activeModules = new HashSet<string>(
                catalog.Modules.Where(m => m.State == "Registered").Select(m => m.Id),
                StringComparer.Ordinal);

            var toVisit = new Queue<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);

            foreach (var id in requested)
            {
                if (!byId.TryGetValue(id, out var mod))
                {
                    plan.Blockers.Add($"Module '{id}' was not found in discovered catalog.");
                    continue;
                }
                toVisit.Enqueue(id);
            }

            if (plan.Blockers.Count > 0) return plan;

            while (toVisit.Count > 0)
            {
                var curId = toVisit.Dequeue();
                if (!visited.Add(curId)) continue;

                var mod = byId[curId];
                CheckPlatformCompatibility(mod, targetPlatforms, plan);

                if (mod.State == "Deactivated")
                    plan.ReactivatedModules.Add(curId);
                else if (mod.State != "Registered")
                    plan.AddedModules.Add(curId);

                if (!requested.Contains(curId) && mod.State != "Registered")
                    plan.AutoPulledDependencies.Add(curId);

                if (!string.IsNullOrEmpty(mod.AssemblyName) && !catalog.BootstrapAssemblyRefs.Contains(mod.AssemblyName))
                    AddUnique(plan.AddedAssemblyRefs, mod.AssemblyName);

                if (mod.IsExternalPackage && !string.IsNullOrEmpty(mod.PackageName) && !string.IsNullOrEmpty(mod.PackageRoot))
                {
                    var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(
                        System.IO.Path.Combine(projectRoot, "Packages"), mod.PackageRoot));
                    plan.AddedManifestPackages[mod.PackageName] = "file:" + rel;
                }

                foreach (var reqCap in mod.Requires.Select(ModuleCatalogDiscovery.ShortTypeName))
                {
                    var providerCandidates = catalog.Providers.Where(p => string.Equals(p.ContractName, reqCap, StringComparison.Ordinal)).ToList();
                    var activeProviderExists = providerCandidates.Any(p => catalog.BootstrapAssemblyRefs.Contains(p.AssemblyName));
                    var modSuppliers = catalog.Modules.Where(m => m.Provides.Any(p => string.Equals(ModuleCatalogDiscovery.ShortTypeName(p), reqCap, StringComparison.Ordinal))).ToList();
                    var activeModSupplierExists = modSuppliers.Any(m => activeModules.Contains(m.Id) || visited.Contains(m.Id));

                    if (activeProviderExists || activeModSupplierExists)
                        continue;

                    if (modSuppliers.Count == 1)
                    {
                        toVisit.Enqueue(modSuppliers[0].Id);
                    }
                    else if (modSuppliers.Count > 1)
                    {
                        plan.Warnings.Add($"Capability '{reqCap}' required by '{curId}' has multiple module suppliers: [{string.Join(", ", modSuppliers.Select(s => s.Id))}].");
                    }
                    else if (providerCandidates.Count == 1)
                    {
                        var prov = providerCandidates[0];
                        if (!string.IsNullOrEmpty(prov.AssemblyName) && !catalog.BootstrapAssemblyRefs.Contains(prov.AssemblyName))
                            AddUnique(plan.AddedAssemblyRefs, prov.AssemblyName);
                        if (prov.Kind == "DevelopmentSimulation")
                            plan.Warnings.Add($"Provider '{prov.ProviderId}' for '{reqCap}' is a DevelopmentSimulation provider (blocked in Release builds by HCGF003).");

                        // Resolve transitive capabilities required by the pulled provider (e.g. IBffHttpClient -> IHttpService)
                        PullTransitiveProviderRequires(catalog, prov, plan);
                    }
                    else if (providerCandidates.Count > 1)
                    {
                        plan.Warnings.Add($"Capability '{reqCap}' required by '{curId}' has multiple providers ({string.Join(", ", providerCandidates.Select(p => p.ProviderId))}); select one via switch-provider.");
                    }
                    else
                    {
                        plan.Blockers.Add($"Required capability '{reqCap}' of module '{curId}' has no discovered provider or module supplier.");
                    }
                }
            }

            plan.FinalizePreviewToken();
            return plan;
        }

        public static ModuleMutationPlan PlanSwitchProvider(
            string projectRoot,
            string contractName,
            string providerId,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new ModuleMutationPlan { Operation = ModulePlanOperation.SwitchProvider };
            var shortContract = ModuleCatalogDiscovery.ShortTypeName(contractName);
            plan.RequestedTargets.Add(shortContract + "=" + providerId);

            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var match = catalog.Providers.FirstOrDefault(p =>
                string.Equals(p.ContractName, shortContract, StringComparison.Ordinal) &&
                string.Equals(p.ProviderId, providerId, StringComparison.Ordinal));

            if (match == null)
            {
                plan.Blockers.Add($"Provider '{providerId}' for contract '{shortContract}' was not found in catalog.");
                return plan;
            }

            if (!string.IsNullOrEmpty(match.AssemblyName) && !catalog.BootstrapAssemblyRefs.Contains(match.AssemblyName))
                AddUnique(plan.AddedAssemblyRefs, match.AssemblyName);

            if (match.IsExternalPackage && !string.IsNullOrEmpty(match.PackageName) && !string.IsNullOrEmpty(match.PackageRoot))
            {
                var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(
                    System.IO.Path.Combine(projectRoot, "Packages"), match.PackageRoot));
                plan.AddedManifestPackages[match.PackageName] = "file:" + rel;
            }

            if (match.Kind == "DevelopmentSimulation")
                plan.Warnings.Add($"Selected provider '{providerId}' is a DevelopmentSimulation provider and will be rejected in Release builds (HCGF003).");

            plan.UpdatedProviderSelections[match.ContractFullName] = match.ProviderId;
            // Unity also defines the active WebGL channel while compiling Editor assemblies.
            switch (match.Platforms)
            {
                case "HcgfPlatforms.WeChatMiniGame": plan.PlayerCondition = "!UNITY_EDITOR && WECHAT_MINIGAME"; break;
                case "HcgfPlatforms.DouyinMiniGame": plan.PlayerCondition = "!UNITY_EDITOR && DOUYIN_MINIGAME"; break;
            }
            plan.FinalizePreviewToken();
            return plan;
        }

        public static ModuleMutationPlan PlanDeactivate(
            string projectRoot,
            string moduleId,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new ModuleMutationPlan { Operation = ModulePlanOperation.Deactivate };
            plan.RequestedTargets.Add(moduleId ?? string.Empty);

            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var target = catalog.Modules.FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
            if (target == null)
            {
                plan.Blockers.Add($"Module '{moduleId}' not found in catalog.");
                return plan;
            }

            if (string.Equals(target.Id, "hcgf.runtime.core", StringComparison.Ordinal))
            {
                plan.Blockers.Add("Core runtime module 'hcgf.runtime.core' cannot be deactivated.");
                return plan;
            }

            CheckReverseDependents(catalog, target, plan);
            if (plan.Blockers.Count > 0) return plan;

            plan.DeactivatedModules.Add(target.Id);
            CollectSaveKeys(catalog, target, plan.PreservedSaveKeys);
            if (plan.PreservedSaveKeys.Count > 0)
                plan.Warnings.Add($"Safe Deactivation preserves save keys verbatim: [{string.Join(", ", plan.PreservedSaveKeys)}].");

            plan.FinalizePreviewToken();
            return plan;
        }

        public static ModuleMutationPlan PlanRemove(
            string projectRoot,
            string moduleId,
            bool confirmDataImpact,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new ModuleMutationPlan { Operation = ModulePlanOperation.Remove };
            plan.RequestedTargets.Add(moduleId ?? string.Empty);

            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var target = catalog.Modules.FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
            if (target == null)
            {
                plan.Blockers.Add($"Module '{moduleId}' not found in catalog.");
                return plan;
            }

            if (string.Equals(target.Id, "hcgf.runtime.core", StringComparison.Ordinal))
            {
                plan.Blockers.Add("Core runtime module 'hcgf.runtime.core' cannot be removed.");
                return plan;
            }

            CheckReverseDependents(catalog, target, plan);

            var saveKeys = new List<string>();
            CollectSaveKeys(catalog, target, saveKeys);
            if (saveKeys.Count > 0)
            {
                plan.PreservedSaveKeys.AddRange(saveKeys);
                if (!confirmDataImpact)
                {
                    plan.Blockers.Add($"Module '{target.Id}' owns persisted save schema(s) [{string.Join(", ", saveKeys)}]. Prefer 'deactivate' to preserve data safely, or pass --confirm-data-impact.");
                    return plan;
                }
                plan.Warnings.Add($"Removing module '{target.Id}' with persisted save keys [{string.Join(", ", saveKeys)}]; existing player files remain preserved as unknown keys in ShardedSaveService.");
            }

            if (plan.Blockers.Count > 0) return plan;

            plan.RemovedModules.Add(target.Id);
            var sharedByActive = !string.IsNullOrEmpty(target.AssemblyName) && catalog.Modules.Any(m =>
                !string.Equals(m.Id, target.Id, StringComparison.Ordinal) &&
                m.State == "Registered" &&
                string.Equals(m.AssemblyName, target.AssemblyName, StringComparison.Ordinal));
            if (sharedByActive)
            {
                // Shared assembly still needed by sibling active module -> keep deactivated in CompositionSelection.g.cs!
                plan.DeactivatedModules.Add(target.Id);
                plan.Warnings.Add($"Module '{target.Id}' shares assembly '{target.AssemblyName}' with active sibling module(s); deactivated in CompositionSelection.g.cs instead of stripping the shared assembly reference.");
            }
            else if (!string.IsNullOrEmpty(target.AssemblyName) && catalog.BootstrapAssemblyRefs.Contains(target.AssemblyName))
            {
                AddUnique(plan.RemovedAssemblyRefs, target.AssemblyName);
            }

            if (target.IsExternalPackage && !string.IsNullOrEmpty(target.PackageName))
            {
                var otherActiveInPkg = catalog.Modules.Any(m =>
                    !string.Equals(m.Id, target.Id, StringComparison.Ordinal) &&
                    m.State == "Registered" &&
                    string.Equals(m.PackageName, target.PackageName, StringComparison.Ordinal));
                if (!otherActiveInPkg)
                    AddUnique(plan.RemovedManifestPackages, target.PackageName);
            }

            plan.FinalizePreviewToken();
            return plan;
        }

        public static ModuleMutationPlan PlanUpgradeModule(
            string projectRoot,
            string moduleId,
            string targetVersionSpec,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new ModuleMutationPlan { Operation = ModulePlanOperation.Upgrade };
            plan.RequestedTargets.Add($"{moduleId}@{targetVersionSpec}");

            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var target = catalog.Modules.FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
            if (target == null)
            {
                plan.Blockers.Add($"Module '{moduleId}' not found in catalog.");
                return plan;
            }
            if (string.IsNullOrWhiteSpace(targetVersionSpec))
            {
                plan.Blockers.Add("Target package version/spec is required for module upgrade.");
                return plan;
            }
            if (!string.IsNullOrEmpty(target.PackageName))
                plan.AddedManifestPackages[target.PackageName] = targetVersionSpec.Trim();

            CollectSaveKeys(catalog, target, plan.PreservedSaveKeys);
            if (plan.PreservedSaveKeys.Count > 0)
                plan.Warnings.Add($"Verify ISaveSchemaMigration coverage for [{string.Join(", ", plan.PreservedSaveKeys)}] when upgrading '{moduleId}'.");

            plan.FinalizePreviewToken();
            return plan;
        }

        private static void CheckPlatformCompatibility(CatalogModuleEntry mod, List<string> targetPlatforms, ModuleMutationPlan plan)
        {
            if (targetPlatforms == null || targetPlatforms.Count == 0 || string.IsNullOrWhiteSpace(mod.Platforms)) return;
            var p = mod.Platforms;
            if (p.IndexOf("All", StringComparison.OrdinalIgnoreCase) >= 0) return;

            var requiresNativeOnly = p.IndexOf("NativeApp", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                     p.IndexOf("MiniGame", StringComparison.OrdinalIgnoreCase) < 0;
            if (requiresNativeOnly && targetPlatforms.Any(tp => tp.IndexOf("MiniGame", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                plan.Warnings.Add($"Module '{mod.Id}' declares Platforms={p} which does not cover MiniGame targets in game-platforms.json.");
            }
        }

        private static void CheckReverseDependents(ModuleCatalogSnapshot catalog, CatalogModuleEntry target, ModuleMutationPlan plan)
        {
            var providedByTarget = new HashSet<string>(target.Provides.Select(ModuleCatalogDiscovery.ShortTypeName), StringComparer.Ordinal);
            if (providedByTarget.Count == 0) return;

            foreach (var other in catalog.Modules)
            {
                if (string.Equals(other.Id, target.Id, StringComparison.Ordinal) || other.State != "Registered")
                    continue;
                foreach (var req in other.Requires.Select(ModuleCatalogDiscovery.ShortTypeName))
                {
                    if (!providedByTarget.Contains(req)) continue;

                    var altMod = catalog.Modules.Any(m =>
                        !string.Equals(m.Id, target.Id, StringComparison.Ordinal) &&
                        m.State == "Registered" &&
                        m.Provides.Any(p => string.Equals(ModuleCatalogDiscovery.ShortTypeName(p), req, StringComparison.Ordinal)));
                    var altProv = catalog.Providers.Any(p =>
                        string.Equals(p.ContractName, req, StringComparison.Ordinal) &&
                        catalog.BootstrapAssemblyRefs.Contains(p.AssemblyName));

                    if (!altMod && !altProv)
                        plan.Blockers.Add($"Active module '{other.Id}' requires capability '{req}' exclusively provided by '{target.Id}'.");
                }
            }
        }

        private static void CollectSaveKeys(ModuleCatalogSnapshot catalog, CatalogModuleEntry target, List<string> dest)
        {
            foreach (var sv in target.SaveSchemas)
                AddUnique(dest, sv.SaveKey);
            if (catalog.LockedSaveKeysByModule.TryGetValue(target.Id, out var locked))
                foreach (var k in locked)
                    AddUnique(dest, k);
        }

        private static void PullTransitiveProviderRequires(ModuleCatalogSnapshot catalog, CatalogProviderEntry rootProvider, ModuleMutationPlan plan)
        {
            var seenCaps = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<CatalogProviderEntry>();
            queue.Enqueue(rootProvider);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur.Requires == null) continue;
                foreach (var reqCap in cur.Requires.Select(ModuleCatalogDiscovery.ShortTypeName))
                {
                    if (!seenCaps.Add(reqCap)) continue;
                    var candidates = catalog.Providers.Where(p => string.Equals(p.ContractName, reqCap, StringComparison.Ordinal)).ToList();
                    if (candidates.Count == 1)
                    {
                        var nextProv = candidates[0];
                        if (!string.IsNullOrEmpty(nextProv.AssemblyName) && !catalog.BootstrapAssemblyRefs.Contains(nextProv.AssemblyName))
                            AddUnique(plan.AddedAssemblyRefs, nextProv.AssemblyName);
                        queue.Enqueue(nextProv);
                    }
                    else if (candidates.Count == 0 && !catalog.Modules.Any(m => m.Provides.Any(p => string.Equals(ModuleCatalogDiscovery.ShortTypeName(p), reqCap, StringComparison.Ordinal))))
                    {
                        plan.Blockers.Add($"Provider '{cur.ProviderId}' requires capability '{reqCap}' with no discovered provider or module supplier.");
                    }
                }
            }
        }

        private static void AddUnique(List<string> list, string val)
        {
            if (!string.IsNullOrEmpty(val) && !list.Contains(val))
                list.Add(val);
        }
    }
}
