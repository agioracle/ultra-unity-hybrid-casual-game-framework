using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;

namespace HCGF.Tooling.Core.Upgrade
{
    public sealed class UpgradePlan
    {
        public string FromVersion { get; set; }
        public string TargetVersion { get; set; }
        public List<string> ManagedFilesToRefresh { get; } = new List<string>();
        public List<string> BusinessConflicts { get; } = new List<string>();
        public List<string> Notes { get; } = new List<string>();
        public bool CanApply => BusinessConflicts.Count == 0;
    }

    public sealed class UpgradeReport
    {
        public bool Succeeded { get; set; }
        public string FromVersion { get; set; }
        public string TargetVersion { get; set; }
        public string BackupDirectory { get; set; }
        public List<string> VerificationErrors { get; } = new List<string>();
        public string Summary { get; set; }
    }

    /// <summary>
    /// Previewable, transactional, auto-rolling-back cross-version framework upgrade engine:
    ///   1. Semver validation & diff analysis -> 2. Business conflict detection ->
    ///   3. Multi-file backup snapshot -> 4. Atomic manifest & lock promotion ->
    ///   5. Post-upgrade lock + 10-dimension Doctor verification (auto-rollback on any error!).
    /// </summary>
    public static class FrameworkUpgradeEngine
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly Regex SemverRx = new Regex(@"^(\d+)\.(\d+)\.(\d+)(?:-[A-Za-z0-9\.-]+)?$", RegexOptions.Compiled);

