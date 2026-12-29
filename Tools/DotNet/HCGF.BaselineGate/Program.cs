using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HCGF.BaselineGate
{
    internal sealed class GuidSnapshot
    {
        public string FrozenAtUtc { get; set; }
        public int Count { get; set; }
        public SortedDictionary<string, string> GuidsByPath { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);
    }

    internal sealed class ApiSurfaceSnapshot
    {
        public string FrozenAtUtc { get; set; }
        public SortedDictionary<string, List<string>> Assemblies { get; set; } = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Zero-waiver HCGF Ultra Architecture, Baseline & Anti-Drift Gate (100% offline, zero NuGet).
    /// Enforces:
    ///   1. v2 8-package UPM topology & zero heavy optional deps in com.hcgf.framework/package.json.
    ///   2. Pure assembly boundaries (Kernel 0 refs, Contracts zero Unity/VContainer, Game.Core pure,
    ///      Game.Features contract whitelist, all optional Modules & Kits autoReferenced:false, 0 kit-to-kit coupling).
    ///   3. Anti-Stub & Anti-Bypass discipline (0 OnGUI/manual new in Features, 0 Production throw NotSupportedException,
    ///      0 disconnected fault-simulator JSON files).
    ///   4. Meta GUID uniqueness + freeze drift check (once Docs/baselines/meta-guids-v1.json exists).
    ///   5. Public API surface compatibility check (when --api-dir is supplied or frozen baseline exists).
    ///   6. Docs/RTM_IDEAL_FRAMEWORK.md structural validity & live scorecard.
    /// </summary>
    internal static class Program
    {
        private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../.."));
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static readonly string[] ExpectedPackages =
        {
            "com.hcgf.framework",
            "com.hcgf.monetization",
            "com.hcgf.online",
            "com.hcgf.algorithms",
            "com.hcgf.adapter.native",
            "com.hcgf.adapter.wechat",
            "com.hcgf.adapter.douyin",
            "com.hcgf.adapter.yooasset"
        };

        private static readonly string[] ForbiddenCorePackageDeps =
        {
            "com.tuyoogame.yooasset",
            "com.cysharp.r3",
            "com.kyrylokuzyk.primetween",
            "com.unity.nuget.newtonsoft-json"
        };

        private static readonly string[] AllowedFeaturesRefs =
        {
            "Game.Core",
            "HCGF.Kernel",
            "HCGF.Contracts",
            "HCGF.UI",
            "R3",
            "R3.Unity",
            "UniTask",
            "Unity.TextMeshPro",
            "UnityEngine.UI"
        };

        private static readonly string[] RequiredCoreAssemblies =
        {
            "HCGF.Kernel",
            "HCGF.Contracts",
            "HCGF.Runtime"
        };

        private static int Main(string[] args)
        {
            var freeze = args.Any(a => string.Equals(a, "--freeze", StringComparison.OrdinalIgnoreCase));
            var freezeApiOnly = args.Any(a => string.Equals(a, "--freeze-api", StringComparison.OrdinalIgnoreCase));
            string apiDir = null;
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--api-dir", StringComparison.OrdinalIgnoreCase))
                    apiDir = args[i + 1];
            }

            var baselinesDir = Path.Combine(RepoRoot, "Docs", "baselines");
            Directory.CreateDirectory(baselinesDir);

            var guidBaselinePath = Path.Combine(baselinesDir, "meta-guids-v1.json");
            var apiBaselinePath = Path.Combine(baselinesDir, "api-surface-v2.json");

            if (freezeApiOnly)
            {
                if (string.IsNullOrWhiteSpace(apiDir))
                {
                    Console.WriteLine("[FAIL] --freeze-api requires --api-dir <dir>.");
                    return 1;
                }
                FreezeApiBaseline(apiDir, apiBaselinePath);
                Console.WriteLine("[FREEZE] Updated Docs/baselines/api-surface-v2.json.");
                return 0;
            }

            if (freeze)
            {
                FreezeGuidBaseline(guidBaselinePath);
                if (!string.IsNullOrWhiteSpace(apiDir))
                    FreezeApiBaseline(apiDir, apiBaselinePath);
                Console.WriteLine("[FREEZE] Updated Docs/baselines snapshots.");
                return 0;
            }

            var errors = new List<string>();
            Console.WriteLine("=== HCGF Ultra Zero-Waiver Baseline & Anti-Drift Gate ===");

            CheckPackageTopology(errors);
            CheckAssemblyBoundaries(errors);
            CheckAntiStubAndBypass(errors);
            CheckInjectionRoots(errors);
            CheckMetaGuids(guidBaselinePath, errors);
            CheckPublicApiSurface(apiDir, apiBaselinePath, errors);
            CheckRtmIntegrity(errors);

            Console.WriteLine();
            if (errors.Count > 0)
            {
                Console.WriteLine($"FAILED with {errors.Count} gate violation(s):");
                foreach (var e in errors)
                    Console.WriteLine("  [FAIL] " + e);
                return 1;
            }

            Console.WriteLine("HCGF Ultra Baseline & Anti-Drift Gate: PASSED (0 violations, 0 waivers).");
            return 0;
        }

        private static void CheckPackageTopology(List<string> errors)
        {
            var packagesDir = Path.Combine(RepoRoot, "Packages");
            var found = 0;
            foreach (var pkg in ExpectedPackages)
            {
                var manifest = Path.Combine(packagesDir, pkg, "package.json");
                if (!File.Exists(manifest))
                    errors.Add($"Missing expected v2 UPM package manifest: Packages/{pkg}/package.json");
                else
                    found++;
            }

            var coreManifestPath = Path.Combine(packagesDir, "com.hcgf.framework", "package.json");
            if (File.Exists(coreManifestPath))
            {
                var text = File.ReadAllText(coreManifestPath);
                foreach (var forbidden in ForbiddenCorePackageDeps)
                {
                    if (text.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) >= 0)
                        errors.Add($"Packages/com.hcgf.framework/package.json must not hard-depend on optional package '{forbidden}'.");
                }
            }

            Console.WriteLine($"  [OK] v2 UPM package topology verified: {found}/{ExpectedPackages.Length} packages present.");
        }

        private static void CheckAssemblyBoundaries(List<string> errors)
        {
            var asmdefs = new List<string>();
            foreach (var sub in new[] { "Packages", "Assets" })
            {
                var root = Path.Combine(RepoRoot, sub);
                if (Directory.Exists(root))
                    asmdefs.AddRange(Directory.GetFiles(root, "*.asmdef", SearchOption.AllDirectories));
            }
            var samplesRoot = Path.Combine(RepoRoot, "Samples");
            if (Directory.Exists(samplesRoot))
            {
                foreach (var asmPath in Directory.GetFiles(samplesRoot, "*.asmdef", SearchOption.AllDirectories))
                {
                    var norm = asmPath.Replace('\\', '/');
                    if (norm.IndexOf("/Library/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase) >= 0)
                        asmdefs.Add(asmPath);
                }
            }

            var featuresRefCount = 0;
            var algoCount = 0;

            foreach (var path in asmdefs.OrderBy(p => p, StringComparer.Ordinal))
            {
                var rel = ToRepoRelative(path);
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                var name = root.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                var noEngine = root.TryGetProperty("noEngineReferences", out var neEl) && neEl.GetBoolean();
                var autoRef = !root.TryGetProperty("autoReferenced", out var arEl) || arEl.GetBoolean();
                var refs = root.TryGetProperty("references", out var rEl) && rEl.ValueKind == JsonValueKind.Array
                    ? rEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList()
                    : new List<string>();
                var defineConstraints = root.TryGetProperty("defineConstraints", out var dcEl) && dcEl.ValueKind == JsonValueKind.Array
                    ? dcEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList()
                    : new List<string>();

                if (name == "HCGF.Adapter.Douyin.Bridge" &&
                    (!refs.Contains("com.bytedance.ttsdk.ref", StringComparer.Ordinal) ||
                     !refs.Contains("TTLitJson", StringComparer.Ordinal)))
                    errors.Add($"{rel} must reference com.bytedance.ttsdk.ref and TTLitJson (TTSDK 6.9.4).");

                if (name == "HCGF.Adapter.WeChat.Bridge" && !refs.Contains("Wx", StringComparer.Ordinal))
                    errors.Add($"{rel} must reference Wx (WX-WASM-SDK-V2 Runtime/WxWasmSDKRuntime.asmdef).");

                if (name == "HCGF.Kernel")
                {
                    if (!noEngine || refs.Count != 0)
                        errors.Add($"HCGF.Kernel purity violated in {rel}: noEngineReferences={noEngine}, refs={refs.Count}.");
                }
                else if (name == "HCGF.Contracts")
                {
                    if (!noEngine || refs.Any(r => r.IndexOf("VContainer", StringComparison.OrdinalIgnoreCase) >= 0))
                        errors.Add($"HCGF.Contracts purity violated in {rel} (must be noEngineReferences:true and zero VContainer).");
                }
                else if (name == "Game.Core")
                {
                    if (!noEngine)
                        errors.Add($"Game.Core must keep noEngineReferences:true in {rel}.");
                }
                else if (name == "Game.Features")
                {
                    featuresRefCount = refs.Count;
                    var disallowed = refs.Where(r => !AllowedFeaturesRefs.Contains(r, StringComparer.Ordinal)).ToList();
                    if (disallowed.Count > 0)
                        errors.Add($"Game.Features ({rel}) references non-whitelisted assemblies: [{string.Join(", ", disallowed)}].");
                }

                // All optional packages and framework Modules/* MUST be autoReferenced: false
                var isOptional =
                    rel.StartsWith("Packages/com.hcgf.framework/Modules/", StringComparison.Ordinal) ||
                    rel.StartsWith("Packages/com.hcgf.monetization/", StringComparison.Ordinal) ||
                    rel.StartsWith("Packages/com.hcgf.online/", StringComparison.Ordinal) ||
                    rel.StartsWith("Packages/com.hcgf.algorithms/", StringComparison.Ordinal) ||
                    rel.StartsWith("Packages/com.hcgf.kits.", StringComparison.Ordinal) ||
                    rel.StartsWith("Packages/com.hcgf.adapter.", StringComparison.Ordinal);

                var isTest = rel.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isOptional && !isTest && autoRef && !RequiredCoreAssemblies.Contains(name, StringComparer.Ordinal))
                {
                    errors.Add($"Optional assembly '{name}' ({rel}) MUST set \"autoReferenced\": false.");
                }

                // Monetization sub-domain physical isolation: Ads, Purchases, Opportunities must NEVER cross-reference each other!
                if (rel.StartsWith("Packages/com.hcgf.monetization/", StringComparison.Ordinal) && !isTest)
                {
                    if (!noEngine)
                        errors.Add($"Monetization assembly '{name}' ({rel}) must set \"noEngineReferences\": true.");
                    if (name == "HCGF.Monetization.Ads" && (refs.Contains("HCGF.Monetization.Purchases") || refs.Contains("HCGF.Monetization.Opportunities")))
                        errors.Add($"HCGF.Monetization.Ads must not reference Purchases or Opportunities ({rel}).");
                    if (name == "HCGF.Monetization.Purchases" && (refs.Contains("HCGF.Monetization.Ads") || refs.Contains("HCGF.Monetization.Opportunities")))
                        errors.Add($"HCGF.Monetization.Purchases must not reference Ads or Opportunities ({rel}).");
                    if (name == "HCGF.Monetization.Opportunities" && (refs.Contains("HCGF.Monetization.Core") || refs.Contains("HCGF.Monetization.Ads") || refs.Contains("HCGF.Monetization.Purchases")))
                        errors.Add($"HCGF.Monetization.Opportunities must depend strictly on HCGF.Contracts ({rel}).");
                }

                if (rel.StartsWith("Packages/com.hcgf.online/", StringComparison.Ordinal) && !isTest)
                {
                    if (!noEngine)
                        errors.Add($"Online assembly '{name}' ({rel}) must set \"noEngineReferences\": true.");
                    if (refs.Any(r => r.StartsWith("HCGF.Monetization", StringComparison.Ordinal)))
                        errors.Add($"Online assembly '{name}' ({rel}) must not reference Monetization assemblies.");
                }

                // Every *.Simulation.asmdef MUST exclude Release builds via defineConstraints
                if (name.EndsWith(".Simulation", StringComparison.Ordinal) && !isTest)
                {
                    var hasDevConstraint = defineConstraints.Any(c =>
                        c.IndexOf("UNITY_EDITOR", StringComparison.Ordinal) >= 0 &&
                        c.IndexOf("DEVELOPMENT_BUILD", StringComparison.Ordinal) >= 0);
                    if (!hasDevConstraint)
                        errors.Add($"Simulation assembly '{name}' ({rel}) must restrict defineConstraints to 'UNITY_EDITOR || DEVELOPMENT_BUILD'.");
                }

                // com.hcgf.algorithms MUST be pure C# (noEngineReferences:true, zero VContainer, zero R3)
                if (rel.StartsWith("Packages/com.hcgf.algorithms/", StringComparison.Ordinal) && !isTest)
                {
                    algoCount++;
                    if (!noEngine)
                        errors.Add($"Algorithms assembly '{name}' ({rel}) must set \"noEngineReferences\": true.");
                    if (refs.Any(r => r.IndexOf("VContainer", StringComparison.OrdinalIgnoreCase) >= 0))
                        errors.Add($"Algorithms assembly '{name}' ({rel}) must not reference VContainer.");
                    if (refs.Any(r => r == "R3" || r.StartsWith("R3.", StringComparison.Ordinal)))
                        errors.Add($"Algorithms assembly '{name}' ({rel}) must not reference R3.");
                }
            }

            Console.WriteLine($"  [OK] Assembly boundaries audited: {asmdefs.Count} asmdef(s) (Game.Features refs={featuresRefCount}, algorithms={algoCount}).");
        }

        // Guard the concrete DI registration forms used by the framework and the starter.
        // IL2CPP can strip an otherwise unused constructor even when typeof(T) survives.
        private static void CheckInjectionRoots(List<string> errors)
        {
            var roots = ExpectedPackages.Select(p => Path.Combine(RepoRoot, "Packages", p))
                .Concat(new[] { "Assets/Game", "Samples/Verification/OrbitMergeFlagship/Assets/Game", "Tools/Templates/Features" }
                    .Select(p => Path.Combine(RepoRoot, p)));
            var registration = new Regex(@"\b(?:\w+\s*\.\s*(?:RegisterSingleton(?:AsSelfAnd)?|RegisterTransient|RegisterEntryPoint)|builder\s*\.\s*Register)\s*<\s*([A-Za-z_][\w.]*)\s*[,>]");
            var preserve = new Regex(@"\[(?:HCGF\.Contracts\.Modules\.)?Preserve\]\s*(?:public|internal)\s+(?:sealed\s+class\s+|class\s+)?(\w+)\s*(?:\(|:|\{)");
            var protectedTypes = new HashSet<string>(StringComparer.Ordinal);
            var registrations = new List<(string Type, string File)>();
            foreach (var root in roots.Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                var path = ToRepoRelative(file);
                if (path.Contains("/Tests/") || path.Contains("/Editor/")) continue;
                var source = File.ReadAllText(file);
                foreach (Match match in preserve.Matches(source)) protectedTypes.Add(match.Groups[1].Value);
                foreach (Match match in registration.Matches(source))
                {
                    var raw = match.Groups[1].Value;
                    var dot = raw.LastIndexOf('.');
                    var type = dot >= 0 ? raw.Substring(dot + 1) : raw;
                    if (type != "object") registrations.Add((type, path));
                }
            }
            foreach (var entry in registrations)
                if (!protectedTypes.Contains(entry.Type))
                    errors.Add($"Missing [HCGF.Contracts.Modules.Preserve] for DI type {entry.Type} in {entry.File}. Mark its constructor or register a factory.");
            var bridge = File.ReadAllText(Path.Combine(RepoRoot, "Packages/com.hcgf.framework/Runtime/DI/VContainerRegistrar.cs"));
            if (!Regex.IsMatch(bridge, @"\[UnityEngine\.Scripting\.Preserve\]\s+private static void PreserveRegistrarMethods"))
                errors.Add("Missing IL2CPP registrar preservation method.");
            var contracts = File.ReadAllText(Path.Combine(RepoRoot, "Packages/com.hcgf.framework/Contracts/ModuleContracts.cs"));
            foreach (Match method in Regex.Matches(contracts, @"\bvoid (Register\w+)<([^>]+)>\("))
            {
                var args = string.Join(", ", method.Groups[2].Value.Split(',').Select(_ => "object"));
                var call = $"registrar.{method.Groups[1].Value}<{args}>(";
                if (!bridge.Contains(call)) errors.Add($"Missing IL2CPP generic registrar call: {call}");
            }
        }

        private static void CheckAntiStubAndBypass(List<string> errors)
        {
            var featuresDir = Path.Combine(RepoRoot, "Assets", "Game", "Features");
            if (Directory.Exists(featuresDir))
            {
                foreach (var cs in Directory.GetFiles(featuresDir, "*.cs", SearchOption.AllDirectories))
                {
                    var rel = ToRepoRelative(cs);
                    var text = File.ReadAllText(cs);
                    if (Regex.IsMatch(text, @"\bvoid\s+OnGUI\s*\("))
                        errors.Add($"OnGUI() is forbidden in feature script '{rel}' (must use uGUI Passive MVP).");
                    if (Regex.IsMatch(text, @"\bnew\s+(ShardedSaveService|InterstitialAdService|RewardedAdService|PurchaseService|AdService|FileBucketStore)\s*\("))
                        errors.Add($"Composition root bypass (manual 'new' of framework service) in '{rel}'.");
                }
            }

            // Also audit standalone Samples/ (and any Assets/Samples) for composition-root bypasses with ZERO waivers!
            foreach (var samplesDir in new[] { Path.Combine(RepoRoot, "Samples"), Path.Combine(RepoRoot, "Assets", "Samples") })
            {
                if (!Directory.Exists(samplesDir)) continue;
                foreach (var cs in Directory.GetFiles(samplesDir, "*.cs", SearchOption.AllDirectories))
                {
                    var norm = cs.Replace('\\', '/');
                    if (norm.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (norm.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (norm.IndexOf("/Library/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (norm.EndsWith("LifetimeScope.cs", StringComparison.OrdinalIgnoreCase)) continue;
                    var rel = ToRepoRelative(cs);
                    var text = File.ReadAllText(cs);
                    if (Regex.IsMatch(text, @"\bnew\s+(ShardedSaveService|InterstitialAdService|RewardedAdService|PurchaseService|FileBucketStore)\s*\("))
                        errors.Add($"Composition root bypass in sample script '{rel}' (wire services via HcgfGeneratedBootstrap + LifetimeScope).");
                }
            }

            // Audit HCGF.Contracts for unguarded public static mutable fields/auto-properties
            var contractsDir = Path.Combine(RepoRoot, "Packages", "com.hcgf.framework", "Contracts");
            if (Directory.Exists(contractsDir))
            {
                foreach (var cs in Directory.GetFiles(contractsDir, "*.cs", SearchOption.AllDirectories))
                {
                    var rel = ToRepoRelative(cs);
                    var lines = File.ReadAllLines(cs);
                    var ifDepth = 0;
                    var devGuardDepth = 0;
                    for (var i = 0; i < lines.Length; i++)
                    {
                        var t = lines[i].Trim();
                        if (t.StartsWith("#if", StringComparison.Ordinal))
                        {
                            ifDepth++;
                            if (devGuardDepth == 0 &&
                                (t.IndexOf("UNITY_EDITOR", StringComparison.Ordinal) >= 0 || t.IndexOf("DEVELOPMENT_BUILD", StringComparison.Ordinal) >= 0))
                                devGuardDepth = ifDepth;
                        }
                        else if (t.StartsWith("#endif", StringComparison.Ordinal))
                        {
                            if (devGuardDepth == ifDepth) devGuardDepth = 0;
                            if (ifDepth > 0) ifDepth--;
                        }

                        if (devGuardDepth == 0 && Regex.IsMatch(t, @"^\s*public\s+static\s+(?!readonly\b|class\b|struct\b|event\b|extern\b)[A-Za-z0-9_<>,\.\?\s]+\s+[A-Za-z_][A-Za-z0-9_]*\s*\{\s*get;\s*set;\s*\}"))
                            errors.Add($"Unguarded mutable public static property in Contracts '{rel}:{i + 1}' (must be guarded by #if UNITY_EDITOR || DEVELOPMENT_BUILD).");
                    }
                }
            }

            var packagesDir = Path.Combine(RepoRoot, "Packages");
            var faultWriters = 0;
            var faultReaders = 0;
            if (Directory.Exists(packagesDir))
            {
                foreach (var cs in Directory.GetFiles(packagesDir, "*.cs", SearchOption.AllDirectories))
                {
                    var norm = cs.Replace('\\', '/');
                    if (norm.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    var rel = ToRepoRelative(cs);
                    var text = File.ReadAllText(cs);

                    if (text.IndexOf("ProviderKind.Production", StringComparison.Ordinal) >= 0 &&
                        text.IndexOf("throw new NotSupportedException", StringComparison.Ordinal) >= 0)
                    {
                        errors.Add($"Production provider contains NotSupportedException stub in '{rel}'.");
                    }

                    if (text.IndexOf("hcgf-fault-profile.json", StringComparison.Ordinal) >= 0)
                    {
                        if (norm.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            norm.IndexOf("/ToolingCore/", StringComparison.OrdinalIgnoreCase) >= 0)
                            faultWriters++;
                        else
                            faultReaders++;
                    }
                }
            }

            if (faultWriters > 0 && faultReaders == 0)
                errors.Add("Disconnected fault simulator detected: Editor writes hcgf-fault-profile.json but 0 runtime files consume it.");

            // Single config source guard in host Sources/ConfigSource
            var cfgRoot = Path.Combine(RepoRoot, "Sources", "ConfigSource");
            if (Directory.Exists(cfgRoot))
            {
                var hasJson = Directory.GetFiles(cfgRoot, "*.json", SearchOption.AllDirectories).Length > 0;
                var hasXlsx = Directory.GetFiles(cfgRoot, "*.xlsx", SearchOption.AllDirectories).Length > 0;
                if (hasJson && hasXlsx)
                    errors.Add("Sources/ConfigSource mixes .json and .xlsx files (must use strictly one config source).");
            }

            Console.WriteLine("  [OK] Anti-Stub, Anti-Bypass & Single-ConfigSource rules verified.");
        }

        private static void CheckMetaGuids(string baselinePath, List<string> errors)
        {
            var currentByPath = CollectMetaGuids(out var duplicates);
            foreach (var d in duplicates)
                errors.Add("Duplicate .meta GUID detected: " + d);

            if (!File.Exists(baselinePath))
            {
                Console.WriteLine($"  [OK] Meta GUIDs scanned: {currentByPath.Count} (duplicates={duplicates.Count}; baseline not frozen yet).");
                return;
            }

            var baseline = JsonSerializer.Deserialize<GuidSnapshot>(File.ReadAllText(baselinePath), JsonOpts);
            var currentGuidSet = new HashSet<string>(currentByPath.Values, StringComparer.OrdinalIgnoreCase);

            var lost = 0;
            var mutated = 0;
            foreach (var kv in baseline.GuidsByPath)
            {
                if (currentByPath.TryGetValue(kv.Key, out var curGuid))
                {
                    if (!string.Equals(curGuid, kv.Value, StringComparison.OrdinalIgnoreCase))
                    {
                        mutated++;
                        errors.Add($"GUID drift on '{kv.Key}': baseline={kv.Value}, current={curGuid}");
                    }
                }
                else if (kv.Key.EndsWith(".cs.meta", StringComparison.OrdinalIgnoreCase) ||
                         kv.Key.EndsWith(".asmdef.meta", StringComparison.OrdinalIgnoreCase))
                {
                    if (!currentGuidSet.Contains(kv.Value))
                    {
                        lost++;
                        errors.Add($"Published script/asmdef GUID lost: '{kv.Key}' ({kv.Value})");
                    }
                }
            }

            Console.WriteLine($"  [OK] Meta GUIDs verified against baseline: {currentByPath.Count} (baseline={baseline.Count}, duplicates={duplicates.Count}, mutated={mutated}, lost={lost}).");
        }

        private static void CheckPublicApiSurface(string apiDir, string baselinePath, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(apiDir))
            {
                Console.WriteLine("  [OK] Public API surface check skipped (no --api-dir provided).");
                return;
            }

            var current = CollectPublicApiSurface(apiDir, errors);
            if (!File.Exists(baselinePath))
            {
                Console.WriteLine($"  [OK] Public API inspected: {string.Join(", ", current.Select(k => $"{k.Key}={k.Value.Count}"))} (baseline pending freeze).");
                return;
            }

            var baseline = JsonSerializer.Deserialize<ApiSurfaceSnapshot>(File.ReadAllText(baselinePath), JsonOpts);
            var broken = 0;
            var added = 0;
            foreach (var kv in baseline.Assemblies)
            {
                var curSet = new HashSet<string>(current.TryGetValue(kv.Key, out var curList) ? curList : new List<string>(), StringComparer.Ordinal);
                var baseSet = new HashSet<string>(kv.Value, StringComparer.Ordinal);
                foreach (var sym in kv.Value)
                {
                    if (!curSet.Contains(sym))
                    {
                        broken++;
                        errors.Add($"Breaking public API removal in {kv.Key}: {sym}");
                    }
                }
                foreach (var sym in curSet)
                    if (!baseSet.Contains(sym)) added++;
            }

            Console.WriteLine($"  [OK] Public API verified: {string.Join(", ", current.Select(k => $"{k.Key}={k.Value.Count}"))} (breaking={broken}, additive={added}).");
        }

        private static void CheckRtmIntegrity(List<string> errors)
        {
            var rtmPath = Path.Combine(RepoRoot, "Docs", "RTM_IDEAL_FRAMEWORK.md");
            if (!File.Exists(rtmPath))
            {
                errors.Add("Missing Docs/RTM_IDEAL_FRAMEWORK.md.");
                return;
            }

            var validStatuses = new HashSet<string>(StringComparer.Ordinal) { "Not Started", "In Progress", "Verified" };
            var counts = validStatuses.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var rowRegex = new Regex(@"^\|\s*`(REQ-[0-9]{2}\.[0-9]+)`\s*\|[^|]+\|[^|]+\|\s*([^|]+?)\s*\|\s*`([^`]+)`\s*\|");

            foreach (var line in File.ReadLines(rtmPath))
            {
                var m = rowRegex.Match(line);
                if (!m.Success) continue;
                var id = m.Groups[1].Value;
                var status = m.Groups[3].Value;
                if (!seenIds.Add(id))
                    errors.Add($"Duplicate RTM requirement ID: {id}");
                if (!validStatuses.Contains(status))
                    errors.Add($"Invalid RTM status '{status}' for {id}");
                else
                    counts[status]++;
            }

            if (seenIds.Count < 60)
                errors.Add($"RTM incomplete: expected >= 60 rows, found {seenIds.Count}.");

            Console.WriteLine($"  [OK] RTM Scorecard ({seenIds.Count} requirements): Verified={counts["Verified"]}, In Progress={counts["In Progress"]}, Not Started={counts["Not Started"]}");
        }

        private static void FreezeGuidBaseline(string outputPath)
        {
            var map = CollectMetaGuids(out _);
            var snap = new GuidSnapshot
            {
                FrozenAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                Count = map.Count,
                GuidsByPath = map
            };
            File.WriteAllText(outputPath, JsonSerializer.Serialize(snap, JsonOpts) + "\n", new UTF8Encoding(false));
        }

        private static void FreezeApiBaseline(string apiDir, string outputPath)
        {
            var errs = new List<string>();
            var snap = new ApiSurfaceSnapshot
            {
                FrozenAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                Assemblies = CollectPublicApiSurface(apiDir, errs)
            };
            if (errs.Count > 0)
                throw new InvalidOperationException(string.Join("; ", errs));
            File.WriteAllText(outputPath, JsonSerializer.Serialize(snap, JsonOpts) + "\n", new UTF8Encoding(false));
        }

        private static SortedDictionary<string, List<string>> CollectPublicApiSurface(string apiDir, List<string> errors)
        {
            var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var name in new[] { "HCGF.Kernel", "HCGF.Contracts" })
            {
                var dll = Path.Combine(apiDir, name + ".dll");
                if (!File.Exists(dll))
                {
                    errors.Add($"Missing assembly for API inspection: {dll}");
                    continue;
                }

                var asm = Assembly.LoadFrom(dll);
                var symbols = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var type in asm.GetExportedTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                {
                    if (type.FullName != null && type.FullName.StartsWith("Cysharp.Threading.Tasks", StringComparison.Ordinal))
                        continue;

                    symbols.Add($"T:{FormatType(type)}");
                    var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                    foreach (var ctor in type.GetConstructors(flags))
                        symbols.Add($"C:{FormatType(type)}({string.Join(",", ctor.GetParameters().Select(p => FormatType(p.ParameterType)))})");
                    foreach (var prop in type.GetProperties(flags))
                        symbols.Add($"P:{FormatType(type)}.{prop.Name}:{FormatType(prop.PropertyType)}");
                    foreach (var field in type.GetFields(flags))
                        symbols.Add($"F:{FormatType(type)}.{field.Name}:{FormatType(field.FieldType)}");
                    foreach (var evt in type.GetEvents(flags))
                        symbols.Add($"E:{FormatType(type)}.{evt.Name}:{FormatType(evt.EventHandlerType)}");
                    foreach (var m in type.GetMethods(flags))
                    {
                        if (m.IsSpecialName) continue;
                        symbols.Add($"M:{FormatType(type)}.{m.Name}({string.Join(",", m.GetParameters().Select(p => FormatType(p.ParameterType)))}):{FormatType(m.ReturnType)}");
                    }
                }
                result[name] = symbols.ToList();
            }
            return result;
        }

        private static SortedDictionary<string, string> CollectMetaGuids(out List<string> duplicates)
        {
            var byPath = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var byGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            duplicates = new List<string>();

            foreach (var sub in new[] { "Packages", "Assets" })
            {
                var root = Path.Combine(RepoRoot, sub);
                if (!Directory.Exists(root)) continue;
                foreach (var meta in Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories))
                {
                    var rel = ToRepoRelative(meta);
                    var guid = ReadGuid(meta);
                    if (string.IsNullOrEmpty(guid)) continue;
                    byPath[rel] = guid;
                    if (byGuid.TryGetValue(guid, out var first))
                        duplicates.Add($"{guid} ({first} vs {rel})");
                    else
                        byGuid[guid] = rel;
                }
            }
            return byPath;
        }

        private static string ReadGuid(string metaPath)
        {
            foreach (var line in File.ReadLines(metaPath))
                if (line.StartsWith("guid:", StringComparison.Ordinal))
                    return line.Substring(5).Trim();
            return string.Empty;
        }

        private static string FormatType(Type t)
        {
            if (t == null) return "void";
            // Reflection's FullName embeds assembly versions for ref/out generic
            // arguments. The Unity compiler and SDK builds use different versions.
            if (t.IsByRef) return FormatType(t.GetElementType()) + "&";
            if (!t.IsGenericType) return t.FullName ?? t.Name;
            var def = t.GetGenericTypeDefinition().FullName ?? t.Name;
            var tick = def.IndexOf('`');
            if (tick > 0) def = def.Substring(0, tick);
            return $"{def}<{string.Join(",", t.GetGenericArguments().Select(FormatType))}>";
        }

        private static string ToRepoRelative(string fullPath)
            => Path.GetRelativePath(RepoRoot, fullPath).Replace('\\', '/');
    }
}
