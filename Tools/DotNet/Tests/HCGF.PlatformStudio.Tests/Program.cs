using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.Native;
using HCGF.Adapter.WeChat;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Platform;
using HCGF.Debug;
using HCGF.Platform;
using HCGF.Kernel.Results;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;
using HCGF.Tooling.Core.Upgrade;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static readonly string RepoRoot = FindRepoRoot();
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(SavePerformance), SavePerformance);
            Run(nameof(DouyinSharedBudget), DouyinSharedBudget);
            Run(nameof(HostIdentityPolicy), HostIdentityPolicy);
            Run(nameof(PlatformRequests_PreCancelled), PlatformRequests_PreCancelled);
            Run(nameof(PlatformRequests_Recovery), PlatformRequests_Recovery);
            Run(nameof(TriggerGC_PlatformDelegatesAndFallback), TriggerGC_PlatformDelegatesAndFallback);
            Run(nameof(WeChatHostStorage), WeChatHostStorage);
            Run(nameof(NativeReceiptConfirmation), NativeReceiptConfirmation);
            Run(nameof(WeChatPaymentBinding), WeChatPaymentBinding);
            Run(nameof(DouyinSidebar_LatestShowOnly), DouyinSidebar_LatestShowOnly);
            Run(nameof(DouyinPaymentBinding), DouyinPaymentBinding);
            Run(nameof(WithdrawalDuringAdLoad), WithdrawalDuringAdLoad);
            Run(nameof(PlatformAdReadiness), PlatformAdReadiness);
            Run(nameof(WeChatRewarded), WeChatRewarded);
            Run(nameof(WeChatInterstitial), WeChatInterstitial);
            Run(nameof(DouyinRewarded), DouyinRewarded);
            Run(nameof(DouyinInterstitial), DouyinInterstitial);
            Run(nameof(Wave3_WeChatOnErrorDuringInitialRetry_And_BannerDestroy), Wave3_WeChatOnErrorDuringInitialRetry_And_BannerDestroy);
            Run(nameof(Wave3_DynamicIosDetection_And_PaymentCallbackTimeout), Wave3_DynamicIosDetection_And_PaymentCallbackTimeout);
            Run(nameof(AdCallbacks_FirstSignalAndTimeout), AdCallbacks_FirstSignalAndTimeout);
            Run(nameof(Recorder_SessionCallbacks), Recorder_SessionCallbacks);
            Run(nameof(Recorder_DuplicateStartAndMissingBridge), Recorder_DuplicateStartAndMissingBridge);
            Run(nameof(Debug_ReleaseInstallerRejectsLiveBindings), Debug_ReleaseInstallerRejectsLiveBindings);
            Run(nameof(Debug_CommandRegistry_NullRelease_And_LiveSimulationPlaybook), Debug_CommandRegistry_NullRelease_And_LiveSimulationPlaybook);
            Run(nameof(Adapters_Native_WeChat_Douyin_ProtocolFamiliesAndCapabilities), Adapters_Native_WeChat_Douyin_ProtocolFamiliesAndCapabilities);
            Run(nameof(Platforms_RebaseExternalPackagesAndPreserveTargetLock), Platforms_RebaseExternalPackagesAndPreserveTargetLock);
            Run(nameof(Platforms_FourProfilesValid_And_IsolatedSyncPreservesProtectedFiles), Platforms_FourProfilesValid_And_IsolatedSyncPreservesProtectedFiles);
            Run(nameof(Doctor_TenDimensionsPassOnUltraRepo_And_CatchInjectedDefects), Doctor_TenDimensionsPassOnUltraRepo_And_CatchInjectedDefects);
            Run(nameof(Upgrade_LocalPackageVersionAndShadowCatalog), Upgrade_LocalPackageVersionAndShadowCatalog);
            Run(nameof(Upgrade_ShadowStagedUpgrade_ConflictGate_And_Rollback), Upgrade_ShadowStagedUpgrade_ConflictGate_And_Rollback);

            Console.WriteLine($"HCGF Multi-Platform, Simulation, Doctor & Upgrade Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void TriggerGC_PlatformDelegatesAndFallback()
        {
            int wxCalls = 0, ttCalls = 0;
            IPlatformService wx = new WeChatPlatformService(triggerGcBridge: () => wxCalls++);
            IPlatformService tt = new DouyinPlatformService(triggerGcBridge: () => ttCalls++);
            wx.TriggerGC();
            Assert(wxCalls == 1 && ttCalls == 0, "WeChat delegate routing");
            tt.TriggerGC();
            Assert(wxCalls == 1 && ttCalls == 1, "Douyin delegate routing");

            // Isolated .NET process only. Do not schedule collection on a gameplay tick.
            foreach (IPlatformService fallback in new IPlatformService[]
                     { new DefaultPlatformService(), new WeChatPlatformService(), new DouyinPlatformService() })
            {
                int before = GC.CollectionCount(GC.MaxGeneration);
                fallback.TriggerGC();
                Assert(GC.CollectionCount(GC.MaxGeneration) > before, "No managed collection for " + fallback.Kind);
            }
        }

        private static void WeChatHostStorage()
        {
            const HCGF.Contracts.Save.SaveBucket bucket = HCGF.Contracts.Save.SaveBucket.HotProgress;
            var store = new MiniGameSyncBucketStore(new WeChatSdkBridge(null).CreateStorageBridge());
            int reads = 0;
            string host = "AQID";
            string key = null;
            bool drop = false;
            WeChatWASM.WX.InvokeHost = (sdk, method, args) =>
            {
                if (sdk != "HcgfWeChatStorage" || !(args[0] is string slot) || !slot.EndsWith("_1_s0"))
                    throw new InvalidOperationException("Unexpected storage call");
                key ??= slot;
                if (key != slot) throw new InvalidOperationException("Unexpected slot");
                if (method == "read") reads++;
                if (method == "read") return host == null ? "0" : "\"" + host + "\"";
                if (method == "writeVerified")
                {
                    if (!drop) host = (string)args[1];
                    return host == (string)args[1] ? "1" : "-1";
                }
                if (method == "remove") host = null;
                return "1";
            };
            try
            {
                var payload = new byte[] { 4, 5, 6 };
                Assert(store.ReadSlotBytes("a", bucket, 0)?.Length == 3, "Existing host slot must survive SDK migration");
                drop = true;
                Assert(store.WriteSlotBytes("a", bucket, 0, payload) == HCGF.Contracts.Save.BucketWriteOutcome.Indeterminate,
                    "Dropped host write must not commit");
                drop = false;
                Assert(store.WriteSlotBytes("a", bucket, 0, payload) == HCGF.Contracts.Save.BucketWriteOutcome.Succeeded &&
                    reads == 1 && host == "BAUG", "Host write/readback mismatch");
                host = "not-base64!";
                Assert(store.ReadSlotBytes("a", bucket, 0) is { Length: 0 }, "Corruption hidden as absence");
                host = null;
                Assert(store.ReadSlotBytes("a", bucket, 0) == null, "Missing slot should be absent");
                var droppedDelete = new MiniGameSyncBucketStore(new DelegateSyncStorageBridge(
                    getString: _ => "AQID", deleteKey: _ => { }));
                bool deleteFailed = false;
                try { droppedDelete.DeleteScope("guest"); }
                catch (IOException) { deleteFailed = true; }
                Assert(deleteFailed, "Dropped host deletion must not report success");
                WeChatWASM.WX.InvokeHost = (_, _, _) => "-1";
                Assert(store.WriteSlotBytes("a", bucket, 0, payload) == HCGF.Contracts.Save.BucketWriteOutcome.Indeterminate,
                    "Host refusal must be indeterminate");
                foreach (var failing in new[] { store, new MiniGameSyncBucketStore(new DelegateSyncStorageBridge()) })
                {
                    bool failed = false;
                    try { failing.ReadSlotBytes("a", bucket, 0); }
                    catch (IOException) { failed = true; }
                    Assert(failed, "Storage outage mistaken for empty save");
                }
            }
            finally { WeChatWASM.WX.InvokeHost = null; }
        }

        private sealed class ReleaseBindings : IServiceRegistrar, IModuleInstallContext
        {
            public bool IsDevelopmentBuild => false;
            public HcgfPlatforms ActivePlatform => HcgfPlatforms.WeChatMiniGame;
            public T GetSettingsOrDefault<T>() where T : class, new() => new T();
            public int Commands, Faults;
            public void RegisterSingleton<T, C>() where T : class, C
            {
                Assert(typeof(C) == typeof(IDebugCommandRegistry) && typeof(T) == typeof(NullDebugCommandRegistry),
                    "Unexpected release command implementation");
                Commands++;
            }
            public void RegisterInstance<T>(T instance) where T : class
            {
                Assert(typeof(T) == typeof(ISimulationFaultSource) && ReferenceEquals(instance, NullSimulationFaultSource.Instance),
                    "Live fault source exposed in release");
                Faults++;
            }
            public void RegisterSingleton<T>() where T : class => throw new InvalidOperationException();
            public void RegisterSingleton<T, C, D>() where T : class, C, D => throw new InvalidOperationException();
            public void RegisterSingletonAsSelfAnd<T, C>() where T : class, C => throw new InvalidOperationException();
            public void RegisterSingletonAsSelfAnd<T, C, D>() where T : class, C, D => throw new InvalidOperationException();
            public void RegisterTransient<T, C>() where T : class, C => throw new InvalidOperationException();
            public void RegisterFactory<T>(Func<IServiceResolver, T> factory, bool singleton = true) => throw new InvalidOperationException();
        }

        private static void DouyinSidebar_LatestShowOnly()
        {
            var bridge = new DouyinSdkBridge(null);
            bool Entered() => bridge.CheckEnteredFromSidebarAsync().GetAwaiter().GetResult();
            void Show(string from, string location) => bridge.CheckSidebarReturn(new Dictionary<string, object>
                { ["launchFrom"] = from, ["location"] = location });

            Assert(!Entered(), "Scene availability is not an entry");
            Show("homepage", "other");
            Assert(!Entered(), "Homepage alone is not sidebar entry");
            Show("other", "sidebar_card");
            Assert(!Entered(), "Missing homepage");
            Show("homepage", "sidebar_card_extra");
            Assert(!Entered(), "Partial match");
            bridge.CheckSidebarReturn(new Dictionary<string, object> { ["scene"] = "021036" });
            Assert(!Entered(), "Shared scene alone is ambiguous");
            Show("homepage", "sidebar_card");
            Assert(Entered() && Entered(), "Sidebar return");
            bridge.CheckSidebarReturn(null);
            Assert(!Entered(), "Normal resume retained stale sidebar state");
            Show("homepage", "sidebar_card");
            Show("search", "other");
            Assert(!Entered(), "Other entry retained stale sidebar state");
            Show("homepage", "homepage_expand");
            Assert(Entered(), "Expanded sidebar entry");
            TTSDK.TT.LaunchEnvironment = new TTSDK.ContainerEnv { From = "homepage", Location = "sidebar_card" };
            try
            {
                var cold = new DouyinSdkBridge(null);
                cold.InitializeAsync().GetAwaiter().GetResult();
                Assert(cold.CheckEnteredFromSidebarAsync().GetAwaiter().GetResult(), "Cold entry");
                cold.CheckSidebarReturn(new Dictionary<string, object>());
                Assert(!cold.CheckEnteredFromSidebarAsync().GetAwaiter().GetResult(), "Cold entry reused");
                TTSDK.TT.SidebarNavigations = 0;
                TTSDK.TT.CheckSceneHandler = callback => callback(false);
                Assert(!cold.NavigateToSidebarAsync().GetAwaiter().GetResult().Succeeded, "Unsupported scene");
                Action<bool> late = null;
                TTSDK.TT.CheckSceneHandler = callback => late = callback;
                using var cts = new System.Threading.CancellationTokenSource();
                var pending = cold.NavigateToSidebarAsync(cts.Token);
                cts.Cancel();
                late(true);
                Assert(pending.GetAwaiter().GetResult().Status == OperationStatus.Cancelled &&
                    TTSDK.TT.SidebarNavigations == 0, "Late check must not navigate");
                TTSDK.TT.CheckSceneHandler = null;
                Assert(cold.NavigateToSidebarAsync().GetAwaiter().GetResult().Succeeded &&
                    TTSDK.TT.SidebarNavigations == 1 && !cold.CheckEnteredFromSidebarAsync().GetAwaiter().GetResult(),
                    "Navigation must not confirm re-entry");
            }
            finally
            {
                TTSDK.TT.LaunchEnvironment = null;
                TTSDK.TT.CheckSceneHandler = null;
                TTSDK.TT.SidebarNavigations = 0;
            }
        }

        private sealed class RecorderProbe : IDouyinRecorderBridge
        {
            public bool RecorderAvailable => true;
            public Action Started;
            public Action<string> Complete;
            public Action<int> Error;
            public string Shared;
            public bool Accept = true;
            public int Stops;
            public bool StartRecording(bool audio, int seconds, Action started, Action<int> error, Action<string> complete)
            {
                Assert(!audio && seconds == 30, "Wrong capture settings");
                Started = started;
                Complete = complete;
                Error = error;
                return Accept;
            }
            public bool StopRecording(Action<string> complete, Action<int> error)
            {
                Stops++;
                Complete = complete;
                Error = error;
                return Accept;
            }
            public Cysharp.Threading.Tasks.UniTask<HCGF.Kernel.Results.OperationResult> ShareRecordingAsync(
                string path, System.Threading.CancellationToken ct)
            {
                Shared = path;
                return Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed());
            }
        }

        private static void AdCallbacks_FirstSignalAndTimeout()
        {
            var expired = OperationResult.PendingRecovery(new ErrorCode("ad_timeout"));
            using var close = new AdCallback(expired);
            Assert(close.TrySetResult(OperationResult.Cancelled()) &&
                !close.TrySetResult(OperationResult.Completed()) && close.Task.GetAwaiter().GetResult().IsCancelled,
                "A cancelled ad must not be upgraded to completed");
            using var lost = new AdCallback(expired, 25);
            Assert(lost.Task.GetAwaiter().GetResult().IsPendingRecovery && !lost.IsPending &&
                !lost.TrySetResult(OperationResult.Completed()), "No award on late completion");
            using var disposed = new AdCallback(expired);
            disposed.Dispose();
            Assert(disposed.Task.GetAwaiter().GetResult().IsCancelled, "Disposal must end the wait");
        }

        private static void Recorder_SessionCallbacks()
        {
            var probe = new RecorderProbe();
            var clock = new HCGF.Kernel.Time.ManualClock();
            var rec = DouyinGameRecorderService.FromBridge(probe, clock);
            rec.StartSilentRecording(30);
            Assert(!rec.IsRecording && rec.State == RecordingState.Starting, "Unconfirmed recording");
            rec.DiscardRecording();
            probe.Started();
            rec.StopRecording();
            Assert(probe.Stops == 1 && rec.State == RecordingState.Stopping, "Deferred stop");
            var stale = probe.Complete;
            stale("discard");
            Assert(rec.State == RecordingState.Discarded, "Discard ignored");
            rec.StartSilentRecording(30);
            probe.Started();
            stale("old");
            rec.ShareRecordingAsync().GetAwaiter().GetResult();
            Assert(rec.IsRecording && probe.Shared == null, "Stale callback");
            probe.Complete("new");
            probe.Error(42);
            rec.ShareRecordingAsync(new System.Threading.CancellationToken(true)).GetAwaiter().GetResult();
            Assert(probe.Shared == null, "Cancelled share");
            rec.ShareRecordingAsync().GetAwaiter().GetResult();
            Assert(probe.Shared == "new", "Auto completion lost");
            probe.Shared = null;
            probe.Accept = false;
            rec.StartSilentRecording(30);
            rec.ShareRecordingAsync().GetAwaiter().GetResult();
            Assert(probe.Shared == null && rec.State == RecordingState.Failed, "Refused start reused clip");
            probe.Accept = true;
            rec.StartSilentRecording(30);
            probe.Started();
            probe.Accept = false;
            rec.StopRecording();
            probe.Complete("late");
            Assert(rec.State == RecordingState.Failed, "Stop failure lost");
            probe.Accept = true;
            rec.StartSilentRecording(30);
            probe.Started();
            rec.DiscardRecording();
            var late = probe.Complete;
            clock.AdvanceMilliseconds(10001);
            Assert(rec.State == RecordingState.Failed && rec.LastError == -4, "Missing stop never expired");
            rec.StartSilentRecording(30);
            probe.Started();
            late("timeout");
            Assert(rec.IsRecording, "Late stop hijacked new session");
            clock.AdvanceMilliseconds(40001);
            probe.Complete("too late");
            Assert(rec.State == RecordingState.Failed, "Late auto-completion accepted");
            rec.StartSilentRecording(30);
            int previousStops = probe.Stops;
            clock.AdvanceMilliseconds(10001);
            probe.Started();
            Assert(rec.State == RecordingState.Failed && probe.Stops == previousStops + 1, "Missing start not stopped");
        }

        private static void Recorder_DuplicateStartAndMissingBridge()
        {
            int starts = 0;
            var rec = new DouyinGameRecorderService(
                _ => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed()),
                () => starts++, () => { });
            rec.StartRecording();
            rec.StartRecording();
            Assert(starts == 1, "Duplicate recording command");
            var partial = new DouyinGameRecorderService(
                _ => Cysharp.Threading.Tasks.UniTask.FromResult(HCGF.Kernel.Results.OperationResult.Completed()));
            partial.StartRecording();
            Assert(!partial.IsSupported && !partial.IsRecording, "Missing recorder accepted");
        }

        private static void Debug_ReleaseInstallerRejectsLiveBindings()
        {
            var bindings = new ReleaseBindings();
            new DebugModuleInstaller().Install(bindings, bindings);
            Assert(bindings.Commands == 1 && bindings.Faults == 1, "Missing release null bindings");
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

            var hits = 0;
            Action tick = () => hits++;
            var old = reg.Register(" Panel ", " Tick ", tick);
            using (reg.Register("Panel", "Tick", tick))
            {
                old.Dispose();
                old.Dispose();
                Assert(reg.TryInvoke("Tick") && hits == 1, "Stale registration removed its replacement");
            }
            Assert(!reg.TryInvoke("Tick"), "Current owner must still unregister");

            using (reg.Register("Other", "Tick", () => hits += 10))
            using (reg.Register("Panel", "Tick", tick))
            {
                Assert(reg.TryInvoke(" Panel ", " Tick ") && hits == 2, "Wrong command group");
                Assert(!reg.TryInvoke("Missing", "Tick"), "Unexpected group fallback");
                reg.Unregister("Tick");
                Assert(reg.Commands.Count == 0, "Unregister must release both groups");
            }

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
            Assert(!nativeUnbridged.ShareAsync("demo").GetAwaiter().GetResult().Succeeded, "unbound native share");
            using var request = new System.Threading.CancellationTokenSource();
            var native = new NativePlatformService(
                ct => Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult<string>.Completed(
                    ct == request.Token ? "demo-user" : "wrong-token")),
                (title, image, ct) => Cysharp.Threading.Tasks.UniTask.FromResult(
                    title == "demo" && image == "demo.png" && ct == request.Token
                        ? OperationResult.Completed() : OperationResult.Rejected(ErrorCode.InvalidArgument)));
            Assert(native.LoginAsync(request.Token).GetAwaiter().GetResult().Value == "demo-user", "native login forwarding");
            Assert(native.ShareAsync("demo", "demo.png", request.Token).GetAwaiter().GetResult().Succeeded, "native share forwarding");
            Assert(!native.ShareAsync("wrong", "demo.png", request.Token).GetAwaiter().GetResult().Succeeded, "native share rejection");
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
            int wxEvents = 0, ttEvents = 0;
            wxAds.RevenueObserved += _ => wxEvents++;
            ttAds.RevenueObserved += _ => ttEvents++;
            var observation = new AdRevenueInfo("lab", "unit", "sample", "reward", 0.1, "test");
            wxAds.NotifyRevenueObserved(observation);
            ttAds.NotifyRevenueObserved(observation);
            Assert(wxEvents == 1 && ttEvents == 1, "adapter revenue notification");
            Assert(ttAds.CheckReadiness().IsReady && ttAds.ShowRewardedAsync("bonus", HCGF.Kernel.Identity.OperationId.Parse("op_tt_rv_1")).GetAwaiter().GetResult().Succeeded, "DouyinAdMediationProvider failed");
        }

        private static void Platforms_RebaseExternalPackagesAndPreserveTargetLock()
        {
            var root = Path.Combine(Path.GetTempPath(), "hcgf-upm-" + Guid.NewGuid().ToString("N"));
            var game = Path.Combine(root, "Samples", "Game");
            try
            {
                CopyFile(RepoRoot, game, "Assets/Settings/Platforms/WeChatMiniGame.profile.json");
                var packages = Path.Combine(game, "Packages");
                Directory.CreateDirectory(packages);
                var source = Path.Combine(root, "Shared Packages", "Core");
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "package.json"), "{\"name\":\"com.hcgf.framework\"}");
                const string spec = "file:../../../Shared Packages/Core";
                const string manifest = "{\"dependencies\":{\"com.hcgf.framework\":\"" + spec + "\",\"embedded\":\"file:my-lib\"}}";
                File.WriteAllText(Path.Combine(packages, "manifest.json"), manifest);
                File.WriteAllText(Path.Combine(packages, "packages-lock.json"),
                    "{\"dependencies\":{\"com.hcgf.framework\":{\"version\":\"" + spec + "\"}}}");
                var first = TargetPlatformSyncEngine.SyncToTargetPlatform(game, "Orbit", "WeChatMiniGame");
                Assert(first.Succeeded, string.Join("; ", first.Errors));
                var output = Path.Combine(first.TargetDirectory, "Packages");
                var targetManifest = Path.Combine(output, "manifest.json");
                var targetLock = Path.Combine(output, "packages-lock.json");
                const string rebased = "file:../../../../../Shared Packages/Core";
                Assert(File.ReadAllText(targetManifest) == manifest.Replace(spec, rebased), "UPM manifest relative path drift");
                Assert(File.ReadAllText(targetLock).Contains(rebased), "UPM lock relative path drift");
                Assert(File.ReadAllText(Path.Combine(packages, "manifest.json")) == manifest, "Source manifest changed");

                var custom = File.ReadAllText(targetManifest) + "\n";
                File.WriteAllText(targetManifest, custom);
                File.WriteAllText(targetLock, "platform-owned");
                var second = TargetPlatformSyncEngine.SyncToTargetPlatform(game, "Orbit", "WeChatMiniGame");
                Assert(second.Succeeded && File.ReadAllText(targetManifest) == custom &&
                    File.ReadAllText(targetLock) == "platform-owned", "Target dependency state overwritten");

                File.WriteAllText(targetManifest, manifest);
                var marker = Path.Combine(first.TargetDirectory, "Assets/Game/Core/Probe.cs");
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                File.WriteAllText(marker, "existing");
                CopyFile(RepoRoot, game, "Assets/Game/Core/Game.Core.asmdef");
                var stale = TargetPlatformSyncEngine.SyncToTargetPlatform(game, "Orbit", "WeChatMiniGame");
                Assert(!stale.Succeeded && stale.CopiedFiles == 0 && File.Exists(marker) &&
                    File.ReadAllText(targetManifest) == manifest, "Broken protected references must stop sync before writes");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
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

        private static void Upgrade_LocalPackageVersionAndShadowCatalog()
        {
            var root = Path.Combine(Path.GetTempPath(), "hcgf-local-upgrade-" + Guid.NewGuid().ToString("N"));
            var game = Path.Combine(root, "Samples", "Game");
            try
            {
                const string package = "Packages/com.hcgf.framework/";
                foreach (var file in new[] { "package.json", "Runtime/HCGF.Runtime.asmdef", "Runtime/Providers/CoreRuntimeModule.cs" })
                    CopyFile(RepoRoot, root, package + file);
                foreach (var platform in new[] { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" })
                    CopyFile(RepoRoot, game, "Assets/Settings/Platforms/" + platform + ".profile.json");
                CopyFile(RepoRoot, game, "Assets/Game/Core/Game.Core.asmdef");
                CopyFile(RepoRoot, game, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
                Directory.CreateDirectory(Path.Combine(game, "Packages"));
                var manifest = Path.Combine(game, "Packages/manifest.json");
                const string local = "{\"dependencies\":{\"com.hcgf.framework\":\"file:../../../Packages/com.hcgf.framework\"}}";
                File.WriteAllText(manifest, local);
                var version = ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(Path.Combine(root, package + "package.json"))), "version");
                var original = ProjectLockManager.GenerateAndWriteAll(game, frameworkVersionOverride: "0.9.0");
                Assert(original.ResolvedModules.Contains("hcgf.runtime.core"), "Fixture must import a local package");
                var profile = Path.Combine(game, "ProjectSettings/HCGF/game-profile.json");
                var custom = File.ReadAllText(profile).Replace("{", "{\n  \"custom\": true,");
                File.WriteAllText(profile, custom);
                var applied = FrameworkUpgradeEngine.ExecuteUpgrade(game, version);
                Assert(applied.Succeeded, "Local upgrade failed: " + applied.Summary);
                var result = ToolingJson.ParseObject(File.ReadAllText(Path.Combine(game, "ProjectSettings/HCGF/hcgf-lock.json")));
                Assert(ToolingJson.GetStringArray(result, "resolvedModules").SequenceEqual(original.ResolvedModules),
                    "Relative UPM package lost in shadow staging");
                Assert(File.ReadAllText(manifest) == local && File.ReadAllText(profile) == custom, "User metadata changed");
                Assert(!FrameworkUpgradeEngine.PlanUpgrade(game, "99.0.0").CanApply, "Uninstalled local version was accepted");
                Assert(!FrameworkUpgradeEngine.PlanUpgrade(game, "999999999999.1.0").CanApply, "Oversized version was accepted");
                var newer = Path.Combine(game, ".hcgf/backups/20990101-010101-000-module");
                Directory.CreateDirectory(newer);
                Assert(!TransactionalPlanExecutor.RecoverLatest(game).Succeeded, "Incomplete backup reported success");
                File.WriteAllText(Path.Combine(newer, "backup-manifest.txt"), "ABSENT|probe.txt");
                File.WriteAllText(Path.Combine(game, "probe.txt"), "temporary");
                var recent = TransactionalPlanExecutor.RecoverLatest(game);
                Assert(recent.Succeeded && !File.Exists(Path.Combine(game, "probe.txt")), "Older upgrade won by prefix");
                Directory.Delete(newer, true);
                Assert(TransactionalPlanExecutor.RecoverLatest(game).Succeeded, "Recovery failed");
                File.Delete(Path.Combine(game, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"));
                Assert(!FrameworkUpgradeEngine.PlanUpgrade(game, version).CanApply, "Missing managed file was ignored");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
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
