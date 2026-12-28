using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HCGF.Tooling.Core.Platforms
{
    public sealed class PlatformProfileInfo
    {
        public string Platform { get; set; }
        public string ThreadingModel { get; set; }
        public bool SupportsJobsBurst { get; set; }
        public string StorageBackend { get; set; }
        public int StorageLimitMb { get; set; }
        public int MaxMainPackageMb { get; set; }
        public int MemoryBudgetMb { get; set; }
        public string IapProtocolFamily { get; set; }
        public List<string> SupportedCapabilities { get; } = new List<string>();
        public List<string> ProtectedPlatformFiles { get; } = new List<string>();
    }

    public sealed class PlatformSyncReport
    {
        public bool Succeeded { get; set; }
        public string TargetDirectory { get; set; }
        public int CopiedFiles { get; set; }
        public int PrunedFiles { get; set; }
        public List<string> PreservedProtectedFiles { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Isolated multi-platform sync & Platform Profile validator (Android / iOS / WeChatMiniGame / DouyinMiniGame).
    /// Syncs core game/package/settings/art/HCGF-lock assets into TargetPlatforms/<Game>_<Platform>,
    /// prunes deleted files cleanly, and strictly preserves platform-owned SDK configs, signing keys, and minigame.json / game.json.
    /// </summary>
    public static class TargetPlatformSyncEngine
    {
        private static readonly string[] SyncedTopDirs =
        {
            "Assets/Game",
            "Assets/Settings",
            "Assets/Art",
            "Packages",
            "ProjectSettings/HCGF"
        };

        public static List<PlatformProfileInfo> LoadAllProfiles(string projectRoot)
        {
            var list = new List<PlatformProfileInfo>();
            var dir = Path.Combine(projectRoot, "Assets", "Settings", "Platforms");
            if (!Directory.Exists(dir)) return list;

            foreach (var file in Directory.GetFiles(dir, "*.profile.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                var obj = ToolingJson.ParseObject(File.ReadAllText(file));
                var p = new PlatformProfileInfo
                {
                    Platform = ToolingJson.GetString(obj, "platform", Path.GetFileNameWithoutExtension(file)),
                    ThreadingModel = ToolingJson.GetString(obj, "threadingModel", string.Empty),
                    SupportsJobsBurst = ToolingJson.GetBool(obj, "supportsJobsBurst", false),
                    StorageBackend = ToolingJson.GetString(obj, "storageBackend", string.Empty),
                    StorageLimitMb = ToolingJson.GetInt(obj, "storageLimitMb"),
                    MaxMainPackageMb = ToolingJson.GetInt(obj, "maxMainPackageMb"),
                    MemoryBudgetMb = ToolingJson.GetInt(obj, "memoryBudgetMb"),
                    IapProtocolFamily = ToolingJson.GetString(obj, "iapProtocolFamily", string.Empty)
                };
                foreach (var cap in ToolingJson.GetStringArray(obj, "supportedCapabilities"))
                    p.SupportedCapabilities.Add(cap);
                foreach (var pf in ToolingJson.GetStringArray(obj, "protectedPlatformFiles"))
                    p.ProtectedPlatformFiles.Add(pf);
                list.Add(p);
            }
            return list;
        }

        public static List<string> ValidateProfiles(string projectRoot)
        {
            var errors = new List<string>();
            var profiles = LoadAllProfiles(projectRoot);
            var required = new[] { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" };
            foreach (var r in required)
            {
                var p = profiles.FirstOrDefault(x => string.Equals(x.Platform, r, StringComparison.OrdinalIgnoreCase));
                if (p == null)
                {
                    errors.Add($"Missing Platform Profile: Assets/Settings/Platforms/{r}.profile.json");
                    continue;
                }
                if (p.MemoryBudgetMb <= 0)
                    errors.Add($"Platform Profile '{r}' must specify a positive memoryBudgetMb.");
                if ((r == "WeChatMiniGame" || r == "DouyinMiniGame") && p.StorageLimitMb > 10)
                    errors.Add($"MiniGame Platform Profile '{r}' storageLimitMb ({p.StorageLimitMb}) exceeds 10 MB platform limit.");
                if ((r == "WeChatMiniGame" || r == "DouyinMiniGame") && p.MaxMainPackageMb > 4)
                    errors.Add($"MiniGame Platform Profile '{r}' maxMainPackageMb ({p.MaxMainPackageMb}) exceeds 4 MB main package limit.");
                if ((r == "WeChatMiniGame" || r == "DouyinMiniGame") && !string.Equals(p.ThreadingModel, "SingleThreadedWebGL", StringComparison.Ordinal))
                    errors.Add($"MiniGame Platform Profile '{r}' must declare threadingModel='SingleThreadedWebGL'.");
                if (string.Equals(p.ThreadingModel, "SingleThreadedWebGL", StringComparison.Ordinal) && p.SupportsJobsBurst)
                    errors.Add($"SingleThreadedWebGL Platform Profile '{r}' cannot set supportsJobsBurst=true (use pure-C# fallback for MiniGame/WebGL).");
            }
            return errors;
        }

        public static PlatformSyncReport SyncToTargetPlatform(string projectRoot, string gameSlug, string platformName)
        {
            var report = new PlatformSyncReport();
            var profiles = LoadAllProfiles(projectRoot);
            var profile = profiles.FirstOrDefault(p => string.Equals(p.Platform, platformName, StringComparison.OrdinalIgnoreCase));
            if (profile == null)
            {
                report.Errors.Add($"Platform Profile '{platformName}' not found under Assets/Settings/Platforms/.");
                return report;
            }

            var safeGame = string.IsNullOrWhiteSpace(gameSlug) ? "Game" : Regex.Replace(gameSlug.Trim(), @"[^A-Za-z0-9_-]", "");
            var targetDir = Path.Combine(projectRoot, "TargetPlatforms", $"{safeGame}_{profile.Platform}");
            report.TargetDirectory = targetDir;

            var protectedSet = new HashSet<string>(
                profile.ProtectedPlatformFiles.Select(FileOwnershipClassifier.Normalize),
                StringComparer.OrdinalIgnoreCase);

            const string manifest = "Packages/manifest.json";
            const string packageLock = "Packages/packages-lock.json";
            var preserveManifest = IsProtected(manifest, protectedSet) && File.Exists(Path.Combine(targetDir, manifest));
            if (IsProtected(manifest, protectedSet)) protectedSet.Add(packageLock);
            var seeds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rel in new[] { manifest, packageLock })
            {
                var src = Path.Combine(projectRoot, rel);
                var dst = Path.Combine(targetDir, rel);
                if (IsProtected(rel, protectedSet) && File.Exists(dst))
                {
                    if (rel == manifest) CheckExternalPackages(File.ReadAllText(dst), targetDir, report);
                    continue;
                }
                if (!File.Exists(src) || preserveManifest) continue;
                seeds[rel] = RebaseLocalPackages(File.ReadAllText(src), projectRoot, targetDir);
                if (rel == manifest) CheckExternalPackages(seeds[rel], targetDir, report);
            }
            if (report.Errors.Count != 0) return report;
            Directory.CreateDirectory(targetDir);

            foreach (var pf in protectedSet)
            {
                var abs = Path.Combine(targetDir, pf.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(abs) || Directory.Exists(abs))
                    report.PreservedProtectedFiles.Add(pf);
            }

            var expectedRelFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var topRel in SyncedTopDirs)
            {
                var srcDir = Path.Combine(projectRoot, topRel.Replace('/', Path.DirectorySeparatorChar));
                if (!Directory.Exists(srcDir)) continue;

                foreach (var srcFile in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
                {
                    var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, srcFile));
                    if (rel.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 || rel.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    var dstFile = Path.Combine(targetDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (preserveManifest && rel == packageLock) continue;
                    if (seeds.TryGetValue(rel, out var content))
                    {
                        expectedRelFiles.Add(rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                        using (var writer = new StreamWriter(new FileStream(dstFile,
                            IsProtected(rel, protectedSet) ? FileMode.CreateNew : FileMode.Create, FileAccess.Write)))
                            writer.Write(content);
                        report.CopiedFiles++;
                        continue;
                    }
                    if (IsProtected(rel, protectedSet))
                    {
                        // Copy seed protected file ONLY on initial target creation (when destination does not exist yet);
                        // on subsequent syncs, preserve platform-owned edits untouched!
                        if (!File.Exists(dstFile))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                            File.Copy(srcFile, dstFile, overwrite: false);
                            report.CopiedFiles++;
                        }
                        continue;
                    }

                    expectedRelFiles.Add(rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                    File.Copy(srcFile, dstFile, overwrite: true);
                    report.CopiedFiles++;
                }

                // Prune stale deleted files inside synced subtrees without ever touching ProtectedPlatformFiles
                var dstTopDir = Path.Combine(targetDir, topRel.Replace('/', Path.DirectorySeparatorChar));
                if (Directory.Exists(dstTopDir))
                {
                    foreach (var dstFile in Directory.GetFiles(dstTopDir, "*", SearchOption.AllDirectories))
                    {
                        var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(targetDir, dstFile));
                        if (IsProtected(rel, protectedSet)) continue;
                        if (!expectedRelFiles.Contains(rel))
                        {
                            File.Delete(dstFile);
                            report.PrunedFiles++;
                        }
                    }
                }
            }

            report.Succeeded = true;
            return report;
        }

        // Resolve UPM file: values from the original Packages folder. Only paths
        // inside SyncedTopDirs actually move into target; all other local paths
        // (including project-internal folders outside SyncedTopDirs) must be rebased.
        private static string RebaseLocalPackages(string json, string source, string target)
        {
            var root = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Regex.Replace(json, @"""file:(?:[^""\\]|\\.)*""", match =>
            {
                var path = ((string)ToolingJson.Parse(match.Value)).Substring(5);
                if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path)) return match.Value;
                var absolute = Path.GetFullPath(Path.Combine(root, "Packages", path));
                if (IsInsideSyncedTopDir(root, absolute)) return match.Value;
                var relative = FileOwnershipClassifier.GetRelativePathCompat(Path.Combine(target, "Packages"), absolute);
                return "\"file:" + ToolingJson.Escape(relative) + "\"";
            });
        }

        private static bool IsInsideSyncedTopDir(string normalizedRootWithSep, string absolutePath)
        {
            var absNorm = absolutePath.TrimEnd(Path.DirectorySeparatorChar);
            foreach (var top in SyncedTopDirs)
            {
                var syncedDir = Path.GetFullPath(Path.Combine(normalizedRootWithSep, top.Replace('/', Path.DirectorySeparatorChar)))
                    .TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(absNorm, syncedDir, StringComparison.Ordinal) ||
                    absNorm.StartsWith(syncedDir + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static void CheckExternalPackages(string manifest, string target, PlatformSyncReport report)
        {
            var json = ToolingJson.ParseObject(manifest);
            if (!json.TryGetValue("dependencies", out var value) ||
                !(value is Dictionary<string, object> dependencies)) return;
            var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            foreach (var pair in dependencies)
            {
                if (!pair.Key.StartsWith("com.hcgf.", StringComparison.Ordinal) ||
                    !(pair.Value is string spec) || !spec.StartsWith("file:", StringComparison.Ordinal)) continue;
                var dir = Path.GetFullPath(Path.Combine(root, "Packages", spec.Substring(5)));
                if (dir.StartsWith(root, StringComparison.Ordinal)) continue;
                var descriptor = Path.Combine(dir, "package.json");
                if (!File.Exists(descriptor) ||
                    ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(descriptor)), "name") != pair.Key)
                    report.Errors.Add($"Unresolved local package {pair.Key} in target Packages/manifest.json. Check the source or sync to a fresh target.");
            }
        }

        private static bool IsProtected(string relPath, HashSet<string> protectedSet)
        {
            foreach (var pf in protectedSet)
            {
                if (string.Equals(relPath, pf, StringComparison.OrdinalIgnoreCase) ||
                    relPath.StartsWith(pf + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
