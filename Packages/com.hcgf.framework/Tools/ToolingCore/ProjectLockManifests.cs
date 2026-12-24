using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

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
        public List<string> StarterFiles { get; set; } = new List<string>();
        public List<ManagedFileDigest> ManagedGeneratedFiles { get; set; } = new List<ManagedFileDigest>();
        public List<ModuleSaveSchemaEntry> SaveSchemas { get; set; } = new List<ModuleSaveSchemaEntry>();
    }

    /// <summary>
    /// Generates and verifies ProjectSettings/HCGF/{game-profile,game-platforms,hcgf-lock}.json
    /// with zero external JSON libraries (100% netstandard2.1 + Unity Editor + .NET CLI compatible).
    /// </summary>
    public static class ProjectLockManager
    {
        public const string ManifestDirRel = "ProjectSettings/HCGF";

        public static HcgfLockManifest GenerateAndWriteAll(string projectRoot, GameProfileManifest profile = null, GamePlatformsManifest platforms = null)
        {
            var dir = Path.Combine(projectRoot, "ProjectSettings", "HCGF");
            Directory.CreateDirectory(dir);

            var prof = profile ?? new GameProfileManifest();
            var plats = platforms ?? new GamePlatformsManifest();

            var scannedModules = SourceMetadataScanner.ScanModules(projectRoot);
            var lockManifest = new HcgfLockManifest
            {
                FrameworkVersion = "1.0.0",
                ToolingVersion = "1.0.0",
                ResolvedModules = scannedModules.Select(m => m.Id).OrderBy(s => s, StringComparer.Ordinal).ToList(),
                StarterFiles = new List<string> { "Assets/Game/Tests/PlayMode/StarterPlayTests.cs" }
            };

            foreach (var m in scannedModules)
            {
                foreach (var sv in m.SaveSchemas)
                    lockManifest.SaveSchemas.Add(new ModuleSaveSchemaEntry { ModuleId = m.Id, SaveKey = sv.SaveKey, SchemaVersion = sv.SchemaVersion });
            }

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

        public static List<string> VerifyLockIntegrity(string projectRoot)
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
            var idx = json.IndexOf("\"managedGeneratedFiles\"", StringComparison.Ordinal);
            if (idx < 0) return map;
            var arrStart = json.IndexOf('[', idx);
            var arrEnd = arrStart >= 0 ? json.IndexOf(']', arrStart) : -1;
            if (arrStart < 0 || arrEnd < 0) return map;

            var slice = json.Substring(arrStart, arrEnd - arrStart);
            var pos = 0;
            while ((pos = slice.IndexOf("\"path\"", pos, StringComparison.Ordinal)) >= 0)
            {
                var p = ExtractQuotedAfter(slice, pos + 6);
                var sPos = slice.IndexOf("\"sha256\"", pos, StringComparison.Ordinal);
                if (sPos < 0) break;
                var h = ExtractQuotedAfter(slice, sPos + 8);
                if (!string.IsNullOrEmpty(p) && !string.IsNullOrEmpty(h))
                    map[p] = h;
                pos = sPos + 8;
            }
            return map;
        }

        private static string ExtractQuotedAfter(string text, int start)
        {
            var colon = text.IndexOf(':', start);
            if (colon < 0) return null;
            var q1 = text.IndexOf('"', colon + 1);
            if (q1 < 0) return null;
            var q2 = text.IndexOf('"', q1 + 1);
            return q2 > q1 ? text.Substring(q1 + 1, q2 - q1 - 1) : null;
        }

        private static string SerializeProfile(GameProfileManifest p)
        {
            var sb = new StringBuilder(256);
            sb.AppendLine("{");
            sb.AppendLine($"  \"schemaVersion\": {p.SchemaVersion},");
            sb.AppendLine($"  \"gameId\": \"{Esc(p.GameId)}\",");
            sb.AppendLine($"  \"displayName\": \"{Esc(p.DisplayName)}\",");
            sb.AppendLine($"  \"preset\": \"{Esc(p.Preset)}\",");
            sb.AppendLine($"  \"configSource\": \"{Esc(p.ConfigSource)}\",");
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

        private static string Esc(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static void WriteUtf8(string path, string content)
            => File.WriteAllText(path, content, new UTF8Encoding(false));
    }
}
