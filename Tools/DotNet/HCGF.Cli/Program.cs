using System;
using System.IO;
using HCGF.Tooling.Core;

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
                default:
                    Console.WriteLine("Usage: hcgf <lock --generate|--verify | ownership | scan> [--project <path>]");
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
