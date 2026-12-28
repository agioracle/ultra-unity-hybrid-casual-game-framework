using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.Scaffolding;

namespace HCGF.Tooling.Tests
{
    internal static partial class Program
    {
        private static string Cli(string root, int expected, params string[] args)
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "HCGF.Cli.dll"));
            foreach (var arg in args) info.ArgumentList.Add(arg);
            info.ArgumentList.Add("--project");
            info.ArgumentList.Add(root);
            using var process = Process.Start(info);
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert(process.ExitCode == expected, string.Join(" ", args) + " exited " + process.ExitCode + ": " + output);
            return output;
        }

        private static string Inventory(string root) => string.Join("\n",
            Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).OrderBy(p => p)
                .Select(p => p + (File.Exists(p) ? FileOwnershipClassifier.ComputeSha256Hex(p) : "/")));

        private static void CreateGame_CliAndStudio_PreflightAndConfigLock()
        {
            foreach (var cli in new[] { true, false })
            {
                var root = Directory.CreateTempSubdirectory("hcgf-create-").FullName;
                try
                {
                    const string template = "Tools/Templates/ConfigSource";
                    foreach (var file in Directory.GetFiles(Path.Combine(RepoRoot, template), "*.json", SearchOption.AllDirectories))
                        CopyFile(RepoRoot, root, Path.GetRelativePath(RepoRoot, file));
                    var manifest = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Packages")).FullName, "manifest.json");
                    var sample = File.ReadAllText(Path.Combine(RepoRoot, "Samples/OrbitMergeFlagship/Packages/manifest.json"))
                        .Replace("file:../../../Packages/", "file:" + Path.Combine(RepoRoot, "Packages").Replace('\\', '/') + "/");
                    File.WriteAllText(manifest, sample.Replace("/com.hcgf.adapter.yooasset\"", "/missing\""));
                    var request = new CreateGameRequest { Preset = GamePresetKind.Minimal };
                    void Create(bool expected)
                    {
                        if (cli)
                        {
                            var output = Cli(root, expected ? 0 : 1, "create-game", "--preset", "Minimal", "--config", "Json");
                            Assert(expected || output.Contains("[FAIL]"), output);
                        }
                        else
                        {
                            Assert(GameScaffoldingEngine.PreviewCreateGame(root, request).CanApply == expected, "Studio preview");
                            var result = GameScaffoldingEngine.ApplyCreateGame(root, request);
                            Assert(result.Succeeded == expected, string.Join("; ", result.Errors));
                        }
                    }

                    var before = Inventory(root);
                    Create(false);
                    Assert(Inventory(root) == before, "Bad optional dependency left partial files");
                    File.WriteAllText(manifest, sample);
                    Create(true);
                    Assert(ProjectLockManager.VerifyLockIntegrity(root).Count == 0, "Invalid retry lock");
                    var after = Inventory(root);
                    Create(false);
                    Assert(Inventory(root) == after, "Overwrote an existing project");
                    if (!cli) continue;

                    Cli(root, 0, "config", "export");
                    Cli(root, 0, "lock", "--generate");
                    Cli(root, 0, "lock", "--verify");
                    foreach (var path in Directory.GetFiles(Path.Combine(root, "Sources/ConfigSource/JSON/Localization"), "*.json"))
                        File.WriteAllText(path, File.ReadAllText(path).Replace("ui_play", "ui_restart"));
                    Cli(root, 0, "config", "export");
                    Cli(root, 0, "config", "check");
                    Assert(Cli(root, 1, "lock", "--verify").Contains("LocalizationKeys"), "Lock missed key change");
                    Cli(root, 0, "lock", "--generate");
                    Cli(root, 0, "lock", "--verify");
                }
                finally { Directory.Delete(root, true); }
            }
        }
    }
}
