using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Scaffolding;

namespace HCGF.Tooling.Tests
{
    internal static partial class Program
    {
        private static string Cli(string root, int expected, params string[] args)
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
            // Launch the project output with its own runtimeconfig and deps files.
            // A copied executable in the test output can lack the CLI dependency graph.
            var framework = new DirectoryInfo(AppContext.BaseDirectory);
            info.ArgumentList.Add(Path.Combine(RepoRoot, "Tools/DotNet/HCGF.Cli/bin",
                framework.Parent.Name, framework.Name, "HCGF.Cli.dll"));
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

        private static void Doctor_RejectsUnverifiedPlayerBridges()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-doctor-").FullName;
            try
            {
                var sample = Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship");
                foreach (var dir in new[] { "ProjectSettings/HCGF", "Assets/Game", "Assets/Settings", "Sources/ConfigSource" })
                    foreach (var file in Directory.GetFiles(Path.Combine(sample, dir), "*", SearchOption.AllDirectories))
                        CopyFile(sample, root, Path.GetRelativePath(sample, file));
                var manifest = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Packages")).FullName, "manifest.json");
                File.WriteAllText(manifest, File.ReadAllText(Path.Combine(sample, "Packages/manifest.json"))
                    .Replace("file:../../../../Packages/", "file:" + Path.Combine(RepoRoot, "Packages").Replace('\\', '/') + "/"));
                void Check(params string[] reasons)
                {
                    Cli(root, 0, "doctor");
                    var errors = Cli(root, 1, "doctor", "--release").Split('\n').Where(line => line.Contains("[Error")).ToList();
                    Assert(errors.Count == 2 && new[] { "IAdMediationProvider", "IPurchaseChannel" }
                        .All(contract => errors.Any(line => line.Contains(contract) && reasons.All(line.Contains))),
                        "Unexpected Release result: " + string.Join("\n", errors));
                }
                Check("WeChatMiniGame (missing", "DouyinMiniGame (missing");
                foreach (var (contract, provider) in new[]
                {
                    ("IPlatform", "hcgf.platform.wechat"),
                    ("IAdMediationProvider", "hcgf.ads.wechat"),
                    ("IPurchaseChannel", "hcgf.iap.wechat")
                })
                {
                    var plan = ModulePlanEngine.PlanSwitchProvider(root, contract, provider);
                    Assert(TransactionalPlanExecutor.Apply(root, plan, plan.PreviewToken).Succeeded, "Switch " + provider);
                    Check("WeChatMiniGame (SDK/assembly conditions unverified)", "DouyinMiniGame (missing", "Android (missing", "iOS (missing");
                }
                var platforms = new GamePlatformsManifest();
                var references = ModuleCatalogDiscovery.Discover(root).BootstrapAssemblyRefs;
                Assert(ProjectDoctorEngine.RunAll(root, true, "WeChatMiniGame", references).Passed,
                    "A simulated compiled WeChat graph should satisfy this channel");
                Assert(!ProjectDoctorEngine.RunAll(root, true, "DouyinMiniGame", references).Passed,
                    "WeChat graph must not cover Douyin");
                references.Remove("HCGF.Adapter.WeChat.Bridge");
                Assert(!ProjectDoctorEngine.RunAll(root, true, "WeChatMiniGame", references).Passed,
                    "Source reference passed even though Player graph excluded the bridge");
                platforms.TargetPlatforms.RemoveAll(t => t != "WeChatMiniGame");
                ProjectLockManager.GenerateAndWriteAll(root, platforms: platforms);
                Check("WeChatMiniGame (SDK/assembly conditions unverified)");
            }
            finally { Directory.Delete(root, true); }
        }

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
                    var sample = File.ReadAllText(Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship/Packages/manifest.json"))
                        .Replace("file:../../../../Packages/", "file:" + Path.Combine(RepoRoot, "Packages").Replace('\\', '/') + "/");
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

        private static void V2_StageUpgradeEngine_Prototype_To_Iaa_To_Hybrid()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-stage-").FullName;
            try
            {
                const string template = "Tools/Templates/ConfigSource";
                foreach (var file in Directory.GetFiles(Path.Combine(RepoRoot, template), "*.json", SearchOption.AllDirectories))
                    CopyFile(RepoRoot, root, Path.GetRelativePath(RepoRoot, file));
                var manifest = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Packages")).FullName, "manifest.json");
                var samplePath = Directory.Exists(Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship"))
                    ? Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship/Packages/manifest.json")
                    : Path.Combine(RepoRoot, "Samples/OrbitMergeFlagship/Packages/manifest.json");
                var sampleText = File.ReadAllText(samplePath)
                    .Replace("file:../../../../Packages/", "file:" + Path.Combine(RepoRoot, "Packages").Replace('\\', '/') + "/")
                    .Replace("file:../../../Packages/", "file:" + Path.Combine(RepoRoot, "Packages").Replace('\\', '/') + "/");
                File.WriteAllText(manifest, sampleText);

                // 1. Initialize at Prototype (includes IWallet / hcgf.economy by default)
                var createRes = GameScaffoldingEngine.ApplyCreateGame(root, new CreateGameRequest
                {
                    GameId = "com.v2.stage",
                    DisplayName = "Stage Demo",
                    Preset = GamePresetKind.Prototype,
                    ConfigSource = ConfigSourceKind.Json
                });
                Assert(createRes.Succeeded, "Prototype ApplyCreateGame failed: " + string.Join("; ", createRes.Errors));
                Assert(ModuleCatalogDiscovery.Discover(root).Modules.Any(m => m.Id == "hcgf.economy" && m.State == "Registered"),
                    "Prototype must register hcgf.economy by default");

                // 2. Upgrade Prototype -> IAA via StageUpgradeEngine
                var iaaPlan = StageUpgradeEngine.PlanUpgrade(root, GamePresetKind.Iaa);
                Assert(iaaPlan.CanApply && !iaaPlan.AlreadySatisfied && iaaPlan.ModulesToEnable.Contains("hcgf.monetization.ads"),
                    "IAA upgrade plan failed: " + string.Join("; ", iaaPlan.Blockers));
                var iaaRes = StageUpgradeEngine.ApplyUpgrade(root, iaaPlan, iaaPlan.PreviewToken);
                Assert(iaaRes.Succeeded, "IAA upgrade apply failed: " + string.Join("; ", iaaRes.Errors));
                Assert(ProjectLockManager.ReadProfile(root).Preset == "Iaa", "Profile preset not updated to Iaa");
                Assert(ProjectLockManager.VerifyLockIntegrity(root).Count == 0, "Lock invalid after IAA upgrade");

                // 3. Upgrade IAA -> Hybrid via CLI stage apply
                Cli(root, 0, "stage", "apply", "Hybrid");
                Assert(ProjectLockManager.ReadProfile(root).Preset == "Hybrid", "Profile preset not updated to Hybrid");
                Assert(ModuleCatalogDiscovery.Discover(root).Modules.Any(m => m.Id == "hcgf.monetization.iap" && m.State == "Registered"),
                    "Hybrid upgrade must register hcgf.monetization.iap");
                Assert(ProjectLockManager.VerifyLockIntegrity(root).Count == 0, "Lock invalid after Hybrid upgrade");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
