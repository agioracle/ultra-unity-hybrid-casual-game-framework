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
    /// Preserves platform #if/#elif/#else/#endif blocks in CompositionSelection.g.cs and emits compilable global::... typeofs.
    /// </summary>
    public static class TransactionalPlanExecutor
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly Regex SelectProviderLineRx = new Regex(
            @"^\s*\[assembly:\s*HcgfSelectProvider\(\s*typeof\(\s*([^\)]+?)\s*\)\s*,\s*""([^""]+)""(?:\s*,\s*(-?\d+))?\s*\)\s*\]\s*$",
            RegexOptions.Compiled);
        private static readonly Regex DeactivateLineRx = new Regex(
            @"^\s*\[assembly:\s*HcgfDeactivateModule\(\s*""([^""]+)""\s*\)\s*\]\s*$",
            RegexOptions.Compiled);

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
                "Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs",
                "ProjectSettings/HCGF/game-profile.json",
                "ProjectSettings/HCGF/game-platforms.json",
                "ProjectSettings/HCGF/hcgf-lock.json"
            };
            if (plan.AddedManifestPackages.Count > 0 || plan.RemovedManifestPackages.Count > 0)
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

                if (plan.AddedManifestPackages.Count > 0 || plan.RemovedManifestPackages.Count > 0)
                {
                    UpdatePackagesManifest(projectRoot, plan.AddedManifestPackages, plan.RemovedManifestPackages);
                    res.ModifiedFiles.Add("Packages/manifest.json");
                }

                if (plan.DeactivatedModules.Count > 0 || plan.ReactivatedModules.Count > 0 ||
                    plan.RemovedModules.Count > 0 || plan.UpdatedProviderSelections.Count > 0)
                {
                    UpdateCompositionSelection(projectRoot, plan);
                    res.ModifiedFiles.Add("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                }

                // Sync game-profile.json SelectedModules cleanly with active modules while preserving GameId/DisplayName/Preset/ConfigSource
                var existingProfile = ProjectLockManager.ReadProfile(projectRoot);
                if (plan.AddedManifestPackages.Count > 0 || plan.RemovedManifestPackages.Count > 0)
                {
                    // Persist only explicitly installed module sources. The ordinary
                    // scanner reads this allowlist before resolving the new lock.
                    existingProfile ??= new GameProfileManifest();
                    var tracked = new SortedSet<string>(existingProfile.LocalModulePackages, StringComparer.Ordinal);
                    tracked.ExceptWith(plan.RemovedManifestPackages);
                    foreach (var pair in plan.AddedManifestPackages)
                        if (!pair.Key.StartsWith("com.hcgf.", StringComparison.Ordinal) &&
                            pair.Value.StartsWith("file:", StringComparison.Ordinal))
                            tracked.Add(pair.Key);
                    existingProfile.LocalModulePackages = tracked.ToList();
                    var profilePath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "game-profile.json");
                    Directory.CreateDirectory(Path.GetDirectoryName(profilePath));
                    File.WriteAllText(profilePath, ProjectLockManager.SerializeProfile(existingProfile), Utf8NoBom);
                }
                if (existingProfile != null)
                {
                    var selected = new HashSet<string>(existingProfile.SelectedModules ?? new List<string>(), StringComparer.Ordinal);
                    foreach (var m in plan.AddedModules) selected.Add(m);
                    foreach (var m in plan.ReactivatedModules) selected.Add(m);
                    foreach (var m in plan.DeactivatedModules) selected.Remove(m);
                    foreach (var m in plan.RemovedModules) selected.Remove(m);
                    existingProfile.SelectedModules = selected.OrderBy(x => x, StringComparer.Ordinal).ToList();
                    ProjectLockManager.GenerateAndWriteAll(projectRoot, existingProfile, null);
                }
                else
                {
                    ProjectLockManager.GenerateAndWriteAll(projectRoot);
                }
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

            // Module and upgrade transactions share this directory. Compare the
            // UTC timestamp first so an older "upgrade-" never wins by prefix.
            var dirs = Directory.GetDirectories(backupsRoot).OrderByDescending(d =>
            {
                var id = Path.GetFileName(d);
                return id.StartsWith("upgrade-", StringComparison.Ordinal) ? id.Substring("upgrade-".Length) : id;
            }, StringComparer.Ordinal).ToArray();
            if (dirs.Length == 0)
            {
                res.Error = "No backup transactions available to recover.";
                return res;
            }

            var latest = dirs[0];
            if (!File.Exists(Path.Combine(latest, "backup-manifest.txt")))
            {
                res.Error = "Latest transaction has no backup manifest.";
                return res;
            }
            res.TransactionId = Path.GetFileName(latest);
            res.BackupDirectory = latest;
            RestoreFromBackupDir(projectRoot, latest);
            res.Succeeded = true;
            return res;
        }

        internal static void RestoreFromBackupDir(string projectRoot, string backupDir)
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

        /// <summary>Generate conditional assembly selections for a disposable development player project.</summary>
        public static void ConfigureMiniGameDevelopmentPlayer(string projectRoot, string platform, bool useLocalCloud = false, bool usePlatformAds = false)
        {
            if (platform != "WeChat" && platform != "Douyin") throw new ArgumentOutOfRangeException(nameof(platform));
            var key = platform.ToLowerInvariant();
            var symbol = platform.ToUpperInvariant() + "_MINIGAME";
            var target = Path.Combine(projectRoot, "Assets/Game/Bootstrap/Generated/MiniGameDevelopment.g.cs");
            var code = new StringBuilder();
            code.AppendLine("// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />");
            code.AppendLine("#if !UNITY_EDITOR && DEVELOPMENT_BUILD && " + symbol);
            code.AppendLine("using HCGF.Contracts.Modules;");
            void Select(string contract, string id)
                => code.AppendLine($"[assembly: HcgfSelectProvider(typeof(global::HCGF.Contracts.{contract}), \"{id}\", 0)]");
            Select("Save.ISaveBucketStore", "hcgf.save." + key);
            Select("Platform.IPlatformService", "hcgf.platform." + key);
            Select("Platform.IHapticsDriver", "hcgf.haptics.driver." + key);
            if (platform == "Douyin")
            {
                Select("Platform.IGameRecorderService", "hcgf.recorder.douyin");
                Select("Platform.ISidebarService", "hcgf.sidebar.douyin");
            }
            Select("Monetization.IAdMediationProvider", usePlatformAds ? "hcgf.ads." + key : "hcgf.monetization.ads.sim");
            Select("Monetization.IPurchaseChannel", "hcgf.monetization.iap.channel.sim");
            Select("Monetization.IPurchaseVerificationGateway", "hcgf.monetization.iap.gateway.sim");
            Select("CloudSave.ICloudSaveTransport", useLocalCloud ? "hcgf.online.cloud.http" : "hcgf.online.cloud.sim");
            code.AppendLine("#endif");
            UpdateBootstrapAsmdef(projectRoot, new List<string> { "HCGF.Platform", $"HCGF.Adapter.{platform}.Bridge" },
                new List<string> { platform == "WeChat" ? "HCGF.Adapter.Douyin.Bridge" : "HCGF.Adapter.WeChat.Bridge" });
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllText(target, code.ToString(), Utf8NoBom);
        }

        internal static void UpdateBootstrapAsmdef(string projectRoot, List<string> toAdd, List<string> toRemove)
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

            var updated = Regex.Replace(text, @"""references""\s*:\s*\[[^\]]*\]", _ => formatted.ToString(), RegexOptions.Singleline);
            File.WriteAllText(path, updated, Utf8NoBom);
        }

        private static void UpdatePackagesManifest(string projectRoot, Dictionary<string, string> addedPackages, List<string> removedPackages)
        {
            var path = Path.Combine(projectRoot, "Packages", "manifest.json");
            if (!File.Exists(path)) throw new FileNotFoundException("Packages/manifest.json missing.", path);
            var text = File.ReadAllText(path);

            if (removedPackages != null)
            {
                foreach (var pkg in removedPackages)
                {
                    // Remove line with optional trailing comma, or leading comma if last entry
                    text = Regex.Replace(text, $@"[ \t]*""{Regex.Escape(pkg)}""\s*:\s*""[^""]*""\s*,\r?\n?", string.Empty);
                    text = Regex.Replace(text, $@",\s*\r?\n?[ \t]*""{Regex.Escape(pkg)}""\s*:\s*""[^""]*""", string.Empty);
                    text = Regex.Replace(text, $@"[ \t]*""{Regex.Escape(pkg)}""\s*:\s*""[^""]*""\s*", string.Empty);
                }
            }

            foreach (var kv in addedPackages)
            {
                var pattern = "\"" + Regex.Escape(kv.Key) + "\"\\s*:\\s*\"[^\"]+\"";
                var repl = $"\"{kv.Key}\": \"{kv.Value}\"";
                if (Regex.IsMatch(text, pattern))
                {
                    text = Regex.Replace(text, pattern, _ => repl);
                    continue;
                }
                var depIdx = text.IndexOf("\"dependencies\"", StringComparison.Ordinal);
                var openBrace = depIdx >= 0 ? text.IndexOf('{', depIdx) : -1;
                if (openBrace < 0) throw new InvalidOperationException("Malformed Packages/manifest.json (missing dependencies object).");
                var probe = openBrace + 1;
                while (probe < text.Length && char.IsWhiteSpace(text[probe])) probe++;
                var isEmptyDeps = probe < text.Length && text[probe] == '}';
                var insert = isEmptyDeps
                    ? $"\n    \"{kv.Key}\": \"{kv.Value}\"\n  "
                    : $"\n    \"{kv.Key}\": \"{kv.Value}\",";
                text = text.Insert(openBrace + 1, insert);
            }

            File.WriteAllText(path, text, Utf8NoBom);
        }

        private static void UpdateCompositionSelection(string projectRoot, ModuleMutationPlan plan)
        {
            var path = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Generated", "CompositionSelection.g.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            var preservedUsings = new SortedSet<string>(StringComparer.Ordinal) { "using HCGF.Contracts.Modules;" };
            var preservedConditionalBlocks = new List<string>();
            var existingDeactivated = new SortedSet<string>(StringComparer.Ordinal);
            // Key by ShortTypeName so replacing IAdMediationProvider with global::HCGF.Contracts.Monetization.IAdMediationProvider never duplicates!
            const string switchMarker = " // hcgf switch-provider";
            var selections = new SortedDictionary<string, (string FullType, string ProviderId, int Priority, string Condition)>(StringComparer.Ordinal);

            if (File.Exists(path))
            {
                var lines = File.ReadAllLines(path);
                var condDepth = 0;
                var currentBlock = new StringBuilder();

                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    var trimmed = line.Trim();
                    string condition = null;
                    // Only unwrap the three-line blocks owned by switch-provider. Preserve user and template branches.
                    if (condDepth == 0 && trimmed.StartsWith("#if ", StringComparison.Ordinal) &&
                        trimmed.EndsWith(switchMarker, StringComparison.Ordinal) && i + 2 < lines.Length &&
                        SelectProviderLineRx.IsMatch(lines[i + 1]) && lines[i + 2].Trim() == "#endif")
                    {
                        condition = trimmed.Substring(4, trimmed.Length - 4 - switchMarker.Length);
                        line = lines[i + 1];
                        trimmed = line.Trim();
                        i += 2;
                    }

                    if (trimmed.StartsWith("#if", StringComparison.Ordinal))
                    {
                        condDepth++;
                        currentBlock.AppendLine(line);
                        continue;
                    }
                    if (condDepth > 0)
                    {
                        currentBlock.AppendLine(line);
                        if (trimmed.StartsWith("#endif", StringComparison.Ordinal))
                        {
                            condDepth--;
                            if (condDepth == 0)
                            {
                                preservedConditionalBlocks.Add(currentBlock.ToString().TrimEnd());
                                currentBlock.Clear();
                            }
                        }
                        continue;
                    }

                    if (trimmed.StartsWith("using ", StringComparison.Ordinal) && trimmed.EndsWith(";", StringComparison.Ordinal))
                    {
                        preservedUsings.Add(trimmed);
                        continue;
                    }

                    var dm = DeactivateLineRx.Match(line);
                    if (dm.Success)
                    {
                        existingDeactivated.Add(dm.Groups[1].Value.Trim());
                        continue;
                    }

                    var sm = SelectProviderLineRx.Match(line);
                    if (sm.Success)
                    {
                        var typeExpr = sm.Groups[1].Value.Trim();
                        var provId = sm.Groups[2].Value.Trim();
                        var prio = sm.Groups[3].Success && int.TryParse(sm.Groups[3].Value, out var parsedPrio) ? parsedPrio : -10;
                        selections[ModuleCatalogDiscovery.ShortTypeName(typeExpr)] = (typeExpr, provId, prio, condition);
                    }
                }
            }

            foreach (var rem in plan.RemovedModules) existingDeactivated.Remove(rem);
            foreach (var d in plan.DeactivatedModules) existingDeactivated.Add(d);
            foreach (var r in plan.ReactivatedModules) existingDeactivated.Remove(r);
            foreach (var kv in plan.UpdatedProviderSelections)
            {
                var shortKey = ModuleCatalogDiscovery.ShortTypeName(kv.Key);
                // Priority -10 guarantees explicit switch-provider overrides any default priority-0 #if platform selection
                selections[shortKey] = (kv.Key, kv.Value, -10, plan.PlayerCondition);
            }

            var sb = new StringBuilder(512);
            sb.AppendLine("// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />");
            foreach (var u in preservedUsings)
                sb.AppendLine(u);
            sb.AppendLine();
            sb.AppendLine("[assembly: HcgfBootstrapAssembly]");

            if (preservedConditionalBlocks.Count > 0)
            {
                sb.AppendLine();
                foreach (var block in preservedConditionalBlocks)
                    sb.AppendLine(block);
            }

            foreach (var kv in selections)
            {
                if (kv.Value.Condition != null)
                    sb.AppendLine("#if " + kv.Value.Condition + switchMarker);
                sb.AppendLine($"[assembly: HcgfSelectProvider(typeof({kv.Value.FullType}), \"{kv.Value.ProviderId}\", {kv.Value.Priority})]");
                if (kv.Value.Condition != null) sb.AppendLine("#endif");
            }
            foreach (var id in existingDeactivated)
                sb.AppendLine($"[assembly: HcgfDeactivateModule(\"{id}\")]");

            File.WriteAllText(path, sb.ToString(), Utf8NoBom);
        }
    }
}
