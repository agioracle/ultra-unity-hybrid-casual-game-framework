using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;
using HCGF.Tooling.Core.Scaffolding;
using HCGF.Tooling.Core.Upgrade;

namespace HCGF.Cli
{
    /// <summary>
    /// Unified Pure-C# Headless CLI sharing 100% identical HCGF.Tooling.Core source with Unity Studio.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var projectRoot = ResolveProjectRoot(args);
            var positional = CollectPositionalArgs(args);
            var cmd = positional.Count > 0 ? positional[0].ToLowerInvariant() : "help";
            var helpRequested = Array.Exists(args, a =>
                string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase));

            if (helpRequested)
            {
                PrintCommandHelp(cmd);
                return 0;
            }

            switch (cmd)
            {
                case "lock":
                    return RunLock(projectRoot, args);
                case "ownership":
                    return RunOwnership(projectRoot);
                case "scan":
                    return RunScan(projectRoot);
                case "modules":
                    return RunModules(projectRoot, args, positional);
                case "config":
                    return RunConfig(projectRoot, args, positional);
                case "create-game":
                    return RunCreateGame(projectRoot, args, positional);
                case "create-feature":
                    return RunCreateFeature(projectRoot, args, positional);
                case "stage":
                    return RunStageUpgrade(projectRoot, args, positional);
                case "doctor":
                    return RunDoctor(projectRoot, args);
                case "platform":
                    return RunPlatform(projectRoot, args, positional);
                case "upgrade":
                    return RunUpgrade(projectRoot, args, positional);
                case "save":
                    return RunSave(positional);
                default:
                    Console.WriteLine("Usage: hcgf <lock | ownership | scan | modules | config | create-game | create-feature | stage | doctor | platform | upgrade | save> [--project <path>]");
                    return 0;
            }
        }

        private static int RunLock(string root, string[] args)
        {
            var generate = Array.Exists(args, a => string.Equals(a, "--generate", StringComparison.OrdinalIgnoreCase));
            if (generate)
            {
                HcgfLockManifest m;
                try { m = ProjectLockManager.GenerateAndWriteAll(root); }
                catch (InvalidDataException ex)
                {
                    Console.WriteLine("[FAIL] " + ex.Message);
                    return 1;
                }
                Console.WriteLine($"[OK] Generated ProjectSettings/HCGF manifests (modules={m.ResolvedModules.Count}, managed={m.ManagedGeneratedFiles.Count}, saveSchemas={m.SaveSchemas.Count}).");
                return 0;
            }

            var errors = ProjectLockManager.VerifyLockIntegrity(root);
            if (errors.Count > 0)
            {
                foreach (var e in errors) Console.WriteLine("[FAIL] " + e);
                return 1;
            }
            Console.WriteLine("[OK] ProjectSettings/HCGF lock & file ownership integrity verified.");
            return 0;
        }

        private static int RunOwnership(string root)
        {
            var issues = FileOwnershipClassifier.AuditGeneratedFiles(root);
            if (issues.Count > 0)
            {
                foreach (var i in issues) Console.WriteLine("[FAIL] " + i);
                return 1;
            }
            Console.WriteLine("[OK] 8-class file ownership audit passed (0 issues).");
            return 0;
        }

        private static int RunScan(string root)
        {
            var mods = SourceMetadataScanner.ScanModules(root);
            var provs = SourceMetadataScanner.ScanProviders(root);
            Console.WriteLine($"Discovered {mods.Count} module(s), {provs.Count} provider(s):");
            foreach (var m in mods)
                Console.WriteLine($"  [Module] {m.Id} ({m.DisplayName}) requires=[{string.Join(",", m.Requires)}] provides=[{string.Join(",", m.Provides)}]");
            foreach (var p in provs)
                Console.WriteLine($"  [Provider] {p.ContractName} -> {p.ProviderId} ({p.Kind})");
            return 0;
        }

        private static int RunModules(string root, string[] args, List<string> pos)
        {
            var sub = pos.Count > 1 ? pos[1].ToLowerInvariant() : "list";
            var extraRoots = CollectOptionValues(args, "--extra-root");
            var applyToken = GetOptionValue(args, "--apply-token");
            var confirmData = Array.Exists(args, a => string.Equals(a, "--confirm-data-impact", StringComparison.OrdinalIgnoreCase));

            if (sub == "list")
            {
                var snap = ModuleCatalogDiscovery.Discover(root, extraRoots);
                Console.WriteLine($"Discovered {snap.Modules.Count} module(s), {snap.Providers.Count} provider(s):");
                foreach (var m in snap.Modules)
                    Console.WriteLine($"  [{m.State,-11}] {m.Id} ({m.AssemblyName}) pkg={m.PackageName}@{m.PackageVersion}");
                foreach (var p in snap.Providers)
                    Console.WriteLine($"  [Provider   ] {p.ContractName} -> {p.ProviderId} ({p.Kind}, asm={p.AssemblyName})");
                return 0;
            }

            if (sub == "recover")
            {
                var rec = TransactionalPlanExecutor.RecoverLatest(root);
                if (!rec.Succeeded)
                {
                    Console.WriteLine("[FAIL] " + rec.Error);
                    return 1;
                }
                Console.WriteLine($"[OK] Recovered transaction {rec.TransactionId}.");
                return 0;
            }

            ModuleMutationPlan plan = null;
            if (sub == "install" && pos.Count > 2)
                plan = ModulePlanEngine.PlanInstall(root, new[] { pos[2] }, extraRoots);
            else if (sub == "switch-provider" && pos.Count > 3)
                plan = ModulePlanEngine.PlanSwitchProvider(root, pos[2], pos[3], extraRoots);
            else if (sub == "deactivate" && pos.Count > 2)
                plan = ModulePlanEngine.PlanDeactivate(root, pos[2], extraRoots);
            else if (sub == "remove" && pos.Count > 2)
                plan = ModulePlanEngine.PlanRemove(root, pos[2], confirmData, extraRoots);
            else if (sub == "upgrade" && pos.Count > 3)
                plan = ModulePlanEngine.PlanUpgradeModule(root, pos[2], pos[3], extraRoots);
            else
            {
                Console.WriteLine("Usage: hcgf modules <list | install <id> | switch-provider <contract> <providerId> | deactivate <id> | remove <id> [--confirm-data-impact] | upgrade <id> <version> | recover> [--extra-root <dir>] [--apply-token <token>]");
                return 2;
            }

            Console.WriteLine(plan.ComputeCanonicalSummary().TrimEnd());
            foreach (var w in plan.Warnings) Console.WriteLine("  [WARN] " + w);
            foreach (var b in plan.Blockers) Console.WriteLine("  [BLOCK] " + b);

            if (!plan.CanApply)
                return 1;

            Console.WriteLine($"  [PREVIEW TOKEN] {plan.PreviewToken}");
            if (!string.IsNullOrEmpty(applyToken))
            {
                var exec = TransactionalPlanExecutor.Apply(root, plan, applyToken);
                if (!exec.Succeeded)
                {
                    Console.WriteLine("[FAIL] " + exec.Error);
                    return 1;
                }
                Console.WriteLine($"[OK] Applied transaction {exec.TransactionId} ({exec.ModifiedFiles.Count} files updated).");
            }
            return 0;
        }

        private static int RunConfig(string root, string[] args, List<string> pos)
        {
            var sub = pos.Count > 1 ? pos[1].ToLowerInvariant() : "check";
            var checkOnly = sub == "check" || Array.Exists(args, a => string.Equals(a, "--check", StringComparison.OrdinalIgnoreCase));
            var target = string.Equals(GetOptionValue(args, "--target"), "server", StringComparison.OrdinalIgnoreCase)
                ? ConfigProjectionTarget.Server
                : ConfigProjectionTarget.Client;
            var res = ConfigPipelineEngine.Export(root, target, checkOnly);
            foreach (var w in res.Warnings) Console.WriteLine("  [WARN] " + w);
            foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
            if (!res.Succeeded) return 1;
            Console.WriteLine($"[OK] ConfigPipeline ({res.SourceKind}, checkOnly={checkOnly}): {res.GeneratedFiles.Count} file(s).");
            return 0;
        }

        private static int RunCreateGame(string root, string[] args, List<string> pos)
        {
            if (!Enum.TryParse<GamePresetKind>(GetOptionValue(args, "--preset") ?? "Casual", true, out var preset) ||
                !Enum.IsDefined(typeof(GamePresetKind), preset) ||
                !Enum.TryParse<ConfigSourceKind>(GetOptionValue(args, "--config") ?? "Json", true, out var config) ||
                !Enum.IsDefined(typeof(ConfigSourceKind), config) ||
                ValueFlags.Contains(args[args.Length - 1]))
            {
                Console.WriteLine("[FAIL] Expected --preset Minimal|Casual|Iaa|Hybrid|Custom and --config None|Json|Luban.");
                return 2;
            }
            var req = new CreateGameRequest
            {
                GameId = pos.Count > 1 ? pos[1] : "com.studio.game",
                DisplayName = pos.Count > 2 ? pos[2] : "New HCGF Game",
                Preset = preset,
                ConfigSource = config
            };
            var templates = Path.Combine(root, "Tools", "Templates", "ConfigSource");
            if (!Directory.Exists(templates))
                templates = Path.Combine(ResolveProjectRoot(Array.Empty<string>()), "Tools", "Templates", "ConfigSource");
            var res = GameScaffoldingEngine.ApplyCreateGame(root, req, templates);
            foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
            if (!res.Succeeded) return 1;
            Console.WriteLine($"[OK] Created game '{req.GameId}' ({req.Preset}, config={req.ConfigSource}, files={res.CreatedFiles.Count}).");
            Console.WriteLine("Next steps:");
            if (req.ConfigSource != ConfigSourceKind.None)
                Console.WriteLine($"  1. Export config tables: hcgf config export --project \"{root}\"");
            Console.WriteLine($"  2. Ensure platform profiles exist under Assets/Settings/Platforms/ (copy from host template if starting from a blank folder).");
            Console.WriteLine($"  3. Verify project health: hcgf doctor --project \"{root}\"");
            return 0;
        }

        private static void PrintCommandHelp(string cmd)
        {
            switch (cmd)
            {
                case "create-game":
                    Console.WriteLine("Usage: hcgf create-game [gameId] [displayName] [--preset Minimal|Prototype|Casual|Iaa|Hybrid|Custom] [--config None|Json|Luban] [--project <path>]");
                    break;
                case "create-feature":
                    Console.WriteLine("Usage: hcgf create-feature <PascalFeatureName> [--with-ui] [--with-save] [--project <path>]");
                    break;
                case "stage":
                    Console.WriteLine("Usage: hcgf stage <plan | apply> <Prototype|Iaa|Hybrid> [--apply-token <token>] [--project <path>]");
                    break;
                case "modules":
                    Console.WriteLine("Usage: hcgf modules <list | install <id> | switch-provider <contract> <providerId> | deactivate <id> | remove <id> [--confirm-data-impact] | upgrade <id> <version> | recover> [--extra-root <dir>] [--apply-token <token>] [--project <path>]");
                    break;
                case "doctor":
                    Console.WriteLine("Usage: hcgf doctor [--release] [--fix] [--project <path>]");
                    break;
                case "config":
                    Console.WriteLine("Usage: hcgf config <check | export> [--target client|server] [--project <path>]");
                    break;
                case "platform":
                    Console.WriteLine("Usage: hcgf platform <validate | sync <gameSlug> <Android|iOS|WeChatMiniGame|DouyinMiniGame>> [--project <path>]");
                    break;
                case "lock":
                    Console.WriteLine("Usage: hcgf lock [--generate | --verify] [--project <path>]");
                    break;
                case "upgrade":
                    Console.WriteLine("Usage: hcgf upgrade <plan | apply> [targetVersion] [--project <path>]");
                    break;
                default:
                    Console.WriteLine("Usage: hcgf <lock | ownership | scan | modules | config | create-game | create-feature | doctor | platform | upgrade> [--project <path>] [--help]");
                    break;
            }
        }

        private static int RunCreateFeature(string root, string[] args, List<string> pos)
        {
            if (pos.Count < 2)
            {
                Console.WriteLine("Usage: hcgf create-feature <PascalFeatureName> [--with-ui] [--with-save]");
                return 2;
            }
            var withUi = Array.Exists(args, a => string.Equals(a, "--with-ui", StringComparison.OrdinalIgnoreCase));
            var withSave = Array.Exists(args, a => string.Equals(a, "--with-save", StringComparison.OrdinalIgnoreCase));
            var res = GameScaffoldingEngine.CreateFeature(root, pos[1], withUi, withSaveModel: withSave);
            foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
            if (!res.Succeeded) return 1;
            Console.WriteLine($"[OK] Created feature '{pos[1]}' ({res.CreatedFiles.Count} files).");
            return 0;
        }

        private static int RunStageUpgrade(string root, string[] args, List<string> pos)
        {
            if (pos.Count < 3 || !Enum.TryParse<GamePresetKind>(pos[2], true, out var target))
            {
                Console.WriteLine("Usage: hcgf stage <plan | apply> <Prototype|Iaa|Hybrid> [--apply-token <token>]");
                return 2;
            }
            var sub = pos[1].ToLowerInvariant();
            var extraRoots = CollectOptionValues(args, "--extra-root");
            var plan = StageUpgradeEngine.PlanUpgrade(root, target, extraRoots);
            Console.WriteLine($"Stage Plan: {plan.CurrentStage} -> {plan.TargetStage} (canApply={plan.CanApply}, token={plan.PreviewToken})");
            foreach (var m in plan.ModulesToEnable) Console.WriteLine("  + " + m);
            foreach (var w in plan.Warnings) Console.WriteLine("  [WARN] " + w);
            foreach (var b in plan.Blockers) Console.WriteLine("  [BLOCKER] " + b);
            if (!plan.CanApply) return 1;
            if (sub == "apply")
            {
                var token = GetOptionValue(args, "--apply-token") ?? plan.PreviewToken;
                var res = StageUpgradeEngine.ApplyUpgrade(root, plan, token);
                foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
                if (!res.Succeeded) return 1;
                Console.WriteLine("[OK] " + res.Summary);
            }
            return 0;
        }

        private static int RunDoctor(string root, string[] args)
        {
            if (Array.Exists(args, a => string.Equals(a, "--fix", StringComparison.OrdinalIgnoreCase)))
            {
                var fixes = ProjectDoctorEngine.ApplySafeAutoFixes(root);
                Console.WriteLine($"[AUTO-FIX] Applied {fixes.Count} fix(es):");
                foreach (var fx in fixes) Console.WriteLine("  - " + fx);
            }
            var releaseMode = Array.Exists(args, a => string.Equals(a, "--release", StringComparison.OrdinalIgnoreCase));
            var report = ProjectDoctorEngine.RunAll(root, releaseMode);
            Console.WriteLine($"=== HCGF 10-Dimension Project Doctor (release={releaseMode}, errors={report.ErrorCount}, warnings={report.WarningCount}) ===");
            foreach (var f in report.Findings)
                Console.WriteLine($"  [{f.Severity,-7}] [{f.Dimension}] {f.Location}: {f.Cause}");
            return report.Passed ? 0 : 1;
        }

        private static int RunPlatform(string root, string[] args, List<string> pos)
        {
            var sub = pos.Count > 1 ? pos[1].ToLowerInvariant() : "validate";
            if (sub == "validate")
            {
                var errs = TargetPlatformSyncEngine.ValidateProfiles(root);
                foreach (var e in errs) Console.WriteLine("  [FAIL] " + e);
                if (errs.Count > 0) return 1;
                Console.WriteLine("[OK] All 4 platform profiles validated.");
                return 0;
            }
            if (sub == "sync" && pos.Count > 3)
            {
                var rep = TargetPlatformSyncEngine.SyncToTargetPlatform(root, pos[2], pos[3]);
                foreach (var e in rep.Errors) Console.WriteLine("  [FAIL] " + e);
                if (!rep.Succeeded) return 1;
                Console.WriteLine($"[OK] Synced {rep.CopiedFiles} files to {rep.TargetDirectory} (preserved {rep.PreservedProtectedFiles.Count} protected items).");
                return 0;
            }
            Console.WriteLine("Usage: hcgf platform <validate | sync <gameSlug> <Android|iOS|WeChatMiniGame|DouyinMiniGame>>");
            return 2;
        }

        private static int RunUpgrade(string root, string[] args, List<string> pos)
        {
            var sub = pos.Count > 1 ? pos[1].ToLowerInvariant() : "plan";
            var targetVer = pos.Count > 2 ? pos[2] : "1.1.0";
            if (sub == "apply")
            {
                var rep = FrameworkUpgradeEngine.ExecuteUpgrade(root, targetVer);
                Console.WriteLine(rep.Summary);
                foreach (var e in rep.VerificationErrors) Console.WriteLine("  [FAIL] " + e);
                return rep.Succeeded ? 0 : 1;
            }
            var plan = FrameworkUpgradeEngine.PlanUpgrade(root, targetVer);
            Console.WriteLine($"Upgrade Plan: {plan.FromVersion} -> {plan.TargetVersion} (canApply={plan.CanApply})");
            foreach (var c in plan.BusinessConflicts) Console.WriteLine("  [CONFLICT] " + c);
            return plan.CanApply ? 0 : 1;
        }

        private static int RunSave(List<string> pos)
        {
            var sub = pos.Count > 1 ? pos[1].ToLowerInvariant() : "inspect";
            var target = pos.Count > 2 ? pos[2] : string.Empty;
            if (sub != "inspect" || string.IsNullOrWhiteSpace(target))
            {
                Console.WriteLine("Usage: hcgf save inspect <save-dir-or-.hcgf-file>");
                return 1;
            }

            var frames = File.Exists(target)
                ? new List<InspectedSaveFrame> { SaveBucketInspector.InspectFile(target) }
                : SaveBucketInspector.ScanSaveDirectory(target);

            Console.WriteLine($"Inspected {frames.Count} save frame(s) under '{target}':");
            var anyInvalid = false;
            foreach (var f in frames)
            {
                if (!f.IsValid)
                {
                    anyInvalid = true;
                    Console.WriteLine($"  [CORRUPT] {f.RelativePath}: {f.Error}");
                    continue;
                }
                Console.WriteLine($"  [OK] {f.RelativePath} | bucket={f.BucketName} seq={f.Sequence} crc32=0x{f.StoredCrc32:X8} records={f.Records.Count}");
                foreach (var r in f.Records)
                    Console.WriteLine($"       - {r.SaveKey} (v{r.SchemaVersion}, {r.Payload.Length}B) {SaveBucketInspector.FormatHexPreview(r.Payload, 16)}");
            }
            return anyInvalid ? 1 : 0;
        }

        private static readonly HashSet<string> ValueFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--project", "--extra-root", "--apply-token", "--target", "--preset", "--config"
        };

        private static List<string> CollectPositionalArgs(string[] args)
        {
            var pos = new List<string>();
            for (var i = 0; i < args.Length; i++)
            {
                if (ValueFlags.Contains(args[i]))
                {
                    i++; // skip option value
                    continue;
                }
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                    continue; // boolean flag
                pos.Add(args[i]);
            }
            return pos;
        }

        private static string GetOptionValue(string[] args, string flag)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        private static List<string> CollectOptionValues(string[] args, string flag)
        {
            var list = new List<string>();
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    list.Add(args[i + 1]);
            return list;
        }

        private static string ResolveProjectRoot(string[] args)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], "--project", StringComparison.OrdinalIgnoreCase))
                    return Path.GetFullPath(args[i + 1]);
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.framework")))
                dir = dir.Parent;
            return dir?.FullName ?? Directory.GetCurrentDirectory();
        }
    }
}