        public static UpgradePlan PlanUpgrade(string projectRoot, string targetVersion)
        {
            var target = string.IsNullOrWhiteSpace(targetVersion) ? "1.1.0" : targetVersion.Trim();
            var plan = new UpgradePlan { TargetVersion = target };

            var lockPath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (File.Exists(lockPath))
            {
                var obj = ToolingJson.ParseObject(File.ReadAllText(lockPath));
                plan.FromVersion = ToolingJson.GetString(obj, "frameworkVersion", "0.0.0");
            }
            else
            {
                plan.FromVersion = "0.0.0";
            }

            if (!TryParseVersion(target, out var targetVer))
            {
                plan.BusinessConflicts.Add($"Invalid target semver '{target}'. Expected major.minor.patch (e.g. 1.1.0).");
            }
            else if (TryParseVersion(plan.FromVersion, out var fromVer) && targetVer <= fromVer)
            {
                plan.BusinessConflicts.Add($"Target version '{target}' must be strictly newer than current version '{plan.FromVersion}'.");
            }

            plan.BusinessConflicts.AddRange(ProjectLockManager.VerifyLockIntegrity(projectRoot));
            var packages = Path.Combine(projectRoot, "Packages");
            var manifest = Path.Combine(packages, "manifest.json");
            var core = Path.Combine(packages, "com.hcgf.framework", "package.json");
            if (File.Exists(manifest))
            {
                var json = ToolingJson.ParseObject(File.ReadAllText(manifest));
                if (json.TryGetValue("dependencies", out var value) && value is Dictionary<string, object> dependencies)
                {
                    foreach (var pair in dependencies)
                    {
                        if (!pair.Key.StartsWith("com.hcgf.", StringComparison.Ordinal) ||
                            !(pair.Value is string reference) || !reference.StartsWith("file:", StringComparison.Ordinal)) continue;
                        var descriptor = Path.Combine(packages, reference.Substring(5), "package.json");
                        if (!File.Exists(descriptor) ||
                            ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(descriptor)), "name") != pair.Key)
                            plan.BusinessConflicts.Add($"Local package missing or mismatched: {pair.Key}.");
                        if (pair.Key == "com.hcgf.framework") core = descriptor;
                    }
                }
            }
            if (File.Exists(core) && ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(core)), "version") != target)
                plan.BusinessConflicts.Add($"Install com.hcgf.framework {target} locally before upgrading its lock.");

            if (Directory.Exists(Path.Combine(projectRoot, "Assets", "Game", "Tests", "PlayMode")))
                plan.ManagedFilesToRefresh.Add("Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs");

            plan.Notes.Add($"Upgrade path: {plan.FromVersion} -> {plan.TargetVersion} (Starter, GameCode, game-profile.json, and game-platforms.json are strictly preserved).");
            return plan;
        }

        public static UpgradeReport ExecuteUpgrade(string projectRoot, string targetVersion)
        {
            var plan = PlanUpgrade(projectRoot, targetVersion);
            var report = new UpgradeReport { FromVersion = plan.FromVersion, TargetVersion = plan.TargetVersion };
            if (!plan.CanApply)
            {
                report.VerificationErrors.AddRange(plan.BusinessConflicts);
                report.Summary = "Upgrade blocked: " + string.Join("; ", plan.BusinessConflicts);
                return report;
            }

            var txId = "upgrade-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
            var backupDir = Path.Combine(projectRoot, ".hcgf", "backups", txId);
            var shadowDir = Path.Combine(projectRoot, ".hcgf", "upgrade-staging", txId);
            Directory.CreateDirectory(backupDir);
            Directory.CreateDirectory(shadowDir);
            report.BackupDirectory = backupDir;

            var trackedRelPaths = new List<string>
            {
                "ProjectSettings/HCGF/hcgf-lock.json"
            };
            trackedRelPaths.AddRange(plan.ManagedFilesToRefresh);
            var manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            string promotedManifest = null;
            if (File.Exists(manifestPath))
            {
                var text = File.ReadAllText(manifestPath);
                var updated = Regex.Replace(text, @"(""com\.hcgf\.[^""]+""\s*:\s*"")(\d+\.\d+\.\d+[^""]*)("")",
                    m => m.Groups[1].Value + plan.TargetVersion + m.Groups[3].Value);
                if (updated != text)
                {
                    promotedManifest = updated;
                    trackedRelPaths.Add("Packages/manifest.json");
                }
            }

            var backupRecords = new List<string>();
            foreach (var rel in trackedRelPaths)
            {
                var abs = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(abs))
                {
                    var bakFile = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(bakFile));
                    File.Copy(abs, bakFile, overwrite: true);
                    backupRecords.Add("EXISTS|" + rel);
                }
                else
                {
                    backupRecords.Add("ABSENT|" + rel);
                }
            }
            File.WriteAllLines(Path.Combine(backupDir, "backup-manifest.txt"), backupRecords, Utf8NoBom);

            try
            {
                // Stage 1: Real Shadow Staging — clone project metadata/settings/sources into .hcgf/upgrade-staging/<txId>
                // and verify the upgraded manifest + lock + 10-dimension Doctor BEFORE touching the live project!
                foreach (var dirRel in new[] { "Assets/Game", "Assets/Settings", "ProjectSettings/HCGF", "Sources/ConfigSource" })
                {
                    var srcDir = Path.Combine(projectRoot, dirRel.Replace('/', Path.DirectorySeparatorChar));
                    if (Directory.Exists(srcDir))
                        CopyTree(srcDir, Path.Combine(shadowDir, dirRel.Replace('/', Path.DirectorySeparatorChar)));
                }
                var srcPkgDir = Path.Combine(projectRoot, "Packages");
                if (Directory.Exists(srcPkgDir))
                    CopyTree(srcPkgDir, Path.Combine(shadowDir, "Packages"));

                var shadowManifest = Path.Combine(shadowDir, "Packages", "manifest.json");
                if (File.Exists(shadowManifest))
                {
                    var mUpdated = promotedManifest ?? File.ReadAllText(shadowManifest);

                    // Relative UPM paths belong to the live Packages directory. Only the
                    // temporary manifest may contain the resolved absolute locations.
                    var local = SourceMetadataScanner.LocalHcgfPackages(projectRoot)
                        .ToDictionary(p => p.Name, p => p.Dir, StringComparer.Ordinal);
                    var staged = Regex.Replace(mUpdated, @"(""(com\.hcgf\.[^""]+)""\s*:\s*"")file:[^""]*("")",
                        m => local.TryGetValue(m.Groups[2].Value, out var dir)
                            ? m.Groups[1].Value + "file:" + ToolingJson.Escape(dir) + m.Groups[3].Value
                            : m.Value);
                    File.WriteAllText(shadowManifest, staged, Utf8NoBom);
                    if (!SourceMetadataScanner.LocalHcgfPackages(shadowDir).SequenceEqual(SourceMetadataScanner.LocalHcgfPackages(projectRoot)))
                        throw new InvalidOperationException("Local package resolution changed during shadow upgrade.");
                }

                var histEntry = $"{plan.FromVersion}->{plan.TargetVersion}@{DateTime.UtcNow:yyyyMMdd}";
                ProjectLockManager.GenerateAndWriteAll(
                    shadowDir,
                    profile: null,
                    platforms: null,
                    frameworkVersionOverride: plan.TargetVersion,
                    migrationHistoryEntry: histEntry);

                // Stage 2: Verify shadow copy (lock integrity + 10-dimension Doctor)
                var verifyErrors = ProjectLockManager.VerifyLockIntegrity(shadowDir);
                report.VerificationErrors.AddRange(verifyErrors);
                var doc = ProjectDoctorEngine.RunAll(shadowDir);
                foreach (var f in doc.Findings.Where(x => x.Severity == DoctorSeverity.Error))
                    report.VerificationErrors.Add($"[Doctor/{f.Dimension}] {f.Cause}");

                if (report.VerificationErrors.Count > 0)
                {
                    report.Succeeded = false;
                    report.Summary = $"Shadow upgrade verification failed ({report.VerificationErrors.Count} error(s)); live project left untouched at {plan.FromVersion}.";
                    return report;
                }

                // Promote only the lock, generated checks and any registry version edits.
                if (promotedManifest != null)
                    File.WriteAllText(shadowManifest, promotedManifest, Utf8NoBom);
                foreach (var rel in trackedRelPaths)
                {
                    var stagedFile = Path.Combine(shadowDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(stagedFile)) continue;
                    var liveFile = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(liveFile));
                    File.Copy(stagedFile, liveFile, overwrite: true);
                }

                report.Succeeded = true;
                report.Summary = $"Shadow-verified & promoted upgrade {plan.FromVersion} -> {plan.TargetVersion} cleanly (backup: {txId}).";
                return report;
            }
            catch (Exception ex)
            {
                TransactionalPlanExecutor.RestoreFromBackupDir(projectRoot, backupDir);
                report.VerificationErrors.Add(ex.Message);
                report.Summary = "Upgrade failed and rolled back cleanly: " + ex.Message;
                return report;
            }
            finally
            {
                if (Directory.Exists(shadowDir))
                {
                    try { Directory.Delete(shadowDir, true); } catch { }
                }
            }
        }

        private static void CopyTree(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            foreach (var file in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                var rel = FileOwnershipClassifier.GetRelativePathCompat(srcDir, file);
                var norm = rel.Replace('\\', '/');
                if (norm.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.IndexOf("/Tools/Luban", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                var dst = Path.Combine(dstDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(file, dst, overwrite: true);
            }
        }

        private static bool TryParseVersion(string raw, out Version ver)
        {
            ver = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            var m = SemverRx.Match(raw.Trim());
            if (!m.Success) return false;
            if (!int.TryParse(m.Groups[1].Value, out var major) ||
                !int.TryParse(m.Groups[2].Value, out var minor) ||
                !int.TryParse(m.Groups[3].Value, out var patch)) return false;
            ver = new Version(major, minor, patch);
            return true;
        }
    }
}
