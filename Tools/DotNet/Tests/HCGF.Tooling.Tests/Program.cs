using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.Modules;

namespace HCGF.Tooling.Tests
{
    internal static partial class Program
    {
        private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../.."));
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(CreateGame_CliAndStudio_PreflightAndConfigLock), CreateGame_CliAndStudio_PreflightAndConfigLock);
            Run(nameof(Doctor_RejectsUnverifiedPlayerBridges), Doctor_RejectsUnverifiedPlayerBridges);
            Run(nameof(Ownership_EightClassesClassifiedDeterministically), Ownership_EightClassesClassifiedDeterministically);
            Run(nameof(Ownership_CurrentRepoGeneratedFilesPassAudit), Ownership_CurrentRepoGeneratedFilesPassAudit);
            Run(nameof(Scanner_FindsCoreRuntimeModuleAndDefaultProviders), Scanner_FindsCoreRuntimeModuleAndDefaultProviders);
            Run(nameof(Doctor_RejectsUnresolvedPackagesAndStaleCatalog), Doctor_RejectsUnresolvedPackagesAndStaleCatalog);
            Run(nameof(LockManifest_GenerateVerifyAndDetectManualTampering), LockManifest_GenerateVerifyAndDetectManualTampering);
            Run(nameof(GenericModuleEngine_ScenarioD_Install_Deactivate_Remove_And_Recover), GenericModuleEngine_ScenarioD_Install_Deactivate_Remove_And_Recover);
            Run(nameof(GenericModuleEngine_PlanSwitchProvider_UpdatesCompositionSelection), GenericModuleEngine_PlanSwitchProvider_UpdatesCompositionSelection);
            Run(nameof(ToolingJson_RejectsMalformedInputsWithoutInfiniteLoop), ToolingJson_RejectsMalformedInputsWithoutInfiniteLoop);
            Run(nameof(StandaloneSample_ResolvesLocalUpmSources), StandaloneSample_ResolvesLocalUpmSources);
            Run(nameof(StandaloneSample_TracksFeatureTemplates), StandaloneSample_TracksFeatureTemplates);
            Run(nameof(SampleIndex_TracksModuleAndProviderSources), SampleIndex_TracksModuleAndProviderSources);
            Run(nameof(MiniGameSelection_SwitchesIsolatedBridge), MiniGameSelection_SwitchesIsolatedBridge);
            Run(nameof(SwitchProvider_ScopesMiniGameBridgesToPlayer), SwitchProvider_ScopesMiniGameBridgesToPlayer);
            Run(nameof(Wave4_ToolingFixes_UpgradeSyncDoctorAndCustomPreset), Wave4_ToolingFixes_UpgradeSyncDoctorAndCustomPreset);
            Run(nameof(V2_StageUpgradeEngine_Prototype_To_Iaa_To_Hybrid), V2_StageUpgradeEngine_Prototype_To_Iaa_To_Hybrid);
            Run(nameof(V2_SaveBucketInspector_DecodeEditCrcJsonAndBackup), V2_SaveBucketInspector_DecodeEditCrcJsonAndBackup);

