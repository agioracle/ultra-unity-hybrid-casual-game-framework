using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HCGF.Tooling.Core.Modules
{
    public sealed class ExecutionResult
    {
        public bool Succeeded { get; set; }
        public string TransactionId { get; set; } = string.Empty;
        public string BackupDirectory { get; set; } = string.Empty;
        public List<string> ModifiedFiles { get; } = new List<string>();
        public string Error { get; set; } = string.Empty;
    }

    /// <summary>
    /// Preview-token gated transactional applier with automatic .hcgf/backups snapshot & one-command recovery.
    /// </summary>
    public static class TransactionalPlanExecutor
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ExecutionResult Apply(string projectRoot, ModuleMutationPlan plan, string expectedPreviewToken)
        {
            var res = new ExecutionResult();
            if (plan == null || !plan.CanApply)
            {
                res.Error = plan == null ? "Plan is null." : "Plan has blockers: " + string.Join("; ", plan.Blockers);
                return res;
            }
            if (!string.Equals(plan.PreviewToken, expectedPreviewToken, StringComparison.Ordinal))
            {
                res.Error = $"Preview token mismatch (expected '{plan.PreviewToken}', supplied '{expectedPreviewToken}'). Re-preview before applying.";
                return res;
            }

            var txId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + plan.PreviewToken;
            var backupDir = Path.Combine(projectRoot, ".hcgf", "backups", txId);
            Directory.CreateDirectory(backupDir);
            res.TransactionId = txId;
            res.BackupDirectory = backupDir;

            var touchedRelPaths = new List<string>
            {
                "Assets/Game/Bootstrap/Game.Bootstrap.asmdef",
                "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs",
                "ProjectSettings/HCGF/game-profile.json",
                "ProjectSettings/HCGF/game-platforms.json",
                "ProjectSettings/HCGF/hcgf-lock.json"
            };
            if (plan.AddedManifestPackages.Count > 0)
                touchedRelPaths.Add("Packages/manifest.json");

            var backupRecords = new List<string>();
            foreach (var rel in touchedRelPaths)
            {
                var src = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(src))
                {
                    var dst = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, overwrite: true);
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
                if (plan.AddedAssemblyRefs.Count > 0 || plan.RemovedAssemblyRefs.Count > 0)
                {
                    UpdateBootstrapAsmdef(projectRoot, plan.AddedAssemblyRefs, plan.RemovedAssemblyRefs);
                    res.ModifiedFiles.Add("Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
                }

                if (plan.AddedManifestPackages.Count > 0)
                {
                    UpdatePackagesManifest(projectRoot, plan.AddedManifestPackages);
                    res.ModifiedFiles.Add("Packages/manifest.json");
                }

                if (plan.DeactivatedModules.Count > 0 || plan.ReactivatedModules.Count > 0 ||
                    plan.RemovedModules.Count > 0 || plan.UpdatedProviderSelections.Count > 0)
                {
                    UpdateCompositionSelection(projectRoot, plan);
                    res.ModifiedFiles.Add("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                }

                // Always refresh ProjectSettings/HCGF lock manifests to keep SHA-256 digests in sync
                ProjectLockManager.GenerateAndWriteAll(projectRoot);
                res.ModifiedFiles.Add("ProjectSettings/HCGF/hcgf-lock.json");

                res.Succeeded = true;
                return res;
            }
            catch (Exception ex)
            {
                RestoreFromBackupDir(projectRoot, backupDir);
                res.Succeeded = false;
                res.Error = "Transaction failed and rolled back cleanly: " + ex.Message;
                return res;
            }
        }

        public static ExecutionResult RecoverLatest(string projectRoot)
        {
            var res = new ExecutionResult();
            var backupsRoot = Path.Combine(projectRoot, ".hcgf", "backups");
            if (!Directory.Exists(backupsRoot))
            {
                res.Error = "No .hcgf/backups directory found.";
                return res;
            }

            var dirs = Directory.GetDirectories(backupsRoot).OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).ToArray();
            if (dirs.Length == 0)
            {
                res.Error = "No backup transactions available to recover.";
                return res;
            }

            var latest = dirs[0];
            res.TransactionId = Path.GetFileName(latest);
            res.BackupDirectory = latest;
            RestoreFromBackupDir(projectRoot, latest);
            res.Succeeded = true;
            return res;
        }

        private static void RestoreFromBackupDir(string projectRoot, string backupDir)
        {
            var manifest = Path.Combine(backupDir, "backup-manifest.txt");
            if (!File.Exists(manifest)) return;
            foreach (var line in File.ReadAllLines(manifest))
            {
                var sep = line.IndexOf('|');
                if (sep <= 0) continue;
                var kind = line.Substring(0, sep);
                var rel = line.Substring(sep + 1);
                var dst = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                if (kind == "EXISTS")
                {
                    var bak = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(bak))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(bak, dst, overwrite: true);
                    }
                }
                else if (kind == "ABSENT" && File.Exists(dst))
                {
                    File.Delete(dst);
                }
            }
        }

        private static void UpdateBootstrapAsmdef(string projectRoot, List<string> toAdd, List<string> toRemove)
        {
            var path = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef");
            if (!File.Exists(path)) throw new FileNotFoundException("Game.Bootstrap.asmdef missing.", path);
            var text = File.ReadAllText(path);

            var refs = ModuleCatalogDiscovery.ParseJsonStringArray(text, "references");
            foreach (var a in toAdd)
                if (!refs.Contains(a)) refs.Add(a);
            foreach (var r in toRemove)
                refs.Remove(r);

            var formatted = new StringBuilder();
            formatted.AppendLine("\"references\": [");
            for (var i = 0; i < refs.Count; i++)
            {
                var comma = i < refs.Count - 1 ? "," : "";
                formatted.AppendLine($"    \"{refs[i]}\"{comma}");
            }
            formatted.Append("  ]");

            var updated = Regex.Replace(text, @"""references""\s*:\s*\[[^\]]*\]", formatted.ToString(), RegexOptions.Singleline);
            File.WriteAllText(path, updated, Utf8NoBom);
        }

        private static void UpdatePackagesManifest(string projectRoot, Dictionary<string, string> addedPackages)
        {
            var path = Path.Combine(projectRoot, "Packages", "manifest.json");
            if (!File.Exists(path)) throw new FileNotFoundException("Packages/manifest.json missing.", path);
            var text = File.ReadAllText(path);

            foreach (var kv in addedPackages)
            {
                if (text.IndexOf("\"" + kv.Key + "\"", StringComparison.Ordinal) >= 0) continue;
                var depIdx = text.IndexOf("\"dependencies\"", StringComparison.Ordinal);
                var openBrace = depIdx >= 0 ? text.IndexOf('{', depIdx) : -1;
                if (openBrace < 0) throw new InvalidOperationException("Malformed Packages/manifest.json (missing dependencies object).");
                var insert = $"\n    \"{kv.Key}\": \"{kv.Value}\",";
                text = text.Insert(openBrace + 1, insert);
            }

            File.WriteAllText(path, text, Utf8NoBom);
        }

        private static void UpdateCompositionSelection(string projectRoot, ModuleMutationPlan plan)
        {
            var path = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Generated", "CompositionSelection.g.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            var existingDeactivated = new SortedSet<string>(StringComparer.Ordinal);
            var existingSelections = new SortedDictionary<string, string>(StringComparer.Ordinal);

            if (File.Exists(path))
            {
                var old = File.ReadAllText(path);
                foreach (Match m in Regex.Matches(old, @"\[assembly:\s*HcgfDeactivateModule\(\s*""([^""]+)"""))
                    existingDeactivated.Add(m.Groups[1].Value.Trim());
                foreach (Match m in Regex.Matches(old, @"\[assembly:\s*HcgfSelectProvider\(\s*typeof\(\s*([^\)]+?)\s*\)\s*,\s*""([^""]+)"""))
                    existingSelections[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim();
            }

            foreach (var d in plan.DeactivatedModules) existingDeactivated.Add(d);
            foreach (var r in plan.ReactivatedModules) existingDeactivated.Remove(r);
            foreach (var rem in plan.RemovedModules) existingDeactivated.Remove(rem);
            foreach (var kv in plan.UpdatedProviderSelections) existingSelections[kv.Key] = kv.Value;

            var sb = new StringBuilder(512);
            sb.AppendLine("// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />");
            sb.AppendLine("using HCGF.Contracts.Modules;");
            sb.AppendLine();
            sb.AppendLine("[assembly: HcgfBootstrapAssembly]");
            foreach (var kv in existingSelections)
                sb.AppendLine($"[assembly: HcgfSelectProvider(typeof({kv.Key}), \"{kv.Value}\")]");
            foreach (var id in existingDeactivated)
                sb.AppendLine($"[assembly: HcgfDeactivateModule(\"{id}\")]");

            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }
    }
}
