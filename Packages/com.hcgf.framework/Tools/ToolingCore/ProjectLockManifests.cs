using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HCGF.Tooling.Core.Modules;

namespace HCGF.Tooling.Core
{
    public sealed class GameProfileManifest
    {
        public int SchemaVersion { get; set; } = 1;
        public string GameId { get; set; } = "com.studio.ultra";
        public string DisplayName { get; set; } = "HCGF Ultra Starter";
        public string Preset { get; set; } = "Minimal";
        public string ConfigSource { get; set; } = "none";
        public List<string> SelectedModules { get; set; } = new List<string> { "hcgf.runtime.core" };
        public List<string> LocalModulePackages { get; set; } = new List<string>();
    }

    public sealed class GamePlatformsManifest
    {
        public int SchemaVersion { get; set; } = 1;
        public List<string> TargetPlatforms { get; set; } = new List<string> { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" };
    }

    public sealed class ManagedFileDigest
    {
        public string Path { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class ModuleSaveSchemaEntry
    {
        public string ModuleId { get; set; }
        public string SaveKey { get; set; }
        public int SchemaVersion { get; set; }
    }

    public sealed class HcgfLockManifest
    {
        public int SchemaVersion { get; set; } = 1;
        public string FrameworkVersion { get; set; } = "1.0.0";
        public string ToolingVersion { get; set; } = "1.0.0";
        public List<string> ResolvedModules { get; set; } = new List<string>();
        public Dictionary<string, string> SelectedProviders { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> DependencyEdges { get; set; } = new List<string>();
        public List<string> MigrationHistory { get; set; } = new List<string>();
        public List<string> StarterFiles { get; set; } = new List<string>();
        public List<ManagedFileDigest> ManagedGeneratedFiles { get; set; } = new List<ManagedFileDigest>();
        public List<ModuleSaveSchemaEntry> SaveSchemas { get; set; } = new List<ModuleSaveSchemaEntry>();
    }

    /// <summary>
    /// Generates and verifies ProjectSettings/HCGF/{game-profile,game-platforms,hcgf-lock}.json
    /// with zero external JSON libraries (100% netstandard2.1 + Unity Editor + .NET CLI compatible).
    /// Strictly preserves existing game-profile.json and game-platforms.json when updating the lock!
    /// </summary>
    public static class ProjectLockManager
    {
        public const string ManifestDirRel = "ProjectSettings/HCGF";
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static GameProfileManifest ReadProfile(string projectRoot)
        {
            var path = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "game-profile.json");
            if (!File.Exists(path)) return null;
            var obj = ToolingJson.ParseObject(File.ReadAllText(path));
            var prof = new GameProfileManifest
            {
                GameId = ToolingJson.GetString(obj, "gameId", "com.studio.ultra"),
                DisplayName = ToolingJson.GetString(obj, "displayName", "HCGF Ultra Starter"),
                Preset = ToolingJson.GetString(obj, "preset", "Minimal"),
                ConfigSource = ToolingJson.GetString(obj, "configSource", "none"),
                SelectedModules = ToolingJson.GetStringArray(obj, "selectedModules"),
                LocalModulePackages = ToolingJson.GetStringArray(obj, "localModulePackages")
            };
            if (prof.SelectedModules.Count == 0) prof.SelectedModules.Add("hcgf.runtime.core");
            return prof;
        }

        public static GamePlatformsManifest ReadPlatforms(string projectRoot)
        {
            var path = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "game-platforms.json");
            if (!File.Exists(path)) return null;
            var obj = ToolingJson.ParseObject(File.ReadAllText(path));
            var plats = ToolingJson.GetStringArray(obj, "targetPlatforms");
            return new GamePlatformsManifest
            {
                TargetPlatforms = plats.Count > 0 ? plats : new List<string> { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" }
            };
        }

        public static HcgfLockManifest GenerateAndWriteAll(
            string projectRoot,
            GameProfileManifest profile = null,
            GamePlatformsManifest platforms = null,
            string frameworkVersionOverride = null,
            string migrationHistoryEntry = null)
        {
            var dir = Path.Combine(projectRoot, "ProjectSettings", "HCGF");
            var errors = new List<string>();
            ValidateLocalPackages(projectRoot, errors);
            if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
            Directory.CreateDirectory(dir);

            // Preserve existing profile & platforms when callers pass null!
            var prof = profile ?? ReadProfile(projectRoot) ?? new GameProfileManifest();
            var plats = platforms ?? ReadPlatforms(projectRoot) ?? new GamePlatformsManifest();

            var existingLockPath = Path.Combine(dir, "hcgf-lock.json");
            var prevFrameworkVer = "1.0.0";
            var prevHistory = new List<string>();
            if (File.Exists(existingLockPath))
            {
                var prevObj = ToolingJson.ParseObject(File.ReadAllText(existingLockPath));
                prevFrameworkVer = ToolingJson.GetString(prevObj, "frameworkVersion", "1.0.0");
                prevHistory = ToolingJson.GetStringArray(prevObj, "migrationHistory");
            }
            if (!string.IsNullOrWhiteSpace(migrationHistoryEntry) && !prevHistory.Contains(migrationHistoryEntry))
                prevHistory.Add(migrationHistoryEntry);

            var lockManifest = ResolveCatalog(projectRoot, out var activeModules);

            // Generate managed PlayMode ModuleChecks.g.cs when PlayMode test directory exists
            var playTestsDir = Path.Combine(projectRoot, "Assets", "Game", "Tests", "PlayMode");
            if (Directory.Exists(playTestsDir))
            {
                var genChecksPath = Path.Combine(playTestsDir, "Generated", "ModuleChecks.g.cs");
                Directory.CreateDirectory(Path.GetDirectoryName(genChecksPath));
                WriteUtf8(genChecksPath, EmitModuleChecksTestFile(activeModules));
            }

            lockManifest.FrameworkVersion = string.IsNullOrWhiteSpace(frameworkVersionOverride) ? prevFrameworkVer : frameworkVersionOverride.Trim();
            lockManifest.ToolingVersion = "1.0.0";
            lockManifest.MigrationHistory = prevHistory;
            if (File.Exists(Path.Combine(playTestsDir, "StarterPlayTests.cs")))
                lockManifest.StarterFiles.Add("Assets/Game/Tests/PlayMode/StarterPlayTests.cs");

            var gameRoot = Path.Combine(projectRoot, "Assets", "Game");
            if (Directory.Exists(gameRoot))
            {
                foreach (var cs in Directory.GetFiles(gameRoot, "*.g.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
                {
                    var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, cs));
                    lockManifest.ManagedGeneratedFiles.Add(new ManagedFileDigest
                    {
                        Path = rel,
                        Sha256 = FileOwnershipClassifier.ComputeSha256Hex(cs)
                    });
                }
            }

            WriteUtf8(Path.Combine(dir, "game-profile.json"), SerializeProfile(prof));
            WriteUtf8(Path.Combine(dir, "game-platforms.json"), SerializePlatforms(plats));
            WriteUtf8(Path.Combine(dir, "hcgf-lock.json"), SerializeLock(lockManifest));
            return lockManifest;
        }

        private static string EmitModuleChecksTestFile(List<CatalogModuleEntry> activeModules)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("// <auto-generated by HCGF.Tooling.Core ProjectLockManager - DO NOT EDIT MANUALLY />");
            sb.AppendLine("#if UNITY_INCLUDE_TESTS");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using NUnit.Framework;");
            sb.AppendLine();
            sb.AppendLine("namespace Game.Tests.PlayMode.Generated");
            sb.AppendLine("{");
            sb.AppendLine("    public sealed class GeneratedModuleChecksTests");
            sb.AppendLine("    {");
            sb.AppendLine($"        private static readonly string[] ExpectedActiveModules = new[] {{ {string.Join(", ", activeModules.Select(m => "\"" + Esc(m.Id) + "\""))} }};");
            sb.AppendLine();
            sb.AppendLine("        [Test]");
            sb.AppendLine("        public void ActiveModules_Match_GeneratedRoslynBootstrap()");
            sb.AppendLine("        {");
            sb.AppendLine("            var actual = new HashSet<string>(HCGF.Generated.HcgfGeneratedBootstrap.RegisteredModuleIds, StringComparer.Ordinal);");
            sb.AppendLine("            for (var i = 0; i < ExpectedActiveModules.Length; i++)");
            sb.AppendLine("                Assert.IsTrue(actual.Contains(ExpectedActiveModules[i]), $\"Expected locked module '{ExpectedActiveModules[i]}' missing from HcgfGeneratedBootstrap.\");");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine("#endif");
            return sb.ToString();
        }

        internal static string ValidateLocalPackages(string projectRoot, List<string> errors)
        {
            var packages = Path.Combine(projectRoot, "Packages");
            var manifest = Path.Combine(packages, "manifest.json");
            var core = Path.Combine(packages, "com.hcgf.framework", "package.json");
            var tracked = new HashSet<string>(ReadProfile(projectRoot)?.LocalModulePackages ?? new List<string>(), StringComparer.Ordinal);
            if (File.Exists(manifest))
            {
                var json = ToolingJson.ParseObject(File.ReadAllText(manifest));
                if (json.TryGetValue("dependencies", out var value) && value is Dictionary<string, object> dependencies)
                {
                    foreach (var pair in dependencies)
                    {
                        if ((!pair.Key.StartsWith("com.hcgf.", StringComparison.Ordinal) && !tracked.Contains(pair.Key)) ||
                            !(pair.Value is string reference) || !reference.StartsWith("file:", StringComparison.Ordinal)) continue;
                        tracked.Remove(pair.Key);
                        var path = reference.Substring(5);
                        if (string.IsNullOrWhiteSpace(path) || path.StartsWith("//", StringComparison.Ordinal) ||
                            path.StartsWith(@"\\", StringComparison.Ordinal))
                        {
                            errors.Add($"Invalid local package path: {pair.Key}.");
                            continue;
                        }
                        var descriptor = Path.Combine(packages, path, "package.json");
                        if (!File.Exists(descriptor) ||
                            ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(descriptor)), "name") != pair.Key)
                            errors.Add($"Local package missing or mismatched: {pair.Key}.");
                        if (pair.Key == "com.hcgf.framework") core = descriptor;
                    }
                }
            }
            foreach (var name in tracked) errors.Add($"Missing file: dependency for installed module package: {name}.");
            return core;
        }

        private static HcgfLockManifest ResolveCatalog(string projectRoot, out List<CatalogModuleEntry> activeModules)
        {
            var catalog = ModuleCatalogDiscovery.Discover(projectRoot);
            var hasBootstrap = File.Exists(Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef"));
            activeModules = hasBootstrap
                ? catalog.Modules.Where(m => m.State == "Registered").OrderBy(m => m.Id, StringComparer.Ordinal).ToList()
                : catalog.Modules.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();

            var lockManifest = new HcgfLockManifest
            {
                ResolvedModules = activeModules.Select(m => m.Id).ToList(),
                SelectedProviders = new Dictionary<string, string>(catalog.SelectedProvidersByContract, StringComparer.Ordinal)
            };

            foreach (var m in activeModules)
            {
                foreach (var req in m.Requires)
                    lockManifest.DependencyEdges.Add($"{m.Id}->{ModuleCatalogDiscovery.ShortTypeName(req)}");
                foreach (var sv in m.SaveSchemas)
                    lockManifest.SaveSchemas.Add(new ModuleSaveSchemaEntry { ModuleId = m.Id, SaveKey = sv.SaveKey, SchemaVersion = sv.SchemaVersion });
            }
            lockManifest.DependencyEdges.Sort(StringComparer.Ordinal);

            return lockManifest;
        }

        internal static List<string> CheckCatalogIntegrity(string projectRoot)
        {
            var errors = new List<string>();
            ValidateLocalPackages(projectRoot, errors);
            var path = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (errors.Count != 0 || !File.Exists(path)) return errors;

            var locked = ToolingJson.ParseObject(File.ReadAllText(path));
            var expected = ResolveCatalog(projectRoot, out _);
            bool Matches(string key, List<string> values) =>
                locked.TryGetValue(key, out var field) && field is List<object> items && items.SequenceEqual(values);
            if (!Matches("resolvedModules", expected.ResolvedModules))
                errors.Add("Lock resolvedModules differ from discovered modules.");
            if (!Matches("dependencyEdges", expected.DependencyEdges))
                errors.Add("Lock dependencyEdges differ from module requirements.");
            if (!locked.TryGetValue("selectedProviders", out var raw) || !(raw is Dictionary<string, object> providers) ||
                providers.Count != expected.SelectedProviders.Count ||
                expected.SelectedProviders.Any(p => !providers.TryGetValue(p.Key, out var id) || !Equals(id, p.Value)))
                errors.Add("Lock selectedProviders differ from composition selections.");
            if (!locked.TryGetValue("saveSchemas", out var schemas) || !(schemas is List<object> rows) ||
                rows.Count != expected.SaveSchemas.Count || expected.SaveSchemas.Where((s, i) =>
                    !(rows[i] is Dictionary<string, object> row) ||
                    ToolingJson.GetString(row, "moduleId") != s.ModuleId ||
                    ToolingJson.GetString(row, "saveKey") != s.SaveKey ||
                    ToolingJson.GetInt(row, "schemaVersion", -1) != s.SchemaVersion).Any())
                errors.Add("Lock saveSchemas differ from discovered save schemas.");
            return errors;
        }

        public static List<string> VerifyLockIntegrity(string projectRoot)
        {
            var errors = CheckCatalogIntegrity(projectRoot);
            errors.AddRange(VerifyManagedFilesAndOwnership(projectRoot));
            return errors;
        }

        internal static List<string> VerifyManagedFilesAndOwnership(string projectRoot)
        {
            var errors = new List<string>();
            var dir = Path.Combine(projectRoot, "ProjectSettings", "HCGF");
            var lockPath = Path.Combine(dir, "hcgf-lock.json");

            if (!File.Exists(Path.Combine(dir, "game-profile.json")))
                errors.Add("Missing ProjectSettings/HCGF/game-profile.json.");
            if (!File.Exists(Path.Combine(dir, "game-platforms.json")))
                errors.Add("Missing ProjectSettings/HCGF/game-platforms.json.");
            if (!File.Exists(lockPath))
            {
                errors.Add("Missing ProjectSettings/HCGF/hcgf-lock.json.");
                return errors;
            }

            var text = File.ReadAllText(lockPath);
            var entries = ParseManagedDigests(text);
            if (entries.Count == 0)
                errors.Add("hcgf-lock.json has no managedGeneratedFiles entries.");

            foreach (var kv in entries)
            {
                var full = Path.Combine(projectRoot, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full))
                {
                    errors.Add($"Managed generated file missing: {kv.Key}");
                    continue;
                }
                var actual = FileOwnershipClassifier.ComputeSha256Hex(full);
                if (!string.Equals(actual, kv.Value, StringComparison.OrdinalIgnoreCase))
                    errors.Add($"Managed generated file modified outside generator: {kv.Key} (expected {kv.Value}, actual {actual})");
            }

            foreach (var issue in FileOwnershipClassifier.AuditGeneratedFiles(projectRoot))
                errors.Add(issue.ToString());

            return errors;
        }

        private static Dictionary<string, string> ParseManagedDigests(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var obj = ToolingJson.ParseObject(json);
            foreach (var entry in ToolingJson.GetObjectArray(obj, "managedGeneratedFiles"))
            {
                var p = ToolingJson.GetString(entry, "path", string.Empty);
                var h = ToolingJson.GetString(entry, "sha256", string.Empty);
                if (!string.IsNullOrEmpty(p) && !string.IsNullOrEmpty(h))
                    map[p] = h;
            }
            return map;
        }

        internal static string SerializeProfile(GameProfileManifest p)
        {
            var sb = new StringBuilder(256);
            sb.AppendLine("{");
            sb.AppendLine($"  \"schemaVersion\": {p.SchemaVersion},");
            sb.AppendLine($"  \"gameId\": \"{Esc(p.GameId)}\",");
            sb.AppendLine($"  \"displayName\": \"{Esc(p.DisplayName)}\",");
            sb.AppendLine($"  \"preset\": \"{Esc(p.Preset)}\",");
            sb.AppendLine($"  \"configSource\": \"{Esc(p.ConfigSource)}\",");
            if (p.LocalModulePackages.Count > 0)
                sb.AppendLine($"  \"localModulePackages\": [{string.Join(", ", p.LocalModulePackages.Select(m => $"\"{Esc(m)}\""))}],");
            sb.AppendLine($"  \"selectedModules\": [{string.Join(", ", p.SelectedModules.Select(m => $"\"{Esc(m)}\""))}]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string SerializePlatforms(GamePlatformsManifest p)
        {
            var sb = new StringBuilder(128);
            sb.AppendLine("{");
            sb.AppendLine($"  \"schemaVersion\": {p.SchemaVersion},");
            sb.AppendLine($"  \"targetPlatforms\": [{string.Join(", ", p.TargetPlatforms.Select(t => $"\"{Esc(t)}\""))}]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string SerializeLock(HcgfLockManifest l)
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine("{");
            sb.AppendLine($"  \"schemaVersion\": {l.SchemaVersion},");
            sb.AppendLine($"  \"frameworkVersion\": \"{Esc(l.FrameworkVersion)}\",");
            sb.AppendLine($"  \"toolingVersion\": \"{Esc(l.ToolingVersion)}\",");
            sb.AppendLine($"  \"resolvedModules\": [{string.Join(", ", l.ResolvedModules.Select(m => $"\"{Esc(m)}\""))}],");
            var selProvs = l.SelectedProviders.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
            sb.AppendLine($"  \"selectedProviders\": {{ {string.Join(", ", selProvs.Select(kv => $"\"{Esc(kv.Key)}\": \"{Esc(kv.Value)}\""))} }},");
            sb.AppendLine($"  \"dependencyEdges\": [{string.Join(", ", l.DependencyEdges.Select(e => $"\"{Esc(e)}\""))}],");
            sb.AppendLine($"  \"migrationHistory\": [{string.Join(", ", l.MigrationHistory.Select(h => $"\"{Esc(h)}\""))}],");
            sb.AppendLine($"  \"starterFiles\": [{string.Join(", ", l.StarterFiles.Select(s => $"\"{Esc(s)}\""))}],");
            sb.AppendLine("  \"managedGeneratedFiles\": [");
            for (var i = 0; i < l.ManagedGeneratedFiles.Count; i++)
            {
                var f = l.ManagedGeneratedFiles[i];
                var comma = i < l.ManagedGeneratedFiles.Count - 1 ? "," : "";
                sb.AppendLine($"    {{ \"path\": \"{Esc(f.Path)}\", \"sha256\": \"{Esc(f.Sha256)}\" }}{comma}");
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"saveSchemas\": [");
            for (var i = 0; i < l.SaveSchemas.Count; i++)
            {
                var s = l.SaveSchemas[i];
                var comma = i < l.SaveSchemas.Count - 1 ? "," : "";
                sb.AppendLine($"    {{ \"moduleId\": \"{Esc(s.ModuleId)}\", \"saveKey\": \"{Esc(s.SaveKey)}\", \"schemaVersion\": {s.SchemaVersion} }}{comma}");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string Esc(string s) => ToolingJson.Escape(s);

        private static void WriteUtf8(string path, string content)
            => File.WriteAllText(path, content, Utf8NoBom);
    }
}
