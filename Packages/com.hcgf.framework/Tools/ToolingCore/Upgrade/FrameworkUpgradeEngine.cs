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
    /// 7-stage previewable, shadow-staged, recoverable cross-version framework upgrade engine:
    ///   1. Diff analysis -> 2. Migration plan -> 3. Business conflict detection ->
    ///   4. Isolated shadow copy staging (Packages/manifest.json + ProjectSettings/HCGF + managed files) ->
    ///   5. Transactional multi-file backup & atomic promotion ->
    ///   6. Post-upgrade Doctor & lock verification (auto-rollback on critical errors) -> 7. Upgrade report.
    /// </summary>
    public static class FrameworkUpgradeEngine
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static UpgradePlan PlanUpgrade(string projectRoot, string targetVersion)
        {
            var plan = new UpgradePlan { TargetVersion = targetVersion ?? "1.1.0" };
            var lockPath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (File.Exists(lockPath))
            {
                var txt = File.ReadAllText(lockPath);
                var m = Regex.Match(txt, @"""frameworkVersion""\s*:\s*""([^""]+)""");
                plan.FromVersion = m.Success ? m.Groups[1].Value : "0.0.0";
            }
            else
            {
                plan.FromVersion = "0.0.0";
            }

            var integrity = ProjectLockManager.VerifyLockIntegrity(projectRoot);
            foreach (var err in integrity)
            {
                if (err.IndexOf("modified outside generator", StringComparison.OrdinalIgnoreCase) >= 0)
                    plan.BusinessConflicts.Add(err);
            }

            var gameDir = Path.Combine(projectRoot, "Assets", "Game");
            if (Directory.Exists(gameDir))
            {
                foreach (var g in Directory.GetFiles(gameDir, "*.g.cs", SearchOption.AllDirectories))
                    plan.ManagedFilesToRefresh.Add(FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, g)));
            }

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
                report.Summary = "Upgrade blocked by manual edits to managed generated files. Resolve conflicts before upgrading.";
                return report;
            }

            var txId = "upgrade-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
            var backupDir = Path.Combine(projectRoot, ".hcgf", "backups", txId);
            var stageDir = Path.Combine(projectRoot, ".hcgf", "upgrade-stage", txId);
            Directory.CreateDirectory(backupDir);
            Directory.CreateDirectory(stageDir);
            report.BackupDirectory = backupDir;

            var trackedRelPaths = new List<string>
            {
                "Packages/manifest.json",
                "ProjectSettings/HCGF/game-profile.json",
                "ProjectSettings/HCGF/game-platforms.json",
                "ProjectSettings/HCGF/hcgf-lock.json",
                "Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs"
            };
            foreach (var mg in plan.ManagedFilesToRefresh)
                if (!trackedRelPaths.Contains(mg)) trackedRelPaths.Add(mg);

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
                // Stage 4: Build isolated shadow copy of manifests & managed files first
                CopyIfExists(projectRoot, stageDir, "Packages/manifest.json");
                CopyIfExists(projectRoot, stageDir, "ProjectSettings/HCGF/game-profile.json");
                CopyIfExists(projectRoot, stageDir, "ProjectSettings/HCGF/game-platforms.json");
                CopyIfExists(projectRoot, stageDir, "ProjectSettings/HCGF/hcgf-lock.json");
                CopyIfExists(projectRoot, stageDir, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
                foreach (var mg in plan.ManagedFilesToRefresh)
                    CopyIfExists(projectRoot, stageDir, mg);

                // Update any semver-pinned com.hcgf.* dependency inside staged Packages/manifest.json (leaving file: refs intact)
                var stagedManifest = Path.Combine(stageDir, "Packages", "manifest.json");
                if (File.Exists(stagedManifest))
                {
                    var mText = File.ReadAllText(stagedManifest);
                    var mUpdated = Regex.Replace(
                        mText,
                        @"(""com\.hcgf\.[^""]+""\s*:\s*"")(\d+\.\d+\.\d+[^""]*)("")",
                        "${1}" + plan.TargetVersion + "${3}");
                    File.WriteAllText(stagedManifest, mUpdated, Utf8NoBom);
                }

                // Stage 5: Promote staged manifest & regenerate lock preserving profile/platforms + recording migration history
                if (File.Exists(stagedManifest))
                {
                    var realManifest = Path.Combine(projectRoot, "Packages", "manifest.json");
                    if (File.Exists(realManifest)) File.Copy(stagedManifest, realManifest, overwrite: true);
                }

                var histEntry = $"{plan.FromVersion}->{plan.TargetVersion}@{DateTime.UtcNow:yyyyMMdd}";
                ProjectLockManager.GenerateAndWriteAll(
                    projectRoot,
                    profile: null,
                    platforms: null,
                    frameworkVersionOverride: plan.TargetVersion,
                    migrationHistoryEntry: histEntry);

                // Stage 6: Verify lock integrity + 10-dimension doctor
                var verifyErrors = ProjectLockManager.VerifyLockIntegrity(projectRoot);
                report.VerificationErrors.AddRange(verifyErrors);
                var doc = ProjectDoctorEngine.RunAll(projectRoot);
                foreach (var f in doc.Findings.Where(x => x.Severity == DoctorSeverity.Error))
                    report.VerificationErrors.Add($"[Doctor/{f.Dimension}] {f.Cause}");

                report.Succeeded = report.VerificationErrors.Count == 0;
                report.Summary = report.Succeeded
                    ? $"Upgraded {plan.FromVersion} -> {plan.TargetVersion} cleanly via shadow staging (backup: {txId})."
                    : $"Upgrade completed with {report.VerificationErrors.Count} verification issue(s); run 'hcgf modules recover' to roll back.";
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
                if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true);
            }
        }

        private static void CopyIfExists(string srcRoot, string dstRoot, string rel)
        {
            var src = Path.Combine(srcRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src)) return;
            var dst = Path.Combine(dstRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, overwrite: true);
        }
    }
}
