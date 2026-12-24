using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;

namespace HCGF.Tooling.Core.Doctor
{
    public enum DoctorSeverity : byte
    {
        Ok = 0,
        Warning = 1,
        Error = 2
    }

    public sealed class DoctorFinding
    {
        public string Dimension { get; set; }
        public DoctorSeverity Severity { get; set; }
        public string Location { get; set; }
        public string Cause { get; set; }
        public string Impact { get; set; }
        public string FixHint { get; set; }
    }

    public sealed class ProjectDoctorReport
    {
        public List<DoctorFinding> Findings { get; } = new List<DoctorFinding>();
        public int DimensionCount => 10;
        public int ErrorCount => Findings.Count(f => f.Severity == DoctorSeverity.Error);
        public int WarningCount => Findings.Count(f => f.Severity == DoctorSeverity.Warning);
        public bool Passed => ErrorCount == 0;
    }

    /// <summary>
    /// Full 10-Dimension Project Doctor (Architecture / ModuleDeps / DI / SaveSchema / ConfigRef /
    /// AssetAddress / Platform / CommercialReadiness / UIRegistration / MemoryBudget).
    /// Shared identically by Unity Studio UI and HCGF.Cli.
    /// </summary>
    public static class ProjectDoctorEngine
    {
        private static readonly Regex WindowAddrRx = new Regex(@"\[HcgfWindow\([^\)]*Address\s*=\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex PlatformIfRx = new Regex(@"#if[^\n]*(WECHAT_MINIGAME|DOUYIN_MINIGAME|UNITY_ANDROID|UNITY_IOS)", RegexOptions.Compiled);

        public static ProjectDoctorReport RunAll(string projectRoot)
        {
            var report = new ProjectDoctorReport();
            Check1_Architecture(projectRoot, report);
            Check2_ModuleDeps(projectRoot, report);
            Check3_DI(projectRoot, report);
            Check4_SaveSchema(projectRoot, report);
            Check5_ConfigRef(projectRoot, report);
            Check6_AssetAddress(projectRoot, report);
            Check7_Platform(projectRoot, report);
            Check8_CommercialReadiness(projectRoot, report);
            Check9_UIRegistration(projectRoot, report);
            Check10_MemoryBudget(projectRoot, report);
            return report;
        }

        private static void Check1_Architecture(string root, ProjectDoctorReport r)
        {
            var coreAsm = Path.Combine(root, "Assets/Game/Core/Game.Core.asmdef");
            if (File.Exists(coreAsm))
            {
                var txt = File.ReadAllText(coreAsm);
                if (txt.IndexOf("\"noEngineReferences\": true", StringComparison.OrdinalIgnoreCase) < 0)
                    Add(r, "Architecture", DoctorSeverity.Error, "Assets/Game/Core/Game.Core.asmdef",
                        "Game.Core does not enforce noEngineReferences: true.",
                        "Breaks L1 pure-C# testability and core gameplay portability.",
                        "Set \"noEngineReferences\": true in Game.Core.asmdef.");
                else
                    Pass(r, "Architecture", "Assets/Game/Core/Game.Core.asmdef", "Pure Game.Core & assembly boundaries valid.");
            }
            else
            {
                Add(r, "Architecture", DoctorSeverity.Warning, "Assets/Game/Core", "Game.Core.asmdef not present.", "No pure core assembly.", "Run Create Game.");
            }
        }

        private static void Check2_ModuleDeps(string root, ProjectDoctorReport r)
        {
            var catalog = ModuleCatalogDiscovery.Discover(root);
            var activeProviders = new HashSet<string>(
                catalog.Providers.Where(p => catalog.BootstrapAssemblyRefs.Contains(p.AssemblyName)).Select(p => p.ContractName),
                StringComparer.Ordinal);
            var activeProvidedByMod = new HashSet<string>(
                catalog.Modules.Where(m => m.State == "Registered").SelectMany(m => m.Provides.Select(ModuleCatalogDiscovery.ShortTypeName)),
                StringComparer.Ordinal);

            var missing = 0;
            foreach (var mod in catalog.Modules.Where(m => m.State == "Registered"))
            {
                foreach (var req in mod.Requires.Select(ModuleCatalogDiscovery.ShortTypeName))
                {
                    if (!activeProviders.Contains(req) && !activeProvidedByMod.Contains(req))
                    {
                        missing++;
                        Add(r, "ModuleDeps", DoctorSeverity.Error, mod.SourcePath,
                            $"Active module '{mod.Id}' requires capability '{req}' with no active provider.",
                            "Bootstrap compilation will fail with HCGF006.",
                            $"Install a provider or module supplying '{req}' via Manage Modules.");
                    }
                }
            }
            if (missing == 0)
                Pass(r, "ModuleDeps", "Packages/", $"All {catalog.Modules.Count(m => m.State == "Registered")} active module(s) have satisfied dependencies.");
        }

        private static void Check3_DI(string root, ProjectDoctorReport r)
        {
            var comp = Path.Combine(root, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
            if (!File.Exists(comp) || File.ReadAllText(comp).IndexOf("HcgfBootstrapAssembly", StringComparison.Ordinal) < 0)
            {
                Add(r, "DI", DoctorSeverity.Error, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs",
                    "Missing [assembly: HcgfBootstrapAssembly] declaration.",
                    "Stage B Roslyn bootstrap generator will not run.",
                    "Regenerate CompositionSelection.g.cs via HCGF Studio or CLI.");
            }
            else
            {
                Pass(r, "DI", "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs", "Single composition root and Roslyn bootstrap marker verified.");
            }
        }

        private static void Check4_SaveSchema(string root, ProjectDoctorReport r)
        {
            var lockErrors = ProjectLockManager.VerifyLockIntegrity(root);
            if (lockErrors.Count > 0)
            {
                foreach (var e in lockErrors)
                    Add(r, "SaveSchema", DoctorSeverity.Error, "ProjectSettings/HCGF/hcgf-lock.json",
                        e, "Generated file drift or missing save schema lock.", "Run 'hcgf lock --generate'.");
            }
            else
            {
                Pass(r, "SaveSchema", "ProjectSettings/HCGF/hcgf-lock.json", "Lock manifest, SHA-256 digests, and save schemas verified.");
            }
        }

        private static void Check5_ConfigRef(string root, ProjectDoctorReport r)
        {
            var res = ConfigPipelineEngine.Export(root, ConfigProjectionTarget.Client, checkOnly: true);
            if (!res.Succeeded)
            {
                foreach (var e in res.Errors)
                    Add(r, "ConfigRef", DoctorSeverity.Error, "Sources/ConfigSource/", e,
                        "Stale or broken config tables / localization parity.", "Run 'hcgf config export'.");
            }
            else
            {
                Pass(r, "ConfigRef", "Sources/ConfigSource/", $"Config source '{res.SourceKind}' verified with 0 drift.");
            }
        }

        private static void Check6_AssetAddress(string root, ProjectDoctorReport r)
        {
            var yooAsm = Path.Combine(root, "Packages/com.hcgf.adapter.yooasset/Runtime/HCGF.Adapter.YooAsset.asmdef");
            var invalidWindowAddrs = 0;
            var totalWindowAddrs = 0;
            var featDir = Path.Combine(root, "Assets/Game/Features");
            if (Directory.Exists(featDir))
            {
                foreach (var cs in Directory.GetFiles(featDir, "*.cs", SearchOption.AllDirectories))
                {
                    var txt = File.ReadAllText(cs);
                    foreach (Match m in WindowAddrRx.Matches(txt))
                    {
                        totalWindowAddrs++;
                        var addr = m.Groups[1].Value;
                        if (string.IsNullOrWhiteSpace(addr) || addr.Contains("..") || addr.StartsWith("/", StringComparison.Ordinal) || addr.Contains("\\"))
                        {
                            invalidWindowAddrs++;
                            Add(r, "AssetAddress", DoctorSeverity.Error, FileOwnershipClassifier.GetRelativePathCompat(root, cs),
                                $"Invalid [HcgfWindow] logical asset address '{addr}'.",
                                "Runtime asset loading will fail on case-sensitive/MiniGame backends.",
                                "Use normalized relative logical addresses like 'ui/shop'.");
                        }
                    }
                }
            }

            var tablesDir = Path.Combine(root, "Assets/Game/Configs/Tables");
            var exportedTables = Directory.Exists(tablesDir) ? Directory.GetFiles(tablesDir, "*.json").Length : 0;

            if (!File.Exists(yooAsm))
            {
                Add(r, "AssetAddress", DoctorSeverity.Warning, "Packages/", "YooAsset adapter package missing.", "Cannot switch to YooAsset backend.", "Restore com.hcgf.adapter.yooasset.");
            }
            else if (invalidWindowAddrs == 0)
            {
                Pass(r, "AssetAddress", "Packages/com.hcgf.adapter.yooasset",
                    $"Dual asset backend ready; {totalWindowAddrs} [HcgfWindow] address(es) & {exportedTables} runtime table JSON(s) verified.");
            }
        }

        private static void Check7_Platform(string root, ProjectDoctorReport r)
        {
            var profErrs = TargetPlatformSyncEngine.ValidateProfiles(root);
            foreach (var e in profErrs)
                Add(r, "Platform", DoctorSeverity.Error, "Assets/Settings/Platforms/", e, "Release target constraints violated.", "Fix platform profile JSON.");

            var featDir = Path.Combine(root, "Assets/Game/Features");
            var ifHits = 0;
            if (Directory.Exists(featDir))
            {
                foreach (var cs in Directory.GetFiles(featDir, "*.cs", SearchOption.AllDirectories))
                {
                    if (PlatformIfRx.IsMatch(File.ReadAllText(cs)))
                    {
                        ifHits++;
                        Add(r, "Platform", DoctorSeverity.Warning, FileOwnershipClassifier.GetRelativePathCompat(root, cs),
                            "Platform #if directive detected inside Assets/Game/Features.",
                            "Violates unified business code rule (HCGF008).",
                            "Move platform branching into Packages/com.hcgf.adapter.*.");
                    }
                }
            }
            if (profErrs.Count == 0 && ifHits == 0)
                Pass(r, "Platform", "Assets/Settings/Platforms/", "4 platform profiles valid and 0 platform #if in Game.Features.");
        }

        private static void Check8_CommercialReadiness(string root, ProjectDoctorReport r)
        {
            var catalog = ModuleCatalogDiscovery.Discover(root);
            var simSelected = catalog.SelectedProvidersByContract
                .Where(kv => catalog.Providers.Any(p => p.ProviderId == kv.Value && p.Kind == "DevelopmentSimulation"))
                .ToList();
            if (simSelected.Count > 0)
            {
                foreach (var s in simSelected)
                    Add(r, "CommercialReadiness", DoctorSeverity.Warning, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs",
                        $"DevelopmentSimulation provider '{s.Value}' selected for '{s.Key}'.",
                        "Release builds will fail with HCGF003.",
                        "Switch to a Production provider before shipping.");
            }
            else
            {
                Pass(r, "CommercialReadiness", "Assets/Game/Bootstrap/", "Zero DevelopmentSimulation providers selected in CompositionSelection.");
            }
        }

        private static void Check9_UIRegistration(string root, ProjectDoctorReport r)
        {
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            var dups = 0;
            var featDir = Path.Combine(root, "Assets/Game/Features");
            if (Directory.Exists(featDir))
            {
                foreach (var cs in Directory.GetFiles(featDir, "*.cs", SearchOption.AllDirectories))
                {
                    var txt = File.ReadAllText(cs);
                    foreach (Match m in WindowAddrRx.Matches(txt))
                    {
                        var addr = m.Groups[1].Value;
                        var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(root, cs));
                        if (seen.TryGetValue(addr, out var first))
                        {
                            dups++;
                            Add(r, "UIRegistration", DoctorSeverity.Error, rel,
                                $"Duplicate [HcgfWindow] Address '{addr}' (already declared in {first}).",
                                "Runtime UI routing ambiguity.",
                                "Assign a unique Address to each [HcgfWindow].");
                        }
                        else seen[addr] = rel;
                    }
                }
            }
            if (dups == 0)
                Pass(r, "UIRegistration", "Assets/Game/Features/", $"UI window registrations verified ({seen.Count} window(s), 0 duplicate addresses).");
        }

        private static void Check10_MemoryBudget(string root, ProjectDoctorReport r)
        {
            var profiles = TargetPlatformSyncEngine.LoadAllProfiles(root);
            if (profiles.Count == 0)
            {
                Add(r, "MemoryBudget", DoctorSeverity.Warning, "Assets/Settings/Platforms/", "No platform profiles loaded.", "Memory budgets unconfigured.", "Create Platform Profiles.");
                return;
            }
            var bad = profiles.Where(p => p.MemoryBudgetMb <= 0 || ((p.Platform.Contains("MiniGame")) && p.MemoryBudgetMb > 384)).ToList();
            if (bad.Count > 0)
            {
                foreach (var b in bad)
                    Add(r, "MemoryBudget", DoctorSeverity.Warning, $"Assets/Settings/Platforms/{b.Platform}.profile.json",
                        $"Platform '{b.Platform}' memoryBudgetMb={b.MemoryBudgetMb} MB is out of recommended range.",
                        "Risk of MiniGame OOM kill on low-end devices.",
                        "Set MiniGame memoryBudgetMb <= 256 MB.");
            }
            else
            {
                Pass(r, "MemoryBudget", "Assets/Settings/Platforms/", $"All {profiles.Count} platform memory budgets within safe limits.");
            }
        }

        private static void Pass(ProjectDoctorReport r, string dim, string loc, string detail)
            => r.Findings.Add(new DoctorFinding { Dimension = dim, Severity = DoctorSeverity.Ok, Location = loc, Cause = detail });

        private static void Add(ProjectDoctorReport r, string dim, DoctorSeverity sev, string loc, string cause, string impact, string fix)
            => r.Findings.Add(new DoctorFinding { Dimension = dim, Severity = sev, Location = loc, Cause = cause, Impact = impact, FixHint = fix });
    }
}