            Console.WriteLine($"HCGF Ultra ToolingCore Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void StandaloneSample_ResolvesLocalUpmSources()
        {
            var sample = Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship");
            var expected = SourceMetadataScanner.ScanModules(RepoRoot).Select(m => m.Id).ToHashSet();
            var actual = SourceMetadataScanner.ScanModules(sample).Select(m => m.Id).ToList();
            Assert(expected.Count > 0 && actual.Count == expected.Count && expected.SetEquals(actual),
                "Standalone package graph differs from framework");
            var catalog = ModuleCatalogDiscovery.Discover(sample);
            Assert(catalog.Modules.Any(m => m.Id == "hcgf.ui" && m.State == "Registered"), "Missing registered UI");
            Assert(catalog.Providers.Any(p => p.ProviderId == "hcgf.platform.douyin"), "Missing local adapter");
            var report = HCGF.Tooling.Core.Doctor.ProjectDoctorEngine.RunAll(sample);
            Assert(report.Passed && report.Findings.Any(f => f.Dimension == "AssetAddress" &&
                f.Severity == HCGF.Tooling.Core.Doctor.DoctorSeverity.Ok), "Standalone doctor must resolve local YooAsset adapter");
            Assert(ProjectLockManager.VerifyLockIntegrity(sample).Count == 0, "Standalone managed files drifted");
        }

        private static void StandaloneSample_TracksFeatureTemplates()
        {
            var templates = Path.Combine(RepoRoot, "Tools/Templates/Features");
            var sample = Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship");
            var guide = File.ReadAllText(Path.Combine(sample, "Validation.md"));
            var files = Directory.GetFiles(templates, "*Feature.cs", SearchOption.AllDirectories);
            Assert(files.Length > 0, "Missing feature templates");
            foreach (var source in files)
            {
                var name = Path.GetRelativePath(templates, source).Replace('\\', '/');
                var copy = Path.Combine(sample, "Assets/Game/Features", name);
                Assert(File.Exists(copy) && File.ReadAllLines(source).SequenceEqual(File.ReadAllLines(copy)),
                    "Sample feature differs from template: " + name);
                Assert(guide.Contains("Features/" + name, StringComparison.Ordinal),
                    "Missing feature instructions in sample validation guide: " + name);
            }
        }

        private static void SampleIndex_TracksModuleAndProviderSources()
        {
            // Documentation coverage only. A row is not evidence of device acceptance.
            var rows = File.ReadAllLines(Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship/Validation.md"))
                .Where(line => line.StartsWith("| [`hcgf.", StringComparison.Ordinal)).ToList();
            var registrations = SourceMetadataScanner.ScanModules(RepoRoot).Select(m => (m.Id, m.SourcePath))
                .Concat(SourceMetadataScanner.ScanProviders(RepoRoot).Select(p => (Id: p.ProviderId, p.SourcePath)));
            foreach (var item in registrations)
            {
                var prefix = $"| [`{item.Id}`](../../{item.SourcePath.Replace('\\', '/')}) | ";
                var index = rows.FindIndex(row => row.StartsWith(prefix, StringComparison.Ordinal));
                Assert(index >= 0, "Missing sample validation entry: " + prefix);
                rows.RemoveAt(index);
            }
            Assert(rows.Count == 0, "Stale or duplicate sample validation entry: " + rows.FirstOrDefault());
        }

        private static void SwitchProvider_ScopesMiniGameBridgesToPlayer()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-bridge-").FullName;
            const string composition = "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs";
            try
            {
                CopyFile(RepoRoot, root, "Packages/com.hcgf.framework/Contracts/PlatformContracts.cs");
                foreach (var path in new[] { "Packages/manifest.json", "Assets/Game/Bootstrap/Game.Bootstrap.asmdef", composition })
                    CopyFile(RepoRoot, root, path);
                foreach (var platform in new[] { "WeChat", "Douyin" })
                {
                    var pkg = "Packages/com.hcgf.adapter." + platform.ToLowerInvariant();
                    CopyFile(RepoRoot, root, pkg + "/package.json");
                    CopyFile(RepoRoot, root, pkg + "/Runtime/Bridge/HCGF.Adapter." + platform + ".Bridge.asmdef");
                    CopyFile(RepoRoot, root, pkg + "/Runtime/Bridge/" + platform + "SdkBridge.cs");
                }
                ProjectLockManager.GenerateAndWriteAll(root);
                foreach (var channel in new[] { "wechat", "douyin", "douyin" })
                {
                    foreach (var contract in new[] { "IPlatform", "IHapticsDriver" })
                    {
                        var id = (contract == "IPlatform" ? "hcgf.platform." : "hcgf.haptics.driver.") + channel;
                        var plan = ModulePlanEngine.PlanSwitchProvider(root, contract, id);
                        var result = TransactionalPlanExecutor.Apply(root, plan, plan.PreviewToken);
                        Assert(result.Succeeded, "Cannot apply " + id + ": " + result.Error);
                    }
                    var lines = File.ReadAllLines(Path.Combine(root, composition));
                    foreach (var contract in new[] { "IPlatform", "IHapticsDriver" })
                    {
                        var line = lines.Single(l => l.Contains("global::HCGF.Contracts.Platform." + contract + ")"));
                        var index = Array.IndexOf(lines, line);
                        Assert(line.Contains("." + channel + "\"") && lines[index - 1].StartsWith(
                            "#if !UNITY_EDITOR && " + channel.ToUpperInvariant() + "_MINIGAME", StringComparison.Ordinal)
                            && lines[index + 1] == "#endif", "Bridge must be exclusive to its Player: " + line);
                    }
                    Assert(lines.Contains("#elif UNITY_IOS || UNITY_ANDROID"), "Existing conditional selections lost");
                    var save = ModulePlanEngine.PlanSwitchProvider(root, "ISaveBucketStore", "hcgf.save." + channel);
                    Assert(TransactionalPlanExecutor.Apply(root, save, save.PreviewToken).Succeeded, "Cannot apply save store");
                    var locked = ToolingJson.ParseObject(File.ReadAllText(Path.Combine(root, "ProjectSettings/HCGF/hcgf-lock.json")));
                    var selectors = ToolingJson.GetStringArray(locked, "selectedProviders").Where(s => s.StartsWith("ISaveBucketStore")).ToList();
                    Assert(selectors.SequenceEqual(new[]
                    {
                        "ISaveBucketStore = hcgf.save.file @ 0 #if UNITY_EDITOR",
                        "ISaveBucketStore = hcgf.save.file @ 0 #if UNITY_EDITOR #elif UNITY_IOS || UNITY_ANDROID",
                        $"ISaveBucketStore = hcgf.save.{channel} @ -10 #if !UNITY_EDITOR && {channel.ToUpperInvariant()}_MINIGAME"
                    }), "Conditional store selections lost: " + string.Join(", ", selectors));
                    Assert(ProjectLockManager.VerifyLockIntegrity(root).Count == 0, "Switch left a stale lock");
                }
            }
            finally { Directory.Delete(root, true); }
        }

        private static void MiniGameSelection_SwitchesIsolatedBridge()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-game-").FullName;
            try
            {
                const string bootstrap = "Assets/Game/Bootstrap";
                Directory.CreateDirectory(Path.Combine(root, bootstrap));
                var target = Path.Combine(root, bootstrap, "Game.Bootstrap.asmdef");
                File.Copy(Path.Combine(RepoRoot, "Samples/Verification/OrbitMergeFlagship", bootstrap, "Game.Bootstrap.asmdef"), target);
                foreach (var platform in new[] { "Douyin", "WeChat", "WeChat", "Douyin" })
                {
                    TransactionalPlanExecutor.ConfigureMiniGameDevelopmentPlayer(root, platform);
                    var asm = File.ReadAllText(target);
                    Assert(asm.Contains($"HCGF.Adapter.{platform}.Bridge") && asm.Split(".Bridge\"").Length == 2, "Exactly one bridge required");
                    var file = Path.Combine(root, bootstrap, "Generated/MiniGameDevelopment.g.cs");
                    var src = File.ReadAllText(file);
                    Assert(src.Contains("#if !UNITY_EDITOR && DEVELOPMENT_BUILD && " + platform.ToUpperInvariant() + "_MINIGAME"), "Development player only");
                    Assert(src.Contains("hcgf.save." + platform.ToLowerInvariant()), "Missing platform storage");
                    Assert(src.Contains("hcgf.monetization.iap.gateway.sim") && src.Contains("hcgf.online.cloud.sim"), "Ambiguous simulation choices");
                    TransactionalPlanExecutor.ConfigureMiniGameDevelopmentPlayer(root, platform, useLocalCloud: true);
                    var local = File.ReadAllText(file);
                    Assert(local == src.Replace("hcgf.online.cloud.sim", "hcgf.online.cloud.http"),
                        "Local BFF must only change the cloud transport");
                    Assert(src.Contains("hcgf.monetization.ads.sim"), "Default export must simulate ads");
                    TransactionalPlanExecutor.ConfigureMiniGameDevelopmentPlayer(root, platform, useLocalCloud: true, usePlatformAds: true);
                    Assert(File.ReadAllText(file) == local.Replace("hcgf.monetization.ads.sim", "hcgf.ads." + platform.ToLowerInvariant()),
                        "Platform ads must not switch payments or change cloud selection");
                    Assert(src.Contains("hcgf.recorder.douyin") == (platform == "Douyin"), "Stale recorder selection");
                }
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        private static void Ownership_EightClassesClassifiedDeterministically()
        {
            var starters = new HashSet<string>(StringComparer.Ordinal) { "Assets/Game/Tests/PlayMode/StarterPlayTests.cs" };
            Assert(FileOwnershipClassifier.Classify("Packages/com.hcgf.framework/Kernel/SafeMath.cs", starters) == FileOwnershipClass.FrameworkPackage, "FrameworkPackage");
            Assert(FileOwnershipClassifier.Classify("Packages/com.acme.battlepass/Runtime/Pass.cs", starters) == FileOwnershipClass.ModulePackage, "ModulePackage");
            Assert(FileOwnershipClassifier.Classify("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs", starters) == FileOwnershipClass.Generated, "Generated");
            Assert(FileOwnershipClassifier.Classify("Assets/Game/Tests/PlayMode/StarterPlayTests.cs", starters) == FileOwnershipClass.Starter, "Starter");
            Assert(FileOwnershipClassifier.Classify("Assets/Game/Features/StarterSessionUseCase.cs", starters) == FileOwnershipClass.GameCode, "GameCode");
            Assert(FileOwnershipClassifier.Classify("Sources/ConfigSource/settings.json", starters) == FileOwnershipClass.GameConfig, "GameConfig");
            Assert(FileOwnershipClassifier.Classify("TargetPlatforms/Orbit_WeChat/minigame.json", starters) == FileOwnershipClass.PlatformSdk, "PlatformSdk");
            Assert(FileOwnershipClassifier.Classify("saves/HotProgress.slot0.hcgf", starters) == FileOwnershipClass.SaveData, "SaveData");
        }

        private static void Ownership_CurrentRepoGeneratedFilesPassAudit()
        {
            var issues = FileOwnershipClassifier.AuditGeneratedFiles(RepoRoot);
            Assert(issues.Count == 0, "Unexpected ownership issues:\n" + string.Join("\n", issues));
        }

        private static void Scanner_FindsCoreRuntimeModuleAndDefaultProviders()
        {
            var mods = SourceMetadataScanner.ScanModules(RepoRoot);
            var provs = SourceMetadataScanner.ScanProviders(RepoRoot);

            var core = mods.FirstOrDefault(m => m.Id == "hcgf.runtime.core");
            Assert(core != null, "Expected hcgf.runtime.core module");
            Assert(core.Requires.Contains("ISaveBucketStore"), "Expected ISaveBucketStore requirement");
            Assert(core.Provides.Contains("ISaveService"), "Expected ISaveService provided capability");
            Assert(core.SaveSchemas.Count >= 2, "Expected >= 2 [HcgfModuleSave] entries on CoreRuntimeModule");

            Assert(provs.Any(p => p.ProviderId == "hcgf.assets.local"), "Expected hcgf.assets.local");
            Assert(provs.Any(p => p.ProviderId == "hcgf.scenes.local"), "Expected hcgf.scenes.local");
            Assert(provs.Any(p => p.ProviderId == "hcgf.save.file"), "Expected hcgf.save.file");
        }

        private static void Doctor_RejectsUnresolvedPackagesAndStaleCatalog()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-doctor-lock-").FullName;
            var game = Path.Combine(root, "Game");
            try
            {
                const string package = "Packages/com.hcgf.framework/";
                foreach (var file in new[] { "package.json", "Runtime/HCGF.Runtime.asmdef", "Runtime/Providers/CoreRuntimeModule.cs" })
                    CopyFile(RepoRoot, root, package + file);
                CopyFile(RepoRoot, game, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                Directory.CreateDirectory(Path.Combine(game, "Packages"));
                var manifest = Path.Combine(game, "Packages/manifest.json");
                const string valid = "{\"dependencies\":{\"com.hcgf.framework\":\"file:../../Packages/com.hcgf.framework\"}}";
                File.WriteAllText(manifest, valid);
                var result = ProjectLockManager.GenerateAndWriteAll(game);
                Assert(result.ResolvedModules.Contains("hcgf.runtime.core") && result.SelectedProviders.Count > 0,
                    "Fixture did not resolve the local framework and selections");
                var path = Path.Combine(game, "ProjectSettings/HCGF/hcgf-lock.json");
                var original = File.ReadAllText(path);
                File.WriteAllText(manifest, valid.Replace("../../", "../"));
                Assert(ProjectLockManager.VerifyLockIntegrity(game).Any(e => e.Contains("com.hcgf.framework")),
                    "Missing UPM dependency silently passed lock verification");
                var report = HCGF.Tooling.Core.Doctor.ProjectDoctorEngine.RunAll(game, releaseMode: true);
                Assert(report.Findings.Any(f => f.Dimension == "ModuleDeps" && f.Severity == HCGF.Tooling.Core.Doctor.DoctorSeverity.Error),
                    "Doctor reported an empty catalog as healthy");
                HCGF.Tooling.Core.Doctor.ProjectDoctorEngine.ApplySafeAutoFixes(game);
                Assert(File.ReadAllText(path) == original, "Doctor rewrote the lock with missing packages");
                try
                {
                    ProjectLockManager.GenerateAndWriteAll(game);
                    throw new Exception("Generation accepted a broken package reference");
                }
                catch (InvalidDataException) { }
                Assert(File.ReadAllText(path) == original, "Rejected generation modified the lock");
                File.WriteAllText(manifest, valid);
                var descriptor = Path.Combine(root, package + "package.json");
                var metadata = File.ReadAllText(descriptor);
                File.WriteAllText(descriptor, metadata.Replace("com.hcgf.framework", "com.hcgf.other"));
                Assert(ProjectLockManager.VerifyLockIntegrity(game).Any(e => e.Contains("com.hcgf.framework")),
                    "Wrong local package identity accepted");
                File.WriteAllText(descriptor, metadata);
                foreach (var field in new[] { "resolvedModules", "selectedProviders", "dependencyEdges", "saveSchemas" })
                {
                    var changed = original.Replace("\"" + field + "\"", "\"missing_" + field + "\"");
                    File.WriteAllText(path, changed);
                    Assert(ProjectLockManager.VerifyLockIntegrity(game).Any(e => e.Contains(field)), "Missing lock field accepted: " + field);
                }
                File.WriteAllText(path, original);
                File.Move(Path.Combine(root, package + "Runtime/Providers/CoreRuntimeModule.cs"), Path.Combine(root, "off.txt"));
                Assert(ProjectLockManager.VerifyLockIntegrity(game).Any(e => e.Contains("resolvedModules")), "Undiscoverable module accepted");
                HCGF.Tooling.Core.Doctor.ProjectDoctorEngine.ApplySafeAutoFixes(game);
                Assert(File.ReadAllText(path) == original, "Doctor blessed a missing module");
            }
            finally { Directory.Delete(root, true); }
        }

        private static void LockManifest_GenerateVerifyAndDetectManualTampering()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-ultra-lock-" + Guid.NewGuid().ToString("N"));
            try
            {
                var genFile = Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/Selection.g.cs");
                Directory.CreateDirectory(Path.GetDirectoryName(genFile));
                File.WriteAllText(genFile, "// <auto-generated />\nnamespace Test {}\n");

                ProjectLockManager.GenerateAndWriteAll(tmp);
                var ok = ProjectLockManager.VerifyLockIntegrity(tmp);
                Assert(ok.Count == 0, "Freshly generated lock failed verification: " + string.Join("; ", ok));

                // Simulate manual edit to managed .g.cs
                File.AppendAllText(genFile, "// manual edit\n");
                var tampered = ProjectLockManager.VerifyLockIntegrity(tmp);
                Assert(tampered.Any(e => e.Contains("modified outside generator")), "Tamper detection failed");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void GenericModuleEngine_ScenarioD_Install_Deactivate_Remove_And_Recover()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-tooling-eng-" + Guid.NewGuid().ToString("N"));
            var extBattlePass = Path.Combine(RepoRoot, "Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass");
            try
            {
                // Stage an isolated copy of minimal project files + Packages/com.hcgf.framework/Runtime
                CopyFile(RepoRoot, tmp, "Packages/manifest.json");
                CopyFile(RepoRoot, tmp, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
                CopyFile(RepoRoot, tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/package.json");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/HCGF.Runtime.asmdef");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/Save/LocalClaimLedgerModel.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs");
                ProjectLockManager.GenerateAndWriteAll(tmp);

                var local = Path.Combine(tmp, "External", "acme");
                foreach (var file in Directory.GetFiles(extBattlePass, "*", SearchOption.AllDirectories))
                    CopyFile(extBattlePass, local, Path.GetRelativePath(extBattlePass, file));
                var extra = new[] { local };

                // 1. Generic catalog discovers BOTH core and third-party Scenario D package with zero hardcoding
                var cat0 = ModuleCatalogDiscovery.Discover(tmp, extra);
                Assert(cat0.Modules.Any(m => m.Id == "hcgf.runtime.core" && m.State == "Registered"), "Expected core Registered");
                Assert(cat0.Modules.Any(m => m.Id == "acme.battlepass" && m.State == "Available"), "Expected acme.battlepass Available");

                // 2. Plan & apply install of external third-party Scenario D package
                var installPlan = ModulePlanEngine.PlanInstall(tmp, new[] { "acme.battlepass" }, extra);
                Assert(installPlan.CanApply, "Install plan blocked: " + string.Join("; ", installPlan.Blockers));
                Assert(installPlan.AddedAssemblyRefs.Contains("Acme.BattlePass"), "Expected Acme.BattlePass ref");
                Assert(installPlan.AddedManifestPackages.ContainsKey("com.acme.hcgf.battlepass"), "Expected UPM manifest package entry");

                // Wrong preview token MUST be rejected
                var wrongExec = TransactionalPlanExecutor.Apply(tmp, installPlan, "plan-deadbeef");
                Assert(!wrongExec.Succeeded, "Wrong preview token must fail");

                // Correct preview token succeeds and updates asmdef + manifest + lock
                var okExec = TransactionalPlanExecutor.Apply(tmp, installPlan, installPlan.PreviewToken);
                Assert(okExec.Succeeded, "Install apply failed: " + okExec.Error);
                Assert(File.ReadAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef")).Contains("Acme.BattlePass"), "Bootstrap asmdef not updated");
                Assert(File.ReadAllText(Path.Combine(tmp, "Packages/manifest.json")).Contains("com.acme.hcgf.battlepass"), "manifest.json not updated");
                Assert(ProjectLockManager.VerifyLockIntegrity(tmp).Count == 0, "Lock integrity broken after install");
                var installed = ModuleCatalogDiscovery.Discover(tmp).Modules.Single(m => m.Id == "acme.battlepass");
                Assert(installed.State == "Registered" && installed.SaveSchemas.Contains(("acme.battlepass.state", 2)),
                    "Installed external module lost its schema on fresh scan");
                var locked = ToolingJson.ParseObject(File.ReadAllText(Path.Combine(tmp, "ProjectSettings/HCGF/hcgf-lock.json")));
                Assert(ToolingJson.GetStringArray(locked, "resolvedModules").Contains("acme.battlepass") &&
                    ToolingJson.GetStringArray(locked, "dependencyEdges").Contains("acme.battlepass->ILocalClaimLedger") &&
                    ToolingJson.GetObjectArray(locked, "saveSchemas").Any(row =>
                        ToolingJson.GetString(row, "saveKey") == "acme.battlepass.state" && ToolingJson.GetInt(row, "schemaVersion") == 2),
                    "Incomplete external module lock");
                Directory.Move(local, local + ".off");
                Assert(ProjectLockManager.VerifyLockIntegrity(tmp).Any(e => e.Contains("com.acme.hcgf.battlepass")),
                    "Missing installed module passed verification");
                Directory.Move(local + ".off", local);

                // 3. Removing a module with persisted SaveSchemas without --confirm-data-impact MUST be blocked
                var blockedRem = ModulePlanEngine.PlanRemove(tmp, "acme.battlepass", confirmDataImpact: false);
                Assert(!blockedRem.CanApply && blockedRem.Blockers.Any(b => b.Contains("acme.battlepass.state")), "Expected save-data impact blocker");

                // 4. Core module cannot be deactivated
                var coreDeact = ModulePlanEngine.PlanDeactivate(tmp, "hcgf.runtime.core", extra);
                Assert(!coreDeact.CanApply, "Core module deactivation must be blocked");

                // 5. Safe Deactivate succeeds, preserves save key warning, writes [HcgfDeactivateModule], state becomes Deactivated
                var deactPlan = ModulePlanEngine.PlanDeactivate(tmp, "acme.battlepass");
                Assert(deactPlan.CanApply && deactPlan.PreservedSaveKeys.Contains("acme.battlepass.state"), "Expected preserved save key in deactivate plan");
                var deactExec = TransactionalPlanExecutor.Apply(tmp, deactPlan, deactPlan.PreviewToken);
                Assert(deactExec.Succeeded, "Deactivate apply failed: " + deactExec.Error);

                var catDeact = ModuleCatalogDiscovery.Discover(tmp);
                Assert(catDeact.Modules.Any(m => m.Id == "acme.battlepass" && m.State == "Deactivated"), "Expected Deactivated state");
                Assert(ProjectLockManager.VerifyLockIntegrity(tmp).Count == 0, "Lock integrity broken after deactivate");

                // 6. Transactional Recover rolls back deactivation cleanly back to Registered!
                var rec = TransactionalPlanExecutor.RecoverLatest(tmp);
                Assert(rec.Succeeded, "Recover failed: " + rec.Error);
                var catRecovered = ModuleCatalogDiscovery.Discover(tmp);
                Assert(catRecovered.Modules.Any(m => m.Id == "acme.battlepass" && m.State == "Registered"), "Expected Registered state after RecoverLatest");
                Assert(ProjectLockManager.VerifyLockIntegrity(tmp).Count == 0, "Lock integrity broken after recover");
                var remove = ModulePlanEngine.PlanRemove(tmp, "acme.battlepass", confirmDataImpact: true);
                Assert(TransactionalPlanExecutor.Apply(tmp, remove, remove.PreviewToken).Succeeded &&
                    !ModuleCatalogDiscovery.Discover(tmp).Modules.Any(m => m.Id == "acme.battlepass") &&
                    ProjectLockManager.ReadProfile(tmp).LocalModulePackages.Count == 0 &&
                    ProjectLockManager.VerifyLockIntegrity(tmp).Count == 0, "Module removal left stale sources");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void GenericModuleEngine_PlanSwitchProvider_UpdatesCompositionSelection()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-ultra-switch-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyFile(RepoRoot, tmp, "Packages/manifest.json");
                CopyFile(RepoRoot, tmp, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
                CopyFile(RepoRoot, tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/package.json");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/HCGF.Runtime.asmdef");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.adapter.yooasset/package.json");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.adapter.yooasset/Runtime/HCGF.Adapter.YooAsset.asmdef");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/HCGF.Adapter.YooAsset.Bridge.asmdef");
                CopyFile(RepoRoot, tmp, "Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs");
                ProjectLockManager.GenerateAndWriteAll(tmp);

                var plan = ModulePlanEngine.PlanSwitchProvider(tmp, "IAssets", "hcgf.assets.yooasset");
                Assert(plan.CanApply, "PlanSwitchProvider blocked: " + string.Join("; ", plan.Blockers));
                Assert(plan.AddedAssemblyRefs.Contains("HCGF.Adapter.YooAsset.Bridge"), "Expected HCGF.Adapter.YooAsset.Bridge asmdef ref");

                var exec = TransactionalPlanExecutor.Apply(tmp, plan, plan.PreviewToken);
                Assert(exec.Succeeded, "SwitchProvider apply failed: " + exec.Error);
                var compTxt = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"));
                Assert(compTxt.Contains("HcgfSelectProvider") && compTxt.Contains("hcgf.assets.yooasset"),
                    "CompositionSelection.g.cs missing HcgfSelectProvider for hcgf.assets.yooasset");
                Assert(ProjectLockManager.VerifyLockIntegrity(tmp).Count == 0, "Lock integrity failed after SwitchProvider");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void ToolingJson_RejectsMalformedInputsWithoutInfiniteLoop()
        {
            var badInputs = new[]
            {
                "[}]",
                "{\"a\": }",
                "[1, 2",
                "{\"a\": \"\\uZZZZ\"}",
                "{\"a\": 1.}",
                new string('[', 70) + new string(']', 70),
                "{ \"a\": 1 } trailing"
            };
            foreach (var bad in badInputs)
            {
                var threw = false;
                try { ToolingJson.Parse(bad); }
                catch (FormatException) { threw = true; }
                Assert(threw, $"Expected FormatException for malformed JSON: {bad}");
            }

            var ok = ToolingJson.ParseObject("{\"name\":\"Hi {0}\\u4e2d\",\"n\":42,\"arr\":[\"a\",\"b\"]}");
            Assert(ToolingJson.GetString(ok, "name") == "Hi {0}中", "Valid unicode/brace JSON parse failed");
            Assert(ToolingJson.GetInt(ok, "n") == 42, "Valid int parse failed");
            Assert(ToolingJson.GetStringArray(ok, "arr").Count == 2, "Valid string array parse failed");
        }

        private static void Wave4_ToolingFixes_UpgradeSyncDoctorAndCustomPreset()
        {
            // 1. TargetPlatformSyncEngine rebases project-internal local file: packages outside SyncedTopDirs
            var root = Directory.CreateTempSubdirectory("hcgf-wave4-sync-").FullName;
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Packages"));
                Directory.CreateDirectory(Path.Combine(root, "LocalExternal", "com.acme.plugin"));
                File.WriteAllText(Path.Combine(root, "LocalExternal", "com.acme.plugin", "package.json"), "{\"name\":\"com.acme.plugin\",\"version\":\"1.0.0\"}");
                File.WriteAllText(Path.Combine(root, "Packages", "manifest.json"),
                    "{\"dependencies\":{\"com.acme.plugin\":\"file:../LocalExternal/com.acme.plugin\"}}");
                Directory.CreateDirectory(Path.Combine(root, "Assets", "Settings", "Platforms"));
                CopyFile(RepoRoot, root, "Assets/Settings/Platforms/Android.profile.json");
                CopyFile(RepoRoot, root, "Assets/Settings/Platforms/iOS.profile.json");
                CopyFile(RepoRoot, root, "Assets/Settings/Platforms/WeChatMiniGame.profile.json");
                CopyFile(RepoRoot, root, "Assets/Settings/Platforms/DouyinMiniGame.profile.json");

                var sync = HCGF.Tooling.Core.Platforms.TargetPlatformSyncEngine.SyncToTargetPlatform(root, "demo", "Android");
                Assert(sync.Succeeded, "Sync failed: " + string.Join("; ", sync.Errors));
                var targetManifest = File.ReadAllText(Path.Combine(sync.TargetDirectory, "Packages", "manifest.json"));
                Assert(targetManifest.Contains("../../../LocalExternal/com.acme.plugin", StringComparison.Ordinal),
                    "Expected project-internal unsynced package to be rebased relative to TargetPlatforms/<slug>/Packages, got: " + targetManifest);
            }
            finally { Directory.Delete(root, true); }

            // 2. GamePresetKind.Custom pulls transitive dependencies via ModulePlanEngine.PlanInstall
            var customRoot = Directory.CreateTempSubdirectory("hcgf-wave4-custom-").FullName;
            try
            {
                Directory.CreateDirectory(Path.Combine(customRoot, "Packages"));
                File.WriteAllText(Path.Combine(customRoot, "Packages", "manifest.json"),
                    "{\"dependencies\":{" +
                    "\"com.hcgf.framework\":\"file:" + ToolingJson.Escape(Path.Combine(RepoRoot, "Packages", "com.hcgf.framework")) + "\"," +
                    "\"com.hcgf.monetization\":\"file:" + ToolingJson.Escape(Path.Combine(RepoRoot, "Packages", "com.hcgf.monetization")) + "\"}}");
                var req = new HCGF.Tooling.Core.Scaffolding.CreateGameRequest
                {
                    GameId = "com.test.custom",
                    DisplayName = "Custom",
                    Preset = HCGF.Tooling.Core.Scaffolding.GamePresetKind.Custom,
                    ConfigSource = HCGF.Tooling.Core.ConfigPipeline.ConfigSourceKind.None,
                    CustomModules = new List<string> { "hcgf.monetization.ads" }
                };
                var preview = HCGF.Tooling.Core.Scaffolding.GameScaffoldingEngine.PreviewCreateGame(customRoot, req);
                Assert(preview.SelectedModules.Contains("hcgf.monetization.core"),
                    "Custom preset must preserve auto-pulled dependency hcgf.monetization.core: [" + string.Join(",", preview.SelectedModules) + "]");
            }
            finally { Directory.Delete(customRoot, true); }
        }

        private static void V2_SaveBucketInspector_DecodeEditCrcJsonAndBackup()
        {
            var root = Directory.CreateTempSubdirectory("hcgf-save-inspect-").FullName;
            var backup = Directory.CreateTempSubdirectory("hcgf-save-backup-").FullName;
            try
            {
                var slotPath = Path.Combine(root, "scope_a", "hotprogress_0.hcgf");
                var records = new List<InspectedSaveRecord>
                {
                    new InspectedSaveRecord { SaveKey = "game.tapforge", SchemaVersion = 1, Payload = new byte[] { 7, 0, 0, 0, 1, 2 } },
                    new InspectedSaveRecord { SaveKey = "hcgf.economy.inventory", SchemaVersion = 1, Payload = new byte[] { 0x41, 0x42, 0x43 } }
                };

                // 1. Encode -> Scan -> Decode with CRC32 validation
                SaveBucketInspector.WriteEditedFrame(slotPath, bucket: 1, sequence: 5, records: records);
                var scanned = SaveBucketInspector.ScanSaveDirectory(root);
                Assert(scanned.Count == 1 && scanned[0].IsValid && scanned[0].BucketName == "HotProgress" && scanned[0].Sequence == 5,
                    "SaveBucketInspector scan/decode failed");
                Assert(scanned[0].Records.Count == 2 && scanned[0].Records[0].SaveKey == "game.tapforge" && scanned[0].Records[0].Payload.Length == 6,
                    "SaveBucketInspector record mismatch");
                Assert(SaveBucketInspector.FormatAsciiPreview(scanned[0].Records[1].Payload) == "ABC", "ASCII preview mismatch");

                // 2. JSON snapshot export & import round-trip + schema version edit
                var json = SaveBucketInspector.ExportJsonSnapshot(scanned[0]);
                var imported = SaveBucketInspector.ImportJsonSnapshot(json);
                Assert(imported.Bucket == 1 && imported.Sequence == 5 && imported.Records.Count == 2, "JSON snapshot round-trip failed");
                imported.Records[0].SchemaVersion = 2;
                SaveBucketInspector.WriteEditedFrame(slotPath, imported.Bucket, imported.Sequence + 1, imported.Records);
                var edited = SaveBucketInspector.InspectFile(slotPath, root);
                Assert(edited.IsValid && edited.Sequence == 6 && edited.Records[0].SchemaVersion == 2, "Edited frame CRC32/version verification failed");

                // 3. Backup directory copies .hcgf files
                var copied = SaveBucketInspector.BackupSaveDirectory(root, backup);
                Assert(copied == 1 && SaveBucketInspector.ScanSaveDirectory(backup).Count == 1, "BackupSaveDirectory failed");

                // 4. Bit flip corruption detected via CRC32 mismatch
                var bytes = File.ReadAllBytes(slotPath);
                bytes[bytes.Length - 6] ^= 0xFF;
                var corrupt = SaveBucketInspector.DecodeFrame(bytes);
                Assert(!corrupt.IsValid && corrupt.Error.Contains("CRC32 mismatch", StringComparison.Ordinal),
                    "Corrupted frame must be flagged with CRC32 mismatch");
            }
            finally
            {
                Directory.Delete(root, true);
                Directory.Delete(backup, true);
            }
        }

        private static void CopyFile(string srcRoot, string dstRoot, string rel)
        {
            var src = Path.Combine(srcRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            var dst = Path.Combine(dstRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, overwrite: true);
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"  [PASS] {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"  [FAIL] {name}: {ex.Message}"); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }
    }
}
