using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace HCGF.Codegen
{
    /// <summary>
    /// Stage B Incremental Generator: runs only on assemblies marked [assembly: HcgfBootstrapAssembly].
    /// Features:
    /// - Unified capability resolution across both winning [HcgfProvider] bundles and active [HcgfModule] providers
    /// - Granular per-module Kahn topological sorting (Requires -> Provides) with HCGF013 cycle detection
    /// - Zero wasted manifest instantiation (only instantiates manifests with active providers/modules)
    /// - Emits HcgfGeneratedBootstrap.InstallAll, GetSelectedProviders, RegisteredModuleIds, and RegisteredWindows metadata
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class HcgfBootstrapGenerator : IIncrementalGenerator
    {
        private const string BootstrapAttr = "HCGF.Contracts.Modules.HcgfBootstrapAssemblyAttribute";
        private const string GeneratedManifestAttr = "HCGF.Contracts.Modules.HcgfGeneratedManifestAttribute";
        private const string ModuleDescAttr = "HCGF.Contracts.Modules.HcgfModuleDescriptorAttribute";
        private const string ProviderDescAttr = "HCGF.Contracts.Modules.HcgfProviderDescriptorAttribute";
        private const string SelectProviderAttr = "HCGF.Contracts.Modules.HcgfSelectProviderAttribute";
        private const string DeactivateModuleAttr = "HCGF.Contracts.Modules.HcgfDeactivateModuleAttribute";
        private const string CapabilityAttr = "HCGF.Contracts.Modules.HcgfCapabilityAttribute";

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterSourceOutput(context.CompilationProvider, static (spc, compilation) =>
            {
                if (!HasAssemblyAttribute(compilation.Assembly, BootstrapAttr))
                    return;

                ExecuteBootstrap(spc, compilation);
            });
        }

        private static void ExecuteBootstrap(SourceProductionContext spc, Compilation compilation)
        {
            var defines = new HashSet<string>(
                compilation.SyntaxTrees.FirstOrDefault()?.Options.PreprocessorSymbolNames ?? Enumerable.Empty<string>(),
                StringComparer.Ordinal);

            var activePlatformMask = ComputeActivePlatformMask(defines, out var platformName, out var isReleaseBuild);

            var manifests = new List<INamedTypeSymbol>();
            var visited = new HashSet<string>(StringComparer.Ordinal);

            void CollectManifest(IAssemblySymbol asm)
            {
                if (asm == null || !visited.Add(asm.Name))
                    return;
                foreach (var attr in asm.GetAttributes())
                {
                    if (attr.AttributeClass?.ToDisplayString() == GeneratedManifestAttr &&
                        attr.ConstructorArguments.Length == 1 &&
                        attr.ConstructorArguments[0].Value is INamedTypeSymbol manifestType)
                    {
                        manifests.Add(manifestType);
                    }
                }
            }

            CollectManifest(compilation.Assembly);
            foreach (var referenced in compilation.SourceModule.ReferencedAssemblySymbols)
                CollectManifest(referenced);

            var modules = new List<ModuleInfo>();
            var providers = new List<ProviderInfo>();
            var windowManifests = new List<string>();
            var autoWiredManifests = new List<string>();

            foreach (var manifest in manifests)
            {
                var manifestFullName = manifest.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (manifest.GetMembers("Windows").Length > 0)
                    windowManifests.Add(manifestFullName);
                if (manifest.GetMembers("RegisterAutoWired").Length > 0)
                    autoWiredManifests.Add(manifestFullName);

                foreach (var attr in manifest.GetAttributes())
                {
                    var name = attr.AttributeClass?.ToDisplayString();
                    if (name == ModuleDescAttr && attr.ConstructorArguments.Length >= 4)
                    {
                        var id = attr.ConstructorArguments[0].Value as string ?? string.Empty;
                        var order = Convert.ToInt32(attr.ConstructorArguments[1].Value);
                        var platforms = Convert.ToInt32(attr.ConstructorArguments[2].Value);
                        var reqs = ExtractTypeList(attr.ConstructorArguments[3]);
                        var provs = attr.ConstructorArguments.Length >= 5
                            ? ExtractTypeList(attr.ConstructorArguments[4])
                            : new List<INamedTypeSymbol>();

                        if ((platforms & activePlatformMask) != 0)
                            modules.Add(new ModuleInfo(id, order, manifestFullName, reqs, provs));
                    }
                    else if (name == ProviderDescAttr && attr.ConstructorArguments.Length >= 5)
                    {
                        var contract = attr.ConstructorArguments[0].Value as INamedTypeSymbol;
                        var id = attr.ConstructorArguments[1].Value as string ?? string.Empty;
                        var kind = Convert.ToInt32(attr.ConstructorArguments[2].Value);
                        var platforms = Convert.ToInt32(attr.ConstructorArguments[3].Value);
                        var order = Convert.ToInt32(attr.ConstructorArguments[4].Value);
                        var reqs = attr.ConstructorArguments.Length >= 6
                            ? ExtractTypeList(attr.ConstructorArguments[5])
                            : new List<INamedTypeSymbol>();
                        if (contract != null)
                            providers.Add(new ProviderInfo(contract, id, kind, platforms, order, manifestFullName, reqs));
                    }
                }
            }

            var selections = new Dictionary<string, List<(string ProviderId, int Priority)>>(StringComparer.Ordinal);
            var deactivatedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var attr in compilation.Assembly.GetAttributes())
            {
                var attrName = attr.AttributeClass?.ToDisplayString();
                if (attrName == SelectProviderAttr &&
                    attr.ConstructorArguments.Length >= 2 &&
                    attr.ConstructorArguments[0].Value is INamedTypeSymbol contract &&
                    attr.ConstructorArguments[1].Value is string providerId)
                {
                    var priority = attr.ConstructorArguments.Length >= 3 ? Convert.ToInt32(attr.ConstructorArguments[2].Value) : 0;
                    var key = contract.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (!selections.TryGetValue(key, out var list))
                    {
                        list = new List<(string, int)>();
                        selections[key] = list;
                    }
                    list.Add((providerId, priority));
                }
                else if (attrName == DeactivateModuleAttr &&
                    attr.ConstructorArguments.Length >= 1 &&
                    attr.ConstructorArguments[0].Value is string deactId &&
                    !string.IsNullOrWhiteSpace(deactId))
                {
                    deactivatedIds.Add(deactId);
                }
            }

            // Safely deactivate requested modules (and any providers matching deactivated IDs) before capability resolution
            var activeModules = new List<ModuleInfo>(modules.Count);
            var activeDeactivated = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in modules)
            {
                if (deactivatedIds.Contains(m.Id))
                    activeDeactivated.Add(m.Id);
                else
                    activeModules.Add(m);
            }
            modules = activeModules;
            if (deactivatedIds.Count > 0)
                providers = providers.Where(p => !deactivatedIds.Contains(p.Id)).ToList();

            var providersByContract = providers
                .GroupBy(p => p.Contract.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

            var winningProviders = new List<ProviderInfo>();
            var satisfiedCapabilities = new HashSet<string>(StringComparer.Ordinal);

            // 1. Validate explicit selections (HCGF005)
            foreach (var kv in selections)
            {
                var contractKey = kv.Key;
                providersByContract.TryGetValue(contractKey, out var candidates);
                foreach (var sel in kv.Value)
                {
                    var match = candidates?.FirstOrDefault(p => p.Id == sel.ProviderId && (p.Platforms & activePlatformMask) != 0);
                    if (match == null)
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.InvalidProviderSelection,
                            Location.None,
                            sel.ProviderId,
                            contractKey,
                            platformName));
                    }
                }
            }

            // 2. Resolve every discovered provider contract (Single vs Multiple + HCGF003/HCGF004)
            foreach (var kv in providersByContract.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var contractKey = kv.Key;
                var contractSym = kv.Value[0].Contract;
                var isMultiple = IsMultipleCardinality(contractSym);
                var eligible = kv.Value
                    .Where(p => (p.Platforms & activePlatformMask) != 0)
                    .OrderBy(p => p.Order)
                    .ThenBy(p => p.Id, StringComparer.Ordinal)
                    .ToList();
                if (eligible.Count == 0)
                    continue;

                selections.TryGetValue(contractKey, out var explicitList);

                if (isMultiple)
                {
                    var chosen = explicitList != null && explicitList.Count > 0
                        ? explicitList.OrderBy(s => s.Priority)
                            .Select(s => eligible.FirstOrDefault(p => p.Id == s.ProviderId))
                            .Where(p => p != null)
                            .ToList()
                        : eligible;

                    foreach (var p in chosen)
                    {
                        CheckReleaseSimulation(spc, isReleaseBuild, contractSym, p);
                        winningProviders.Add(p);
                    }
                    if (chosen.Count > 0)
                        satisfiedCapabilities.Add(contractKey);
                }
                else
                {
                    ProviderInfo winner = null;
                    if (explicitList != null && explicitList.Count > 0)
                    {
                        var ordered = explicitList.OrderBy(s => s.Priority).ToList();
                        var bestPrio = ordered[0].Priority;
                        var tiedDistinct = ordered
                            .Where(s => s.Priority == bestPrio)
                            .Select(s => s.ProviderId)
                            .Distinct(StringComparer.Ordinal)
                            .ToList();
                        if (tiedDistinct.Count > 1)
                        {
                            spc.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.AmbiguousSingleProvider,
                                Location.None,
                                contractSym.ToDisplayString(),
                                string.Join(", ", tiedDistinct),
                                platformName));
                        }
                        else
                        {
                            winner = eligible.FirstOrDefault(p => p.Id == ordered[0].ProviderId);
                        }
                    }
                    else if (eligible.Count == 1)
                    {
                        winner = eligible[0];
                    }
                    else
                    {
                        var ids = string.Join(", ", eligible.Select(p => p.Id));
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.AmbiguousSingleProvider,
                            Location.None,
                            contractSym.ToDisplayString(),
                            ids,
                            platformName));
                    }

                    if (winner != null)
                    {
                        CheckReleaseSimulation(spc, isReleaseBuild, contractSym, winner);
                        winningProviders.Add(winner);
                        satisfiedCapabilities.Add(contractKey);
                    }
                }
            }

            // 3. Collect capabilities supplied by active modules (unified Provider + Module capability graph)
            var moduleProvidersByCapability = new Dictionary<string, List<ModuleInfo>>(StringComparer.Ordinal);
            foreach (var m in modules)
            {
                foreach (var cap in m.ProvidedCapabilities)
                {
                    var key = cap.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    satisfiedCapabilities.Add(key);
                    if (!moduleProvidersByCapability.TryGetValue(key, out var list))
                    {
                        list = new List<ModuleInfo>();
                        moduleProvidersByCapability[key] = list;
                    }
                    list.Add(m);
                }
            }

            // 4. Verify required capabilities for both active modules AND winning providers (HCGF006)
            foreach (var m in modules)
            {
                foreach (var req in m.RequiredCapabilities)
                {
                    var reqKey = req.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (!satisfiedCapabilities.Contains(reqKey))
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.MissingRequiredCapability,
                            Location.None,
                            m.Id,
                            req.ToDisplayString(),
                            platformName));
                    }
                }
            }

            foreach (var p in winningProviders)
            {
                foreach (var req in p.RequiredCapabilities)
                {
                    var reqKey = req.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (!satisfiedCapabilities.Contains(reqKey))
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.MissingRequiredCapability,
                            Location.None,
                            p.Id,
                            req.ToDisplayString(),
                            platformName));
                    }
                }
            }

            // 5. Granular module-level Kahn topological sort (Requires -> Provides) with HCGF013 cycle detection
            var sortedModules = TopologicalSortModules(spc, modules, moduleProvidersByCapability);

            EmitBootstrapClass(spc, winningProviders, sortedModules, activeDeactivated, windowManifests, autoWiredManifests);
        }

        private static List<ModuleInfo> TopologicalSortModules(
            SourceProductionContext spc,
            List<ModuleInfo> modules,
            Dictionary<string, List<ModuleInfo>> providersByCap)
        {
            var count = modules.Count;
            if (count <= 1)
                return modules.OrderBy(m => m.Order).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();

            var indexByModule = new Dictionary<ModuleInfo, int>();
            for (var i = 0; i < count; i++) indexByModule[modules[i]] = i;

            var indegree = new int[count];
            var edges = new List<int>[count];
            for (var i = 0; i < count; i++) edges[i] = new List<int>();

            for (var i = 0; i < count; i++)
            {
                var consumer = modules[i];
                var seenDeps = new HashSet<int>();
                foreach (var req in consumer.RequiredCapabilities)
                {
                    var key = req.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (!providersByCap.TryGetValue(key, out var suppliers)) continue;
                    foreach (var supplier in suppliers)
                    {
                        var depIdx = indexByModule[supplier];
                        if (depIdx == i) continue; // Ignore self-satisfied capability
                        if (seenDeps.Add(depIdx))
                        {
                            edges[depIdx].Add(i);
                            indegree[i]++;
                        }
                    }
                }
            }

            var ready = new List<int>();
            for (var i = 0; i < count; i++)
                if (indegree[i] == 0) ready.Add(i);

            var sorted = new List<ModuleInfo>(count);
            while (ready.Count > 0)
            {
                // Deterministic priority: smallest Order, then ordinal Id
                ready.Sort((a, b) =>
                {
                    var c = modules[a].Order.CompareTo(modules[b].Order);
                    return c != 0 ? c : string.Compare(modules[a].Id, modules[b].Id, StringComparison.Ordinal);
                });

                var cur = ready[0];
                ready.RemoveAt(0);
                sorted.Add(modules[cur]);

                foreach (var next in edges[cur])
                {
                    indegree[next]--;
                    if (indegree[next] == 0)
                        ready.Add(next);
                }
            }

            if (sorted.Count < count)
            {
                var cycleIds = new List<string>();
                for (var i = 0; i < count; i++)
                    if (indegree[i] > 0) cycleIds.Add(modules[i].Id);
                cycleIds.Sort(StringComparer.Ordinal);
                spc.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.CircularModuleDependency,
                    Location.None,
                    string.Join(" -> ", cycleIds)));

                // Append remaining in deterministic order so source generation still compiles cleanly
                foreach (var m in modules.Where(x => !sorted.Contains(x)).OrderBy(m => m.Order).ThenBy(m => m.Id, StringComparer.Ordinal))
                    sorted.Add(m);
            }

            return sorted;
        }

        private static void CheckReleaseSimulation(SourceProductionContext spc, bool isReleaseBuild, INamedTypeSymbol contract, ProviderInfo provider)
        {
            if (isReleaseBuild && provider.Kind == 1)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.SimulationProviderInReleaseBuild,
                    Location.None,
                    contract.ToDisplayString(),
                    provider.Id));
            }
        }

        private static void EmitBootstrapClass(
            SourceProductionContext spc,
            List<ProviderInfo> winningProviders,
            List<ModuleInfo> sortedModules,
            SortedSet<string> deactivatedModules,
            List<string> windowManifests,
            List<string> autoWiredManifests)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("// <auto-generated />");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using HCGF.Contracts.Modules;");
            sb.AppendLine();
            sb.AppendLine("namespace HCGF.Generated");
            sb.AppendLine("{");
            sb.AppendLine("    public static class HcgfGeneratedBootstrap");
            sb.AppendLine("    {");

            sb.AppendLine("        public static readonly string[] RegisteredModuleIds = new string[]");
            sb.AppendLine("        {");
            foreach (var m in sortedModules)
                sb.AppendLine($"            \"{Escape(m.Id)}\",");
            sb.AppendLine("        };");
            sb.AppendLine();

            sb.AppendLine("        public static readonly string[] DeactivatedModuleIds = new string[]");
            sb.AppendLine("        {");
            foreach (var id in deactivatedModules)
                sb.AppendLine($"            \"{Escape(id)}\",");
            sb.AppendLine("        };");
            sb.AppendLine();

            sb.AppendLine("        public static readonly (Type Capability, string ModuleId)[] ProvidedCapabilities = new (Type, string)[]");
            sb.AppendLine("        {");
            foreach (var m in sortedModules)
            {
                foreach (var cap in m.ProvidedCapabilities)
                    sb.AppendLine($"            (typeof({cap.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}), \"{Escape(m.Id)}\"),");
            }
            sb.AppendLine("        };");
            sb.AppendLine();

            // Materialize diagnostics only on request. No runtime discovery or new installer references.
            sb.AppendLine("        public static (string Contract, string Id, ProviderKind Kind)[] GetSelectedProviders()");
            sb.AppendLine("        {");
            sb.AppendLine("            return new (string, string, ProviderKind)[]");
            sb.AppendLine("            {");
            foreach (var p in winningProviders)
                sb.AppendLine($"                (\"{Escape(p.Contract.ToDisplayString())}\", \"{Escape(p.Id)}\", (ProviderKind){p.Kind}),");
            sb.AppendLine("            };");
            sb.AppendLine("        }");
            sb.AppendLine();

            sb.AppendLine("        public static IReadOnlyList<RegisteredWindowDescriptor> GetRegisteredWindows()");
            sb.AppendLine("        {");
            sb.AppendLine("            var list = new List<RegisteredWindowDescriptor>();");
            foreach (var wm in windowManifests.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal))
                sb.AppendLine($"            list.AddRange({wm}.Windows);");
            sb.AppendLine("            return list;");
            sb.AppendLine("        }");
            sb.AppendLine();

            sb.AppendLine("        public static void InstallAll(IServiceRegistrar registrar, IModuleInstallContext context)");
            sb.AppendLine("        {");
            sb.AppendLine("            // 1. Direct static calls to ONLY winning Provider Bundles (true IL2CPP stripping of unselected providers)");
            foreach (var p in winningProviders)
            {
                var method = "InstallProvider_" + HcgfAssemblyManifestGenerator.SanitizeIdentifier(p.Id);
                sb.AppendLine($"            {p.ManifestType}.{method}(registrar, context);");
            }

            sb.AppendLine();
            sb.AppendLine("            // 2. Direct static calls to ONLY active Modules in Kahn topological order (true IL2CPP stripping of deactivated modules)");
            foreach (var m in sortedModules)
            {
                var method = "InstallModule_" + HcgfAssemblyManifestGenerator.SanitizeIdentifier(m.Id);
                sb.AppendLine($"            {m.ManifestType}.{method}(registrar, context);");
            }

            if (windowManifests.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("            // 3. Auto-register discovered [HcgfWindow] descriptors for UIService (factory avoids VContainer 1.17 duplicate instance conflict)");
                sb.AppendLine("            registrar.RegisterFactory<IReadOnlyList<RegisteredWindowDescriptor>>(_ => GetRegisteredWindows(), true);");
            }

            var orderedAutoWired = autoWiredManifests.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (orderedAutoWired.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("            // 4. Auto-wire discovered [HcgfSave], [HcgfFeature], and [HcgfWindow] factories (zero manual Bootstrap wiring)");
                foreach (var aw in orderedAutoWired)
                    sb.AppendLine($"            {aw}.RegisterAutoWired(registrar);");
            }

            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");

            spc.AddSource("HcgfGeneratedBootstrap.g.cs", sb.ToString());
        }

        private static List<INamedTypeSymbol> ExtractTypeList(TypedConstant tc)
        {
            var list = new List<INamedTypeSymbol>();
            if (tc.Kind == TypedConstantKind.Array)
            {
                foreach (var item in tc.Values)
                    if (item.Value is INamedTypeSymbol sym)
                        list.Add(sym);
            }
            return list;
        }

        private static bool HasAssemblyAttribute(IAssemblySymbol asm, string fullName)
        {
            foreach (var attr in asm.GetAttributes())
                if (attr.AttributeClass?.ToDisplayString() == fullName)
                    return true;
            return false;
        }

        private static bool IsMultipleCardinality(INamedTypeSymbol contract)
        {
            foreach (var attr in contract.GetAttributes())
            {
                if (attr.AttributeClass?.ToDisplayString() == CapabilityAttr &&
                    attr.ConstructorArguments.Length == 1 &&
                    Convert.ToInt32(attr.ConstructorArguments[0].Value) == 1)
                {
                    return true;
                }
            }
            return false;
        }

        private static int ComputeActivePlatformMask(HashSet<string> defines, out string name, out bool isReleaseBuild)
        {
            var isEditor = defines.Contains("UNITY_EDITOR");
            var isDev = defines.Contains("DEVELOPMENT_BUILD");
            isReleaseBuild = !isEditor && !isDev;

            var devBit = isDev ? (1 << 1) : 0;
            if (isEditor) { name = "Editor"; return (1 << 0) | devBit; }
            if (defines.Contains("WECHAT_MINIGAME")) { name = "WeChatMiniGame"; return (1 << 4) | devBit; }
            if (defines.Contains("DOUYIN_MINIGAME")) { name = "DouyinMiniGame"; return (1 << 5) | devBit; }
            if (defines.Contains("UNITY_ANDROID")) { name = "Android"; return (1 << 2) | devBit; }
            if (defines.Contains("UNITY_IOS")) { name = "Ios"; return (1 << 3) | devBit; }
            if (isDev) { name = "DevelopmentBuild"; return 1 << 1; }
            name = "Android";
            return 1 << 2;
        }

        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

        private sealed class ModuleInfo
        {
            public string Id { get; }
            public int Order { get; }
            public string ManifestType { get; }
            public List<INamedTypeSymbol> RequiredCapabilities { get; }
            public List<INamedTypeSymbol> ProvidedCapabilities { get; }

            public ModuleInfo(string id, int order, string manifestType, List<INamedTypeSymbol> reqs, List<INamedTypeSymbol> provs)
            {
                Id = id;
                Order = order;
                ManifestType = manifestType;
                RequiredCapabilities = reqs;
                ProvidedCapabilities = provs;
            }
        }

        private sealed class ProviderInfo
        {
            public INamedTypeSymbol Contract { get; }
            public string Id { get; }
            public int Kind { get; }
            public int Platforms { get; }
            public int Order { get; }
            public string ManifestType { get; }
            public List<INamedTypeSymbol> RequiredCapabilities { get; }

            public ProviderInfo(INamedTypeSymbol contract, string id, int kind, int platforms, int order, string manifestType, List<INamedTypeSymbol> reqs = null)
            {
                Contract = contract;
                Id = id;
                Kind = kind;
                Platforms = platforms;
                Order = order;
                ManifestType = manifestType;
                RequiredCapabilities = reqs ?? new List<INamedTypeSymbol>();
            }
        }
    }
}
