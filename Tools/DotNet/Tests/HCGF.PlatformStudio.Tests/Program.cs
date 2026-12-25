using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.Native;
using HCGF.Adapter.WeChat;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Platform;
using HCGF.Debug;
using HCGF.Platform;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;
using HCGF.Tooling.Core.Upgrade;

namespace HCGF.PlatformStudio.Tests
{
    internal static class Program
    {
        private static readonly string RepoRoot = FindRepoRoot();
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(Debug_CommandRegistry_NullRelease_And_LiveSimulationPlaybook), Debug_CommandRegistry_NullRelease_And_LiveSimulationPlaybook);
            Run(nameof(Adapters_Native_WeChat_Douyin_ProtocolFamiliesAndCapabilities), Adapters_Native_WeChat_Douyin_ProtocolFamiliesAndCapabilities);
            Run(nameof(Platforms_FourProfilesValid_And_IsolatedSyncPreservesProtectedFiles), Platforms_FourProfilesValid_And_IsolatedSyncPreservesProtectedFiles);
            Run(nameof(Doctor_TenDimensionsPassOnUltraRepo_And_CatchInjectedDefects), Doctor_TenDimensionsPassOnUltraRepo_And_CatchInjectedDefects);
            Run(nameof(Upgrade_ShadowStagedUpgrade_ConflictGate_And_Rollback), Upgrade_ShadowStagedUpgrade_ConflictGate_And_Rollback);

