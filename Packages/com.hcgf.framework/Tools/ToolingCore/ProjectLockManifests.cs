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
        public List<string> SelectedProviders { get; set; } = new List<string>();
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
                SelectedProviders = catalog.Selections.Select(s =>
                    FormattableString.Invariant($"{s.Contract} = {s.Id} @ {s.Priority} {s.Guard}").TrimEnd()).ToList()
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
            if (!Matches("selectedProviders", expected.SelectedProviders))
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
            sb.AppendLine($"  \"selectedProviders\": [{string.Join(", ", l.SelectedProviders.Select(s => $"\"{Esc(s)}\""))}],");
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

    public sealed class InspectedSaveRecord
    {
        public string SaveKey { get; set; } = string.Empty;
        public int SchemaVersion { get; set; } = 1;
        public byte[] Payload { get; set; } = Array.Empty<byte>();
    }

    public sealed class InspectedSaveFrame
    {
        public string FilePath { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public bool IsValid { get; set; }
        public string Error { get; set; } = string.Empty;
        public byte FormatVersion { get; set; }
        public byte Bucket { get; set; }
        public string BucketName { get; set; } = string.Empty;
        public long Sequence { get; set; }
        public int RawLength { get; set; }
        public uint StoredCrc32 { get; set; }
        public uint ComputedCrc32 { get; set; }
        public List<InspectedSaveRecord> Records { get; } = new List<InspectedSaveRecord>();
    }

    /// <summary>
    /// Pure-C# binary four-bucket save inspector, CRC32 editor, JSON snapshot exporter/importer,
    /// and backup utility shared by Unity HCGF Studio and headless HCGF.Cli.
    /// </summary>
    public static class SaveBucketInspector
    {
        private const int HeaderSize = 18;
        private const int FooterSize = 4;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly uint[] CrcTable = BuildCrcTable();

        public static string GetBucketName(byte bucket)
        {
            switch (bucket)
            {
                case 0: return "Prefs";
                case 1: return "HotProgress";
                case 2: return "ColdArchive";
                case 3: return "CommercialLedger";
                default: return "Unknown(" + bucket + ")";
            }
        }

        public static List<InspectedSaveFrame> ScanSaveDirectory(string rootDir)
        {
            var results = new List<InspectedSaveFrame>();
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
                return results;

            var files = Directory.GetFiles(rootDir, "*.hcgf", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < files.Length; i++)
            {
                var file = files[i];
                var frame = InspectFile(file, rootDir);
                results.Add(frame);
            }
            return results;
        }

        public static InspectedSaveFrame InspectFile(string filePath, string rootDir = null)
        {
            var rel = !string.IsNullOrWhiteSpace(rootDir)
                ? FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(rootDir, filePath))
                : Path.GetFileName(filePath);
            if (!File.Exists(filePath))
                return new InspectedSaveFrame { FilePath = filePath, RelativePath = rel, IsValid = false, Error = "File not found." };

            var raw = File.ReadAllBytes(filePath);
            var frame = DecodeFrame(raw);
            frame.FilePath = filePath;
            frame.RelativePath = rel;
            return frame;
        }

        public static InspectedSaveFrame DecodeFrame(byte[] raw)
        {
            var frame = new InspectedSaveFrame { RawLength = raw?.Length ?? 0 };
            if (raw == null || raw.Length < HeaderSize + FooterSize)
            {
                frame.Error = "Frame shorter than minimum header + CRC32 footer (22 bytes).";
                return frame;
            }
            if (raw[0] != (byte)'H' || raw[1] != (byte)'C' || raw[2] != (byte)'G' || raw[3] != (byte)'F')
            {
                frame.Error = "Invalid magic header (expected 'HCGF').";
                return frame;
            }

            frame.FormatVersion = raw[4];
            frame.Bucket = raw[5];
            frame.BucketName = GetBucketName(frame.Bucket);
            frame.StoredCrc32 = ReadUInt32Le(raw, raw.Length - FooterSize);
            frame.ComputedCrc32 = ComputeCrc32(raw, 0, raw.Length - FooterSize);
            if (frame.FormatVersion != 1)
            {
                frame.Error = $"Unsupported formatVersion={frame.FormatVersion}.";
                return frame;
            }
            if (frame.StoredCrc32 != frame.ComputedCrc32)
            {
                frame.Error = $"CRC32 mismatch: stored=0x{frame.StoredCrc32:X8}, computed=0x{frame.ComputedCrc32:X8}.";
                return frame;
            }

            var bodyLen = raw.Length - FooterSize;
            frame.Sequence = ReadInt64Le(raw, 6);
            var count = ReadInt32Le(raw, 14);
            if (count < 0 || count > 4096)
            {
                frame.Error = $"Invalid record count: {count}.";
                return frame;
            }

            var off = HeaderSize;
            for (var i = 0; i < count; i++)
            {
                if (off + 2 > bodyLen) { frame.Error = $"Truncated key length at record {i}."; return frame; }
                var keyLen = ReadUInt16Le(raw, off);
                off += 2;
                if (off + keyLen + 8 > bodyLen) { frame.Error = $"Truncated record header at record {i}."; return frame; }
                var key = Encoding.UTF8.GetString(raw, off, keyLen);
                off += keyLen;
                var schemaVer = ReadInt32Le(raw, off);
                var payloadLen = ReadInt32Le(raw, off + 4);
                off += 8;
                if (payloadLen < 0 || off + payloadLen > bodyLen) { frame.Error = $"Invalid payload length at record {i} ('{key}')."; return frame; }
                var payload = new byte[payloadLen];
                if (payloadLen > 0) Buffer.BlockCopy(raw, off, payload, 0, payloadLen);
                off += payloadLen;
                frame.Records.Add(new InspectedSaveRecord { SaveKey = key, SchemaVersion = schemaVer, Payload = payload });
            }

            if (off != bodyLen)
            {
                frame.Error = $"Trailing unparsed bytes ({bodyLen - off} bytes).";
                return frame;
            }

            frame.IsValid = true;
            return frame;
        }

        public static byte[] EncodeFrame(byte bucket, long sequence, IReadOnlyList<InspectedSaveRecord> records)
        {
            var list = records ?? Array.Empty<InspectedSaveRecord>();
            using (var ms = new MemoryStream(256))
            {
                ms.WriteByte((byte)'H');
                ms.WriteByte((byte)'C');
                ms.WriteByte((byte)'G');
                ms.WriteByte((byte)'F');
                ms.WriteByte(1);
                ms.WriteByte(bucket);
                WriteInt64Le(ms, sequence);
                WriteInt32Le(ms, list.Count);

                for (var i = 0; i < list.Count; i++)
                {
                    var rec = list[i];
                    var keyBytes = Encoding.UTF8.GetBytes(rec.SaveKey ?? string.Empty);
                    if (keyBytes.Length > ushort.MaxValue)
                        throw new ArgumentException($"SaveKey too long: {rec.SaveKey}");
                    var payload = rec.Payload ?? Array.Empty<byte>();
                    WriteUInt16Le(ms, (ushort)keyBytes.Length);
                    ms.Write(keyBytes, 0, keyBytes.Length);
                    WriteInt32Le(ms, rec.SchemaVersion);
                    WriteInt32Le(ms, payload.Length);
                    if (payload.Length > 0) ms.Write(payload, 0, payload.Length);
                }

                var body = ms.ToArray();
                var crc = ComputeCrc32(body, 0, body.Length);
                var result = new byte[body.Length + FooterSize];
                Buffer.BlockCopy(body, 0, result, 0, body.Length);
                result[body.Length] = (byte)(crc & 0xFF);
                result[body.Length + 1] = (byte)((crc >> 8) & 0xFF);
                result[body.Length + 2] = (byte)((crc >> 16) & 0xFF);
                result[body.Length + 3] = (byte)((crc >> 24) & 0xFF);
                return result;
            }
        }

        public static void WriteEditedFrame(string filePath, byte bucket, long sequence, IReadOnlyList<InspectedSaveRecord> records)
        {
            var encoded = EncodeFrame(bucket, sequence, records);
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = filePath + ".inspect.tmp";
            File.WriteAllBytes(tmp, encoded);
            if (File.Exists(filePath)) File.Delete(filePath);
            File.Move(tmp, filePath);
        }

        public static string ExportJsonSnapshot(InspectedSaveFrame frame)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            var sb = new StringBuilder(512);
            sb.AppendLine("{");
            sb.AppendLine($"  \"bucket\": {frame.Bucket},");
            sb.AppendLine($"  \"bucketName\": \"{ToolingJson.Escape(frame.BucketName)}\",");
            sb.AppendLine($"  \"sequence\": {frame.Sequence},");
            sb.AppendLine("  \"records\": [");
            for (var i = 0; i < frame.Records.Count; i++)
            {
                var r = frame.Records[i];
                var b64 = Convert.ToBase64String(r.Payload ?? Array.Empty<byte>());
                var comma = i < frame.Records.Count - 1 ? "," : "";
                sb.AppendLine($"    {{ \"saveKey\": \"{ToolingJson.Escape(r.SaveKey)}\", \"schemaVersion\": {r.SchemaVersion}, \"payloadBase64\": \"{b64}\" }}{comma}");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static InspectedSaveFrame ImportJsonSnapshot(string json)
        {
            var root = ToolingJson.ParseObject(json);
            var bucket = (byte)ToolingJson.GetInt(root, "bucket", 1);
            var seqStr = ToolingJson.GetString(root, "sequence", "1");
            long.TryParse(seqStr, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seq);
            var frame = new InspectedSaveFrame
            {
                IsValid = true,
                FormatVersion = 1,
                Bucket = bucket,
                BucketName = GetBucketName(bucket),
                Sequence = seq
            };
            foreach (var row in ToolingJson.GetObjectArray(root, "records"))
            {
                var key = ToolingJson.GetString(row, "saveKey", string.Empty);
                var ver = ToolingJson.GetInt(row, "schemaVersion", 1);
                var b64 = ToolingJson.GetString(row, "payloadBase64", string.Empty);
                var bytes = string.IsNullOrEmpty(b64) ? Array.Empty<byte>() : Convert.FromBase64String(b64);
                frame.Records.Add(new InspectedSaveRecord { SaveKey = key, SchemaVersion = ver, Payload = bytes });
            }
            return frame;
        }

        public static int BackupSaveDirectory(string sourceDir, string backupDir)
        {
            if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir)) return 0;
            Directory.CreateDirectory(backupDir);
            var count = 0;
            foreach (var file in Directory.GetFiles(sourceDir, "*.hcgf", SearchOption.AllDirectories))
            {
                var rel = FileOwnershipClassifier.GetRelativePathCompat(sourceDir, file);
                var dst = Path.Combine(backupDir, rel);
                var parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(file, dst, overwrite: true);
                count++;
            }
            return count;
        }

        public static string FormatHexPreview(byte[] payload, int maxBytes = 32)
        {
            if (payload == null || payload.Length == 0) return "(empty)";
            var take = Math.Min(payload.Length, Math.Max(1, maxBytes));
            var sb = new StringBuilder(take * 3 + 8);
            for (var i = 0; i < take; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(payload[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
            if (payload.Length > take) sb.Append($" ... (+{payload.Length - take}B)");
            return sb.ToString();
        }

        public static string FormatAsciiPreview(byte[] payload, int maxBytes = 48)
        {
            if (payload == null || payload.Length == 0) return string.Empty;
            var take = Math.Min(payload.Length, Math.Max(1, maxBytes));
            var chars = new char[take];
            for (var i = 0; i < take; i++)
            {
                var b = payload[i];
                chars[i] = (b >= 32 && b <= 126) ? (char)b : '.';
            }
            return new string(chars);
        }

        private static uint[] BuildCrcTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var bit = 0; bit < 8; bit++)
                    c = (c & 1) != 0 ? 0xEDB88320U ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        private static uint ComputeCrc32(byte[] data, int offset, int length)
        {
            var crc = 0xFFFFFFFFU;
            for (var i = offset; i < offset + length; i++)
                crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }

        private static ushort ReadUInt16Le(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
        private static int ReadInt32Le(byte[] b, int o) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        private static uint ReadUInt32Le(byte[] b, int o) => (uint)ReadInt32Le(b, o);
        private static long ReadInt64Le(byte[] b, int o)
            => (uint)ReadInt32Le(b, o) | ((long)ReadInt32Le(b, o + 4) << 32);

        private static void WriteUInt16Le(Stream s, ushort v) { s.WriteByte((byte)(v & 0xFF)); s.WriteByte((byte)((v >> 8) & 0xFF)); }
        private static void WriteInt32Le(Stream s, int v)
        {
            s.WriteByte((byte)(v & 0xFF));
            s.WriteByte((byte)((v >> 8) & 0xFF));
            s.WriteByte((byte)((v >> 16) & 0xFF));
            s.WriteByte((byte)((v >> 24) & 0xFF));
        }
        private static void WriteInt64Le(Stream s, long v)
        {
            WriteInt32Le(s, (int)(v & 0xFFFFFFFFL));
            WriteInt32Le(s, (int)((v >> 32) & 0xFFFFFFFFL));
        }
    }
}
