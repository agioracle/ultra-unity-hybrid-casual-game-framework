using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Scaffolding;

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
            var cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";

            switch (cmd)
            {
                case "lock":
                    return RunLock(projectRoot, args);
                case "ownership":
                    return RunOwnership(projectRoot);
                case "scan":
                    return RunScan(projectRoot);
                case "modules":
                    return RunModules(projectRoot, args);
                case "config":
                    return RunConfig(projectRoot, args);
                case "create-game":
                    return RunCreateGame(projectRoot, args);
                case "create-feature":
                    return RunCreateFeature(projectRoot, args);
                default:
                    Console.WriteLine("Usage: hcgf <lock | ownership | scan | modules | config | create-game | create-feature> [--project <path>]");
                    return 0;
            }
        }

        private static int RunLock(string root, string[] args)
        {
            var generate = Array.Exists(args, a => string.Equals(a, "--generate", StringComparison.OrdinalIgnoreCase));
            if (generate)
            {
                var m = ProjectLockManager.GenerateAndWriteAll(root);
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

        private static int RunModules(string root, string[] args)
        {
            var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "list";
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
            if (sub == "install" && args.Length > 2)
                plan = ModulePlanEngine.PlanInstall(root, new[] { args[2] }, extraRoots);
            else if (sub == "switch-provider" && args.Length > 3)
                plan = ModulePlanEngine.PlanSwitchProvider(root, args[2], args[3], extraRoots);
            else if (sub == "deactivate" && args.Length > 2)
                plan = ModulePlanEngine.PlanDeactivate(root, args[2], extraRoots);
            else if (sub == "remove" && args.Length > 2)
                plan = ModulePlanEngine.PlanRemove(root, args[2], confirmData, extraRoots);
            else
            {
                Console.WriteLine("Usage: hcgf modules <list | install <id> | switch-provider <contract> <providerId> | deactivate <id> | remove <id> [--confirm-data-impact] | recover> [--extra-root <dir>] [--apply-token <token>]");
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

        private static int RunConfig(string root, string[] args)
        {
            var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "check";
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

        private static int RunCreateGame(string root, string[] args)
        {
            var req = new CreateGameRequest
            {
                GameId = args.Length > 1 ? args[1] : "com.studio.game",
                DisplayName = args.Length > 2 ? args[2] : "New HCGF Game",
                Preset = Enum.TryParse<GamePresetKind>(GetOptionValue(args, "--preset") ?? "Casual", true, out var p) ? p : GamePresetKind.Casual,
                ConfigSource = Enum.TryParse<ConfigSourceKind>(GetOptionValue(args, "--config") ?? "Json", true, out var c) ? c : ConfigSourceKind.Json
            };
            var res = GameScaffoldingEngine.ApplyCreateGame(root, req);
            foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
            if (!res.Succeeded) return 1;
            Console.WriteLine($"[OK] Created game '{req.GameId}' ({req.Preset}, config={req.ConfigSource}, files={res.CreatedFiles.Count}).");
            return 0;
        }

        private static int RunCreateFeature(string root, string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: hcgf create-feature <PascalFeatureName> [--with-ui]");
                return 2;
            }
            var withUi = Array.Exists(args, a => string.Equals(a, "--with-ui", StringComparison.OrdinalIgnoreCase));
            var res = GameScaffoldingEngine.CreateFeature(root, args[1], withUi);
            foreach (var e in res.Errors) Console.WriteLine("  [FAIL] " + e);
            if (!res.Succeeded) return 1;
            Console.WriteLine($"[OK] Created feature '{args[1]}' ({res.CreatedFiles.Count} files).");
            return 0;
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