            Console.WriteLine($"HCGF Multi-Platform, Simulation, Doctor & Upgrade Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Debug_CommandRegistry_NullRelease_And_LiveSimulationPlaybook()
        {
            var reg = new DebugCommandRegistry();
            var invoked = 0;
            using (reg.Register("Economy", "AddCoins", () => invoked++))
            {
                Assert(reg.TryInvoke("AddCoins") && invoked == 1, "DebugCommandRegistry invoke failed");
            }
            Assert(!reg.TryInvoke("AddCoins"), "Disposing command registration must unregister");

            // Release NullDebugCommandRegistry is a zero-overhead no-op
            var nullReg = new NullDebugCommandRegistry();
            using (nullReg.Register("Economy", "AddCoins", () => invoked++)) { }
            Assert(invoked == 1, "NullDebugCommandRegistry must not execute");

            // Live runtime Simulation Center playbook using typed 7-domain SimulationFaultSnapshot
            var faultSource = new RuntimeSimulationFaultSource();
            var report = SimulationScenarioRunner.Run("ad_and_storage_outage", faultSource, new[]
            {
                new SimulationStep(
                    "InjectAdLostCallback",
                    f => f.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                        SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Lost,
                        SimulatedPurchaseOutcome.Success, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal,
                        SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.Default)),
                    () => faultSource.IsActive && faultSource.Current.AdCallbackMode == SimulatedAdCallbackMode.Lost),
                new SimulationStep(
                    "InjectStorageQuota",
                    f => f.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                        SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal,
                        SimulatedPurchaseOutcome.Success, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Full,
                        SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.Default)),
                    () => faultSource.IsActive && faultSource.Current.StorageCapacity == SimulatedStorageCapacity.Full)
            });
            Assert(report.Succeeded && report.PassedSteps == 2, "SimulationScenarioRunner failed");
            Assert(!faultSource.IsActive, "Runner must clean up active faults in finally");
        }

        private static void Adapters_Native_WeChat_Douyin_ProtocolFamiliesAndCapabilities()
        {
            var nativeUnbridged = new NativePlatformService();
            Assert(!nativeUnbridged.LoginAsync().GetAwaiter().GetResult().Succeeded, "Unbridged NativePlatformService must fail honestly (NotReady)");
            var nativeIap = new NativeReceiptPullPurchaseChannel("apple");
            Assert(!nativeUnbridged.IsMiniGame && nativeIap.ProtocolFamily == PurchaseProtocolFamily.ReceiptPull, "Native adapter mismatch");

            // WeChat MiniGame core adapters (direct official WeChatWASM C# bridge delegates, zero .jslib)
            var wxUnbridged = new WeChatPlatformService();
            Assert(!wxUnbridged.LoginAsync().GetAwaiter().GetResult().Succeeded, "Unbridged WeChatPlatformService must fail honestly (NotReady)");
            var wxIosIap = new WeChatMidasPurchaseChannel(isIosMiniGame: true);
            var wxAndIap = new WeChatMidasPurchaseChannel(isIosMiniGame: false);
            Assert(wxUnbridged.IsMiniGame && wxUnbridged.Kind == PlatformKind.WeChatMiniGame, "WeChat platform mismatch");
            Assert(wxIosIap.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll && wxIosIap.PaymentCapability == StorePaymentCapability.CustomerServiceRedirect, "WeChat iOS capability mismatch");
            Assert(wxAndIap.PaymentCapability == StorePaymentCapability.DirectIap, "WeChat Android capability mismatch");

            var wxCfg = new WeChatAdapterConfig { RewardedAdUnitId = "wx_rv_default", MidasOfferId = "offer_1" };
            wxCfg.PlacementAdUnitOverrides["revive"] = "wx_rv_revive";
            wxCfg.SkuBuyQuantities["pack_60"] = 60;
            Assert(wxCfg.ResolveAdUnitId("revive", wxCfg.RewardedAdUnitId) == "wx_rv_revive" && wxCfg.ResolveBuyQuantity("pack_60") == 60, "WeChatAdapterConfig resolution failed");

            var wxKv = new Dictionary<string, string>(StringComparer.Ordinal);
            var wxStore = new MiniGameSyncBucketStore(new WeChatStorageBridge(
                hasKey: k => wxKv.ContainsKey(k),
                getString: k => wxKv[k],
                setString: (k, v) => wxKv[k] = v,
                deleteKey: k => wxKv.Remove(k),
                getRemainingBytes: () => 5120L));
            Assert(wxStore.WriteSlotBytes("u1", HCGF.Contracts.Save.SaveBucket.Prefs, 0, new byte[] { 1, 2, 3 }) == HCGF.Contracts.Save.BucketWriteOutcome.Succeeded, "WeChatStorageBridge write failed");
            Assert(wxStore.ReadSlotBytes("u1", HCGF.Contracts.Save.SaveBucket.Prefs, 0)?.Length == 3 && wxStore.GetRemainingCapacityBytes() == 5120L, "WeChatStorageBridge read/quota failed");

            var wxVibrated = HCGF.Contracts.Platform.HapticIntensity.None;
            var wxDriver = new WeChatHapticsDriver(i => wxVibrated = i);
            var wxHaptics = new HapticsService(driver: wxDriver);
            wxHaptics.Play(HCGF.Contracts.Platform.HapticIntensity.Medium);
            Assert(wxVibrated == HCGF.Contracts.Platform.HapticIntensity.Medium, "WeChatHapticsDriver bridge failed");

            var wxBannerVisible = false;
            var wxAds = new WeChatAdMediationProvider(
                rewardedBridge: (p, op, ct) => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed($"wx_rv:{p}")),
                interstitialBridge: (p, ct) => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed($"wx_int:{p}")),
                showBannerBridge: _ => { wxBannerVisible = true; return true; },
                hideBannerBridge: () => wxBannerVisible = false);
            Assert(wxAds.CheckReadiness().IsReady && wxAds.ShowBanner("hud") && wxBannerVisible, "WeChatAdMediationProvider banner show failed");
            wxAds.HideBanner();
            Assert(!wxBannerVisible && wxAds.ShowRewardedAsync("revive", HCGF.Kernel.Identity.OperationId.Parse("op_wx_rv_1")).GetAwaiter().GetResult().Succeeded, "WeChatAdMediationProvider rewarded/hide failed");

            // Douyin MiniGame core adapters (direct official TTSDK C# bridge delegates, zero .jslib)
            var tt = new DouyinPlatformService();
            var recStarted = false;
            var recStopped = false;
            var rec = new DouyinGameRecorderService(
                shareBridge: _ => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed("tt_video")),
                startBridge: () => recStarted = true,
                stopBridge: () => recStopped = true);
            var side = new DouyinSidebarService(_ => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed("tt_sidebar"))) { EnteredFromSidebar = true };
            var ttIap = new DouyinPurchaseChannel();
            Assert(tt.IsMiniGame && rec.IsSupported && side.IsSupported && ttIap.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll, "Douyin adapter mismatch");
            rec.StartRecording();
            Assert(rec.IsRecording && recStarted, "Douyin recorder start failed");
            rec.StopRecording();
            Assert(!rec.IsRecording && recStopped && side.CheckEnteredFromSidebarAsync().GetAwaiter().GetResult(), "Douyin sidebar/recorder failed");

            var ttCfg = new DouyinAdapterConfig { RewardedAdUnitId = "tt_rv_default", ZoneId = "1" };
            ttCfg.SkuBuyQuantities["pack_120"] = 120;
            Assert(ttCfg.ResolveAdUnitId("other", ttCfg.RewardedAdUnitId) == "tt_rv_default" && ttCfg.ResolveBuyQuantity("pack_120") == 120, "DouyinAdapterConfig resolution failed");

            var ttKv = new Dictionary<string, string>(StringComparer.Ordinal);
            var ttStore = new MiniGameSyncBucketStore(new DouyinStorageBridge(
                hasKey: k => ttKv.ContainsKey(k),
                getString: k => ttKv[k],
                setString: (k, v) => ttKv[k] = v,
                deleteKey: k => ttKv.Remove(k)));
            Assert(ttStore.WriteSlotBytes("u2", HCGF.Contracts.Save.SaveBucket.HotProgress, 1, new byte[] { 9, 8 }) == HCGF.Contracts.Save.BucketWriteOutcome.Succeeded, "DouyinStorageBridge write failed");
            Assert(ttStore.ReadSlotBytes("u2", HCGF.Contracts.Save.SaveBucket.HotProgress, 1)?.Length == 2, "DouyinStorageBridge read failed");

            var ttAds = new DouyinAdMediationProvider(
                rewardedBridge: (p, op, ct) => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed($"tt_rv:{p}")));
            Assert(ttAds.CheckReadiness().IsReady && ttAds.ShowRewardedAsync("bonus", HCGF.Kernel.Identity.OperationId.Parse("op_tt_rv_1")).GetAwaiter().GetResult().Succeeded, "DouyinAdMediationProvider failed");
        }

        private static void Platforms_FourProfilesValid_And_IsolatedSyncPreservesProtectedFiles()
        {
            var errs = TargetPlatformSyncEngine.ValidateProfiles(RepoRoot);
            Assert(errs.Count == 0, "Ultra repo Platform Profiles invalid: " + string.Join("; ", errs));

            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyFile(RepoRoot, tmp, "Assets/Settings/Platforms/WeChatMiniGame.profile.json");
                CopyFile(RepoRoot, tmp, "Assets/Game/Core/Game.Core.asmdef");

                // Pre-plant a protected minigame.json inside TargetPlatforms/Demo_WeChatMiniGame
                var protectedFile = Path.Combine(tmp, "TargetPlatforms/Demo_WeChatMiniGame/minigame.json");
                Directory.CreateDirectory(Path.GetDirectoryName(protectedFile));
                File.WriteAllText(protectedFile, "{\"appid\":\"wx_secret_keep_me\"}");

                var rep = TargetPlatformSyncEngine.SyncToTargetPlatform(tmp, "Demo", "WeChatMiniGame");
                Assert(rep.Succeeded && rep.CopiedFiles >= 2, "Platform sync failed: " + string.Join("; ", rep.Errors));
                Assert(rep.PreservedProtectedFiles.Contains("minigame.json"), "Protected minigame.json not reported");
                Assert(File.ReadAllText(protectedFile).Contains("wx_secret_keep_me"), "Protected minigame.json was overwritten!");
                Assert(File.Exists(Path.Combine(tmp, "TargetPlatforms/Demo_WeChatMiniGame/Assets/Game/Core/Game.Core.asmdef")), "Synced game file missing");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void Doctor_TenDimensionsPassOnUltraRepo_And_CatchInjectedDefects()
        {
            var rep = ProjectDoctorEngine.RunAll(RepoRoot);
            Assert(rep.Passed && rep.DimensionCount == 10, "Ultra repo failed 10-dimension Doctor:\n" +
                string.Join("\n", rep.Findings.Where(f => f.Severity != DoctorSeverity.Ok).Select(f => $"{f.Dimension}: {f.Cause}")));

            // Inject duplicate [HcgfWindow] Address in a temp workspace -> UIRegistration catches it!
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-doc-" + Guid.NewGuid().ToString("N"));
            try
            {
                var d = Path.Combine(tmp, "Assets/Game/Features/Dup");
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "A.cs"), "[HcgfWindow(Address = \"ui/same\")] public class A {}");
                File.WriteAllText(Path.Combine(d, "B.cs"), "[HcgfWindow(Address = \"ui/same\")] public class B {}");
                var bad = ProjectDoctorEngine.RunAll(tmp);
                Assert(bad.Findings.Any(f => f.Dimension == "UIRegistration" && f.Severity == DoctorSeverity.Error),
                    "Doctor failed to detect duplicate [HcgfWindow] address");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void Upgrade_ShadowStagedUpgrade_ConflictGate_And_Rollback()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-upg-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyFile(RepoRoot, tmp, "Assets/Game/Core/Game.Core.asmdef");
                CopyFile(RepoRoot, tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                CopyFile(RepoRoot, tmp, "Assets/Settings/Platforms/Android.profile.json");
                CopyFile(RepoRoot, tmp, "Assets/Settings/Platforms/iOS.profile.json");
                CopyFile(RepoRoot, tmp, "Assets/Settings/Platforms/WeChatMiniGame.profile.json");
                CopyFile(RepoRoot, tmp, "Assets/Settings/Platforms/DouyinMiniGame.profile.json");
                ProjectLockManager.GenerateAndWriteAll(tmp);

                // 1. Clean shadow-staged upgrade 1.0.0 -> 1.2.0 succeeds!
                var ok = FrameworkUpgradeEngine.ExecuteUpgrade(tmp, "1.2.0");
                Assert(ok.Succeeded, "Clean upgrade failed: " + string.Join("; ", ok.VerificationErrors));
                Assert(File.ReadAllText(Path.Combine(tmp, "ProjectSettings/HCGF/hcgf-lock.json")).Contains("\"1.2.0\""), "Target version not written");

                // 2. Rollback via TransactionalPlanExecutor.RecoverLatest restores 1.0.0!
                var rec = TransactionalPlanExecutor.RecoverLatest(tmp);
                Assert(rec.Succeeded, "Upgrade rollback failed: " + rec.Error);
                Assert(File.ReadAllText(Path.Combine(tmp, "ProjectSettings/HCGF/hcgf-lock.json")).Contains("\"1.0.0\""), "Rollback did not restore 1.0.0");

                // 3. Manual tamper to managed .g.cs MUST block upgrade!
                File.AppendAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"), "// manual hack\n");
                var blocked = FrameworkUpgradeEngine.PlanUpgrade(tmp, "1.2.0");
                Assert(!blocked.CanApply && blocked.BusinessConflicts.Count > 0, "Conflict gate failed to block tampered .g.cs");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void CopyFile(string srcRoot, string dstRoot, string rel)
        {
            var src = Path.Combine(srcRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            var dst = Path.Combine(dstRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true);
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.framework")))
                dir = dir.Parent;
            return dir?.FullName ?? Directory.GetCurrentDirectory();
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
