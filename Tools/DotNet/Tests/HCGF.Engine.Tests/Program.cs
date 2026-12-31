using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Adapter.YooAsset;
using HCGF.Audio;
using HCGF.Config;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Time;
using HCGF.Network;
using HCGF.Platform;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Scaffolding;
using HCGF.UI;

namespace HCGF.Engine.Tests
{
    internal static partial class Program
    {
        private static readonly string RepoRoot = FindRepoRoot();
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(UI_CancelDuringScopeReset), UI_CancelDuringScopeReset);
            Run(nameof(Config_EmergencyStopInvalidatesFetch), Config_EmergencyStopInvalidatesFetch);
            Run(nameof(Config_CanceledReloadPreservesSnapshot), Config_CanceledReloadPreservesSnapshot);
            Run(nameof(Config_AtomicLoadAndCrossTableRefValidation), Config_AtomicLoadAndCrossTableRefValidation);
            Run(nameof(Localization_FallbackChainAndChangeEvent), Localization_FallbackChainAndChangeEvent);
            Run(nameof(RemoteConfig_InvalidValuesAndEligibilityChanges), RemoteConfig_InvalidValuesAndEligibilityChanges);
            Run(nameof(RemoteConfig_ReplayKeepsLastDistinctSnapshot), RemoteConfig_ReplayKeepsLastDistinctSnapshot);
            Run("ConfigFetch_MissingSource", () => CheckConfigFetch("MissingSource"));
            Run("ConfigFetch_Cancel", () => CheckConfigFetch("Cancel"));
            Run("ConfigFetch_NewerWins", () => CheckConfigFetch("NewerWins"));
            Run("ConfigFetch_PlayerReset", () => CheckConfigFetch("PlayerReset"));
            Run(nameof(RemoteConfig_FiveLayers_NaNRejection_And_DeterministicExperiments), RemoteConfig_FiveLayers_NaNRejection_And_DeterministicExperiments);
            Run(nameof(RemoteConfig_ExperimentSaveModel_PersistsAcrossRestart_And_FirstExposure), RemoteConfig_ExperimentSaveModel_PersistsAcrossRestart_And_FirstExposure);
            Run(nameof(Network_SameOriginCredentialGuard_CrLfReject_RetryAndNoPostRetry), Network_SameOriginCredentialGuard_CrLfReject_RetryAndNoPostRetry);
            Run(nameof(Network_UnityHttpService_HonorsLiveSimulationFaultSource), Network_UnityHttpService_HonorsLiveSimulationFaultSource);
            Run(nameof(Platform_MiniGame_EncodedQuotaAndSilentLoss), Platform_MiniGame_EncodedQuotaAndSilentLoss);
            Run(nameof(Platform_MiniGameSyncBucketStore_RoundTripAndHostError), Platform_MiniGameSyncBucketStore_RoundTripAndHostError);
            Run(nameof(Platform_DelegateSyncStorageBridge_RoundTrip_And_HostErrorPreservation), Platform_DelegateSyncStorageBridge_RoundTrip_And_HostErrorPreservation);
            Run(nameof(UI_PassiveMvp_WindowScope_RedDotTrie_And_PopupQueue), UI_PassiveMvp_WindowScope_RedDotTrie_And_PopupQueue);
            Run(nameof(UI_FullscreenCulling_InputBlockerHooks_And_DescriptorRegistration), UI_FullscreenCulling_InputBlockerHooks_And_DescriptorRegistration);
            Run(nameof(Assets_OwnerTagLeakDiagnostics_TracksAndClearsOnDispose), Assets_OwnerTagLeakDiagnostics_TracksAndClearsOnDispose);
            Run(nameof(Audio_DualFlagInterruptGuard_PrefsBucket_ThrottleAndLowMemory), Audio_DualFlagInterruptGuard_PrefsBucket_ThrottleAndLowMemory);
            Run(nameof(Haptics_PrefsBucket_Throttle_And_StrengthMapping), Haptics_PrefsBucket_Throttle_And_StrengthMapping);
            Run(nameof(YooAsset_InitProfileSelector_And_TagPreloadPauseResume), YooAsset_InitProfileSelector_And_TagPreloadPauseResume);
            Run(nameof(ConfigPipeline_JsonExport_Projection_RefCheck_LocParity_And_DriftCheck), ConfigPipeline_JsonExport_Projection_RefCheck_LocParity_And_DriftCheck);
            Run(nameof(ConfigPipeline_LubanNet10Probe_And_SingleSourceViolation), ConfigPipeline_LubanNet10Probe_And_SingleSourceViolation);
            Run(nameof(Scaffolding_RejectsExistingGameAndIncompleteTemplatesBeforeWrites), Scaffolding_RejectsExistingGameAndIncompleteTemplatesBeforeWrites);
            Run(nameof(Scaffolding_CreateGameFiveSteps_And_CreateFeatureVerticalSlice), Scaffolding_CreateGameFiveSteps_And_CreateFeatureVerticalSlice);
            Run(nameof(RejectDuplicatePopupWhileOpening), RejectDuplicatePopupWhileOpening);
            Run(nameof(BackCancelsPendingPopupAndReleasesFirstView), BackCancelsPendingPopupAndReleasesFirstView);
            Run(nameof(RefreshPopupResetsScopeAndCanBeCanceled), RefreshPopupResetsScopeAndCanBeCanceled);
            Run(nameof(DisposeDuringPopupOpenRejectsLateCallback), DisposeDuringPopupOpenRejectsLateCallback);
            Run(nameof(Wave3_UICloseDuringOpenRace_LayerCulling_MiniGameHash_And_FeedbackMute), Wave3_UICloseDuringOpenRace_LayerCulling_MiniGameHash_And_FeedbackMute);
            Run(nameof(V2_UnifiedWindowPresenter_AutoDescriptor_And_IUI_Facade), V2_UnifiedWindowPresenter_AutoDescriptor_And_IUI_Facade);
            Run(nameof(V2_UI_CloseAsync_PerButtonBusy_CommercialClick_And_AudioLazyPlay), V2_UI_CloseAsync_PerButtonBusy_CommercialClick_And_AudioLazyPlay);
            Run(nameof(UI_RejectReopenWhileClosing), UI_RejectReopenWhileClosing);
            Run(nameof(V2_IConfig_Facade_Aggregates_Tables_Remote_And_Experiments), V2_IConfig_Facade_Aggregates_Tables_Remote_And_Experiments);

            Console.WriteLine($"HCGF Engine & Pipeline Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Wave3_UICloseDuringOpenRace_LayerCulling_MiniGameHash_And_FeedbackMute()
        {
            // 1. MiniGameSyncBucketStore: no user:1 vs user_1 collision + HostError throws IOException instead of null!
            var kv = new Dictionary<string, string>(StringComparer.Ordinal);
            var hostFail = false;
            var bridge = new DelegateSyncStorageBridge(
                hasKey: k => hostFail ? throw new InvalidOperationException("host_io") : kv.ContainsKey(k),
                getString: k => hostFail ? throw new InvalidOperationException("host_io") : kv[k],
                setString: (k, v) => kv[k] = v,
                deleteKey: k => kv.Remove(k));
            var store = new MiniGameSyncBucketStore(bridge);
            store.WriteSlotBytes("user:1", SaveBucket.HotProgress, 0, new byte[] { 1, 2, 3 });
            store.WriteSlotBytes("user_1", SaveBucket.HotProgress, 0, new byte[] { 9, 8, 7 });
            var b1 = store.ReadSlotBytes("user:1", SaveBucket.HotProgress, 0);
            var b2 = store.ReadSlotBytes("user_1", SaveBucket.HotProgress, 0);
            Assert(b1 != null && b1[0] == 1 && b2 != null && b2[0] == 9, "MiniGameSyncBucketStore scope hash collision!");
            hostFail = true;
            var threwIo = false;
            try { store.ReadSlotBytes("user:1", SaveBucket.HotProgress, 0); }
            catch (IOException) { threwIo = true; }
            Assert(threwIo, "MiniGameSyncBucketStore ReadSlotBytes must throw IOException on HostError!");

            // 2. UIService Close<T>() during async OpenAsync<T>() race + Layer-ordered Fullscreen Culling!
            using var ui = new UIService();
            var gate = new UniTaskCompletionSource();
            ui.RegisterFactory(() => new SlowOpenPresenter(gate));
            var openTask = ui.OpenAsync<SlowOpenPresenter>();
            Assert(ui.Close<SlowOpenPresenter>(), "Close during async open should return true");
            gate.TrySetResult();
            var cancelled = false;
            try { openTask.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { cancelled = true; }
            Assert(cancelled && ui.OpenCount == 0, "Close during async open must cancel and leave OpenCount==0");

            // Layer-ordered fullscreen culling: higher-layer Popup opened FIRST must NOT be culled by lower-layer Fullscreen opened SECOND!
            ui.RegisterFactory(() => new LayerPopupPresenter());
            ui.RegisterFactory(() => new LayerMainFullscreenPresenter());
            var popup = ui.OpenAsync<LayerPopupPresenter>().GetAwaiter().GetResult();
            var mainFs = ui.OpenAsync<LayerMainFullscreenPresenter>().GetAwaiter().GetResult();
            Assert(!popup.IsCulledByFullscreen && !mainFs.IsCulledByFullscreen,
                "Lower-layer Fullscreen window must NEVER cull a higher-layer Popup!");

            // 3. HapticsService must NOT increment PlayedCount when disabled or intensity is None!
            var hapticsDisabled = new HapticsService { Enabled = false };
            hapticsDisabled.Play(HapticIntensity.Medium);
            Assert(hapticsDisabled.PlayedCount == 0, "Disabled haptics must not count as played!");
            hapticsDisabled.Enabled = true;
            hapticsDisabled.Play(HapticIntensity.None);
            Assert(hapticsDisabled.PlayedCount == 0, "None intensity haptics must not count as played!");

            // 4. PopupQueue fault-isolates throwing popup and drains subsequent popups cleanly!
            using var pq = new PopupQueueService();
            var ranSecond = false;
            pq.Pause();
            pq.Enqueue(100, () => true, _ => throw new InvalidOperationException("popup_boom"));
            pq.Enqueue(10, () => true, _ => { ranSecond = true; return UniTask.CompletedTask; });
            pq.Resume();
            pq.DrainNowAsync().GetAwaiter().GetResult();
            Assert(ranSecond, "PopupQueue must fault-isolate throwing popup and still drain remaining entries");
        }

        private sealed class DummyView : IWindowView
        {
            public bool IsVisible { get; private set; }
            public void SetVisible(bool visible) => IsVisible = visible;
            public void DestroyView() { }
        }

        private sealed class SlowOpenPresenter : ReactivePresenterBase<DummyView, object>
        {
            private readonly UniTaskCompletionSource _gate;
            public SlowOpenPresenter(UniTaskCompletionSource gate) { _gate = gate; AttachView(new DummyView()); }
            protected override async UniTask OnOpenAsync(object args, CancellationToken windowCt)
            {
                await _gate.Task;
                windowCt.ThrowIfCancellationRequested();
            }
        }

        private sealed class LayerPopupPresenter : ReactivePresenterBase<DummyView, object>
        {
            public override UILayer Layer => UILayer.Popup;
            public override bool Fullscreen => false;
            public LayerPopupPresenter() => AttachView(new DummyView());
        }

        private sealed class LayerMainFullscreenPresenter : ReactivePresenterBase<DummyView, object>
        {
            public override UILayer Layer => UILayer.Main;
            public override bool Fullscreen => true;
            public LayerMainFullscreenPresenter() => AttachView(new DummyView());
        }

        private static void Config_CanceledReloadPreservesSnapshot()
        {
            using var stop = new CancellationTokenSource();
            var loader = new StaticLoader(typeof(string), "v1");
            var service = new ConfigService(new[] { loader }, new[]
            {
                new DelegateConfigReferenceValidator(resolve =>
                {
                    if ((string)resolve(typeof(string)) == "v2") stop.Cancel();
                })
            });
            service.LoadAllAsync().GetAwaiter().GetResult();
            loader.Value = "v2";
            var canceled = false;
            try { service.LoadAllAsync(stop.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && service.IsLoaded && service.Get<string>() == "v1",
                "Canceled validation must preserve the active snapshot");
            service.LoadAllAsync().GetAwaiter().GetResult();
            Assert(service.Get<string>() == "v2", "A fresh request should publish the new snapshot");
        }

        private static void Config_AtomicLoadAndCrossTableRefValidation()
        {
            var good = new ConfigService(
                new IConfigTableLoader[] { new StaticLoader(typeof(string), "items_v1") },
                new IConfigReferenceValidator[] { new TestValidator(shouldThrow: false) });
            good.LoadAllAsync().GetAwaiter().GetResult();
            Assert(good.IsLoaded && good.Get<string>() == "items_v1", "Good config load failed");

            var bad = new ConfigService(
                new IConfigTableLoader[] { new StaticLoader(typeof(string), "bad_v2") },
                new IConfigReferenceValidator[] { new TestValidator(shouldThrow: true) });
            var threw = false;
            try { bad.LoadAllAsync().GetAwaiter().GetResult(); } catch (InvalidOperationException) { threw = true; }
            Assert(threw && !bad.IsLoaded, "Failed validation must not mark ConfigService loaded");
        }

        private static void Localization_FallbackChainAndChangeEvent()
        {
            var bus = new StructEventBus();
            var changedTo = string.Empty;
            using var sub = bus.Subscribe<LanguageChangedEvent>(e => changedTo = e.LanguageCode);

            var folder = Directory.CreateTempSubdirectory("hcgf-loc-").FullName;
            try
            {
                var path = Path.Combine(folder, "en.json");
                File.WriteAllText(path, "{\"play\":\"Play\"}");
                var fileLoc = new LocalizationService();
                Assert(LocalizationJsonLoader.LoadDirectoryInto(fileLoc, folder) == 1, "language directory");
                fileLoc.SetLanguage("en");
                Assert(fileLoc.Get("play") == "Play", "language lookup");
                var loader = JsonConfigTableLoader<string>.FromFile(path, json => json);
                Assert((string)loader.LoadTableAsync(default).GetAwaiter().GetResult() == File.ReadAllText(path), "file loader");
                File.Delete(path);
                Assert(LocalizationJsonLoader.LoadDirectoryInto(fileLoc, folder) == 0, "empty directory");
                try { loader.LoadTableAsync(default).GetAwaiter().GetResult(); throw new Exception("missing table accepted"); }
                catch (FileNotFoundException) { }
            }
            finally { Directory.Delete(folder, true); }
            var origin = new Uri("https://example.com/");
            Assert(HttpSecurityPolicy.ResolveUrl(origin, "config") == "https://example.com/config", "relative path");
            bool refused = false;
            try { HttpSecurityPolicy.ResolveUrl(null, "config"); }
            catch (InvalidOperationException) { refused = true; }
            Assert(refused, "missing base origin");
            var loc = new LocalizationService(bus);
            loc.SetFallbackLanguage("en");
            loc.RegisterLanguageTable("en", new Dictionary<string, string> { { "hello", "Hello {0}" }, { "only_en", "Fallback" } });
            loc.RegisterLanguageTable("zh-CN", new Dictionary<string, string> { { "hello", "你好 {0}" } });

            loc.SetLanguage("zh-CN");
            Assert(changedTo == "zh-CN", "Expected LanguageChangedEvent");
            Assert(loc.Format("hello", "Hero") == "你好 Hero", "Expected zh-CN format");
            Assert(loc.Get("only_en") == "Fallback", "Expected fallback to en");
            Assert(loc.Get("missing_key") == "missing_key", "Expected raw key fallback");
        }

        private static void RemoteConfig_ReplayKeepsLastDistinctSnapshot()
        {
            var service = new FiveLayerRemoteConfigService();
            service.SetNumericRange("drop", 2, 6);
            var first = new Dictionary<string, string> { ["drop"] = "3" };
            var next = new Dictionary<string, string> { ["drop"] = "5", ["label"] = "fast" };
            var stopped = new Dictionary<string, bool> { ["stop"] = true };
            service.ApplyRemotePayload("v1", first);
            service.ApplyRemotePayload("v1", first);
            Assert(!service.CanRollback, "Replaying the first version created a phantom rollback");
            service.ApplyRemotePayload("v2", next, stopped);
            service.ApplyRemotePayload(" v2 ", new Dictionary<string, string> { ["label"] = "fast", [" drop "] = "5" });
            service.ApplyRemotePayload("v2", new Dictionary<string, string> { ["drop"] = "99", ["label"] = "fast" }, stopped);
            Assert(service.RollbackToPreviousVersion() && service.ActiveVersion == "v1" &&
                service.GetInt("drop") == 3 && !service.IsEmergencyStopped("stop") && !service.CanRollback,
                "A repeated effective payload displaced the last distinct version");
            service.ApplyRemotePayload("v1", next);
            Assert(service.GetInt("drop") == 5 && service.RollbackToPreviousVersion() && service.GetInt("drop") == 3,
                "Changed values under the same version must remain reversible");
            service.ApplyRemotePayload("v1", first, stopped);
            Assert(service.IsEmergencyStopped("stop") && service.RollbackToPreviousVersion() && !service.IsEmergencyStopped("stop"),
                "Switch-only updates must remain reversible");
            service.ApplyRemotePayload("v2", first);
            Assert(service.ActiveVersion == "v2" && service.RollbackToPreviousVersion() && service.ActiveVersion == "v1",
                "A version-only change is a new release");
        }

        private static void RemoteConfig_InvalidValuesAndEligibilityChanges()
        {
            var rc = new FiveLayerRemoteConfigService();
            rc.SetNumericRange("drop", 2, 6);
            rc.SetStaticDefault("drop", "2");
            rc.ApplyRemotePayload("good", new Dictionary<string, string> { ["drop"] = "3" });
            foreach (var bad in new[] { "99", "NaN", "-Infinity", "broken", null })
            {
                rc.ApplyRemotePayload("bad", new Dictionary<string, string> { ["drop"] = bad });
                Assert(rc.GetInt("drop") == 3, "Lost last good value on " + bad);
            }
            var player = PlayerId.Parse("p1");
            var first = new ExperimentDefinition("first", new[] { "A" });
            first.VariantParameters["A"] = new Dictionary<string, string> { ["drop"] = "4" };
            var second = new ExperimentDefinition("second", new[] { "B" });
            second.VariantParameters["B"] = new Dictionary<string, string> { ["drop"] = "6" };
            rc.RegisterExperiment(first, player);
            rc.RegisterExperiment(second, player);
            Assert(rc.GetInt("drop") == 6, "Latest eligible experiment must take priority");
            rc.FreezeSessionSnapshot();
            second.EligibilityPredicate = _ => false;
            rc.RegisterExperiment(second, player);
            Assert(rc.GetInt("drop") == 6, "Eligibility change leaked into frozen snapshot");
            rc.UnfreezeSessionSnapshot();
            Assert(rc.GetInt("drop") == 4, "Ineligible experiment retained its parameters");
            first.VariantParameters["A"].Clear();
            rc.RegisterExperiment(first, player);
            Assert(rc.GetInt("drop") == 3, "Removed experiment parameter still active");
            rc.ApplyRemotePayload("empty", new Dictionary<string, string>());
            Assert(rc.GetInt("drop") == 2, "Missing key must fall back to the static layer");
        }

        private static void CheckConfigFetch(string scenario)
        {
            if (scenario == "MissingSource")
            {
                var offline = new FiveLayerRemoteConfigService();
                Assert(!offline.FetchAsync().GetAwaiter().GetResult() && !offline.IsFetched, "No source must not report success");
                return;
            }
            var gate = new UniTaskCompletionSource();
            int calls = 0;
            var service = new FiveLayerRemoteConfigService(remoteFetcher: async _ =>
            {
                int n = ++calls;
                if (n == 1) await gate.Task;
                return ("v" + n, new Dictionary<string, string> { ["drop"] = n.ToString() }, null);
            });
            service.SetStaticDefault("drop", "3");
            service.ApplyRemotePayload("initial", new Dictionary<string, string> { ["drop"] = "4" });
            using var cancel = new CancellationTokenSource();
            var pending = service.FetchAsync(cancel.Token);
            if (scenario == "Cancel") cancel.Cancel();
            if (scenario == "NewerWins") Assert(service.FetchAsync().GetAwaiter().GetResult(), "New request failed");
            if (scenario == "PlayerReset") service.ResetForPlayerSwitch();
            gate.TrySetResult();
            if (scenario == "Cancel")
            {
                bool cancelled = false;
                try { pending.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { cancelled = true; }
                Assert(cancelled && service.ActiveVersion == "initial", "Cancelled request committed");
                return;
            }
            Assert(!pending.GetAwaiter().GetResult(), "Stale request committed after " + scenario);
            if (scenario == "NewerWins")
                Assert(service.GetInt("drop") == 2 && service.RollbackToPreviousVersion() && service.ActiveVersion == "initial", "Invalid rollback");
            else
                Assert(!service.IsFetched && !service.CanRollback && service.GetInt("drop") == 3, "Previous player leaked");
        }

        private static void RemoteConfig_FiveLayers_NaNRejection_And_DeterministicExperiments()
        {
            var exposures = new List<string>();
            var svc = new FiveLayerRemoteConfigService(onExposure: (k, v, ver) => exposures.Add($"{k}:{v}:{ver}"));
            svc.SetStaticDefault("bonus_mult", "1.0");
            svc.SetStaticDefault("bad_float", "NaN");
            Assert(svc.GetFloat("bad_float", 2.5f) == 2.5f, "NaN must be rejected and fall back to default");

            svc.ApplyRemotePayload("rem-v2",
                new Dictionary<string, string> { { "bonus_mult", "1.5" }, { "inf_val", "Infinity" } },
                new Dictionary<string, bool> { { "kill_iap", true } });
            Assert(svc.GetFloat("bonus_mult") == 1.5f && svc.IsEmergencyStopped("kill_iap"), "Remote + emergency switch failed");
            Assert(svc.GetFloat("inf_val", 3f) == 3f, "Infinity must be rejected");

            var exp = new ExperimentDefinition("exp_reward", new[] { "control", "double" }, new[] { 50, 50 });
            exp.VariantParameters["control"] = new Dictionary<string, string> { { "bonus_mult", "1.5" } };
            exp.VariantParameters["double"] = new Dictionary<string, string> { { "bonus_mult", "2.0" } };
            svc.RegisterExperiment(exp, PlayerId.Parse("player_42"));
            Assert(svc.GetExperimentDiagnostics().Count == 1, "assignment diagnostics");
            var v1 = svc.GetVariant("exp_reward");
            svc.RegisterExperiment(exp, PlayerId.Parse("player_42"));
            Assert(v1 == svc.GetVariant("exp_reward"), "Experiment bucketing must be deterministic");

            svc.FreezeSessionSnapshot();
            var snapVal = svc.GetString("bonus_mult");
            svc.ApplyRemotePayload("rem-v3", new Dictionary<string, string> { { "bonus_mult", "9.9" } });
            Assert(svc.GetString("bonus_mult") == snapVal, "SessionSnapshot must freeze values for session consistency");

            svc.RecordExposure("exp_reward");
            svc.RecordExposure("exp_reward");
            Assert(exposures.Count == 1, "Exposure must be deduplicated");
        }

        private static void RemoteConfig_ExperimentSaveModel_PersistsAcrossRestart_And_FirstExposure()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("exp_p1")), true);
            var clock = new TestClock { MonoMs = 500 };

            // Boot 1: assign experiment, record exposure at level 3
            var expModel1 = new ExperimentSaveModel();
            var save1 = new ShardedSaveService(store, session, new ISaveableModel[] { expModel1 });
            save1.LoadForCurrentSession();
            var svc1 = new FiveLayerRemoteConfigService(experimentStore: expModel1, save: save1);
            var def = new ExperimentDefinition("exp_shop_v1", new[] { "A", "B" }, new[] { 50, 50 });
            svc1.RegisterExperiment(def, PlayerId.Parse("exp_p1"));
            var assigned = svc1.GetVariant("exp_shop_v1");
            svc1.RecordExposure("exp_shop_v1", currentLevel: 3, utcMs: clock.UtcNowMilliseconds);

            // Boot 2: reload from same bucket store -> variant AND first-exposure level persist across restart!
            var expModel2 = new ExperimentSaveModel();
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { expModel2 });
            save2.LoadForCurrentSession();
            Assert(expModel2.Records.TryGetValue("exp_shop_v1", out var record) &&
                   record.Variant == assigned && record.Exposed && record.FirstExposureLevel == 3 &&
                   record.FirstExposureUtcMs == clock.UtcNowMilliseconds,
                "ExperimentSaveModel did not persist assignment & first-exposure level across restart");

            // Re-registering with altered weights MUST keep persisted variant sticky!
            var svc2 = new FiveLayerRemoteConfigService(experimentStore: expModel2, save: save2);
            var altered = new ExperimentDefinition("exp_shop_v1", new[] { "A", "B" }, new[] { 0, 100 });
            svc2.RegisterExperiment(altered, PlayerId.Parse("exp_p1"));
            Assert(svc2.GetVariant("exp_shop_v1") == assigned, "Persisted experiment variant was overwritten instead of staying sticky!");
        }

        private static void Network_UnityHttpService_HonorsLiveSimulationFaultSource()
        {
            var transport = new StubTransport();
            var faults = new StubFaultSource();
            var http = new UnityHttpService("https://api.example.com", transport, maxGetRetries: 0, faultSource: faults);

            faults.Active = true;
            faults.Snapshot = new SimulationFaultSnapshot(true, 0, false, false, false, 0);
            var off = http.GetAsync("/v1/ping").GetAwaiter().GetResult();
            Assert(!off.IsSuccess && off.StatusCode == 0 && off.Error == "simulated_offline" && transport.Requests.Count == 0,
                "SimulateOffline must short-circuit before transport");

            faults.Snapshot = new SimulationFaultSnapshot(false, 0, true, false, false, 0);
            var f503 = http.GetAsync("/v1/ping").GetAwaiter().GetResult();
            Assert(!f503.IsSuccess && f503.StatusCode == 503 && f503.Error == "simulated_503",
                "ForceBff503 must return 503");

            faults.Active = false;
            transport.QueueResponse(new HttpResponse(200, "{\"ok\":true}"));
            var ok = http.GetAsync("/v1/ping").GetAwaiter().GetResult();
            Assert(ok.IsSuccess && transport.Requests.Count == 1, "Clearing fault must restore transport");
        }

        private static void Network_SameOriginCredentialGuard_CrLfReject_RetryAndNoPostRetry()
        {
            var transport = new StubTransport();
            var http = new UnityHttpService("https://api.example.com", transport, maxGetRetries: 2,
                backoffDelay: (_, __) => UniTask.CompletedTask);
            http.SetDefaultHeader("Authorization", "Bearer secret_token");

            // CR/LF header injection MUST throw
            var crlfThrown = false;
            try { http.SetDefaultHeader("X-Test", "ok\r\nEvil: 1"); } catch (ArgumentException) { crlfThrown = true; }
            Assert(crlfThrown, "CR/LF header injection must throw");

            // Same-origin HTTPS gets Authorization + redirectLimit == 0
            transport.QueueResponse(new HttpResponse(503, "", "busy"));
            transport.QueueResponse(new HttpResponse(200, "{\"ok\":true}"));
            var getRes = http.GetAsync("/v1/ping").GetAwaiter().GetResult();
            Assert(getRes.IsSuccess && transport.Requests.Count == 2, "GET should retry 503 and succeed");
            Assert(transport.Requests[0].RedirectLimit == 0, "redirectLimit must be 0");
            Assert(transport.Requests[0].Headers.ContainsKey("Authorization"), "Same-origin HTTPS must carry Authorization");

            // Cross-origin strips Authorization silently from default headers
            transport.Requests.Clear();
            transport.QueueResponse(new HttpResponse(200, "ok"));
            http.GetAsync("https://cdn.other.com/file.json").GetAwaiter().GetResult();
            Assert(!transport.Requests[0].Headers.ContainsKey("Authorization"), "Cross-origin must strip Authorization");

            // Non-idempotent POST MUST NOT retry by default
            transport.Requests.Clear();
            transport.QueueResponse(new HttpResponse(503, "", "busy"));
            var postRes = http.PostJsonAsync("/v1/order", "{}").GetAwaiter().GetResult();
            Assert(!postRes.IsSuccess && transport.Requests.Count == 1, "Non-idempotent POST must not auto-retry");
        }

        private static void Platform_MiniGame_EncodedQuotaAndSilentLoss()
        {
            string lastKey = null, lastValue = null;
            int writes = 0;
            bool drop = false;
            long? remaining = null;
            var data = new Dictionary<string, string>();
            var bridge = new DelegateSyncStorageBridge(
                hasKey: data.ContainsKey, getString: key => data[key],
                setString: (key, value) =>
                {
                    writes++;
                    if (drop) return;
                    lastKey = key;
                    data[key] = lastValue = value;
                }, getRemainingBytes: () => remaining);
            var store = new MiniGameSyncBucketStore(bridge);
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("quota")), true);
            var model = new AudioPrefsModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { model });
            save.LoadForCurrentSession();
            SaveCommitResult Write(bool music)
            {
                using var batch = save.BeginBatch(SaveBucket.Prefs);
                model.SetPreferences(batch, music, true);
                return save.Commit(batch);
            }
            Assert(store.WriteSlotBytes("probe", SaveBucket.Prefs, 0, new byte[8 * 1024 * 1024]) ==
                BucketWriteOutcome.CapacityExceeded && writes == 0, "Reject a single encoded slot larger than the mini game budget");
            Assert(Write(false).Succeeded && writes == 1, "Unknown quota must still permit verified storage");
            long slotBytes = lastKey.Length + lastValue.Length;
            remaining = slotBytes - 1;
            var full = Write(true);
            Assert(full.Status == SaveCommitStatus.NotCommitted && full.Reason.Equals(HCGF.Kernel.Results.ErrorCode.StorageCapacityExceeded)
                && writes == 1 && !model.MusicEnabled, "Preflight must include ASCII key and Base64 expansion");
            remaining = slotBytes;
            Assert(Write(true).Succeeded && writes == 2, "Exact encoded fit must commit");
            drop = true;
            remaining = null;
            Assert(Write(false).Status == SaveCommitStatus.Indeterminate, "Stale slot after silent loss cannot be committed");
            Assert(!save.RetryPendingRecovery().Succeeded, "Lost recovery cannot unlock the bucket");
            drop = false;
            Assert(save.RetryPendingRecovery().Succeeded, "Verified retry must converge");
            var copy = new AudioPrefsModel();
            new ShardedSaveService(store, session, new ISaveableModel[] { copy }).LoadForCurrentSession();
            Assert(!copy.MusicEnabled && copy.SfxEnabled, "Verified frame must survive reload");
            // Storage persisted the frame but the first acknowledgement was lost.
            var uncertain = new MiniGameSyncBucketStore(new DelegateSyncStorageBridge(
                hasKey: data.ContainsKey, getString: key => data[key],
                setString: (key, value) => { writes++; data[key] = value; throw new System.IO.IOException(); },
                getRemainingBytes: () => remaining));
            save = new ShardedSaveService(uncertain, session, new ISaveableModel[] { model });
            save.LoadForCurrentSession();
            Assert(Write(true).Status == SaveCommitStatus.Indeterminate, "Lost acknowledgement should require recovery");
            int before = writes;
            remaining = 0;
            Assert(save.RetryPendingRecovery().Succeeded && !save.RecoveryRequired && writes == before,
                "A persisted exact frame must recover without space for a second write");
            new ShardedSaveService(store, session, new ISaveableModel[] { copy }).LoadForCurrentSession();
            Assert(copy.MusicEnabled, "Recovered preference missing on restart");
            remaining = null;
            drop = true;
            Assert(store.WriteSlotBytes("probe", SaveBucket.Prefs, 0, new byte[] { 1 }) ==
                BucketWriteOutcome.Indeterminate, "Missing readback after a silent loss cannot be committed");
        }

        private static void Platform_MiniGameSyncBucketStore_RoundTripAndHostError()
        {
            var bridge = new FakeMiniGameBridge { RemainingBytes = 4096 };
            var store = new MiniGameSyncBucketStore(bridge);
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("wx_u1")), true);
            var model = new AudioPrefsModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { model });
            save.LoadForCurrentSession();

            using (var b = save.BeginBatch(SaveBucket.Prefs))
            {
                model.SetPreferences(b, false, true);
                Assert(save.Commit(b).Succeeded, "MiniGameSyncBucketStore commit failed");
            }
            Assert(store.GetRemainingCapacityBytes() == 4096, "Quota query mismatch");

            var model2 = new AudioPrefsModel();
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { model2 });
            save2.LoadForCurrentSession();
            Assert(!model2.MusicEnabled && model2.SfxEnabled, "MiniGameSyncBucketStore reload mismatch");

            bridge.SimulateHostError = true;
            Assert(store.WriteSlotBytes("x", SaveBucket.Prefs, 0, new byte[] { 1 }) == BucketWriteOutcome.Indeterminate,
                "Host storage error must map to Indeterminate");
        }

        private static void Platform_DelegateSyncStorageBridge_RoundTrip_And_HostErrorPreservation()
        {
            var unbridged = new DelegateSyncStorageBridge();
            Assert(unbridged.GetString("k").Status == SyncStorageStatus.Unsupported, "Unbridged GetString must return Unsupported");
            Assert(unbridged.SetString("k", "v") == SyncStorageStatus.Unsupported, "Unbridged SetString must return Unsupported");
            Assert(unbridged.Remove("k") == SyncStorageStatus.Unsupported, "Unbridged Remove must return Unsupported");
            Assert(unbridged.GetRemainingBytes() == null, "Unbridged GetRemainingBytes must return null");

            var storeKv = new Dictionary<string, string>(StringComparer.Ordinal);
            var throwOnHost = false;
            var bridge = new DelegateSyncStorageBridge(
                hasKey: k => { if (throwOnHost) throw new InvalidOperationException("host_io"); return storeKv.ContainsKey(k); },
                getString: k => { if (throwOnHost) throw new InvalidOperationException("host_io"); return storeKv.TryGetValue(k, out var val) ? val : null; },
                setString: (k, v) => { if (throwOnHost) throw new InvalidOperationException("quota_exceeded"); storeKv[k] = v; },
                deleteKey: k => { if (throwOnHost) throw new InvalidOperationException("host_io"); storeKv.Remove(k); },
                getRemainingBytes: () => throwOnHost ? throw new InvalidOperationException("host_io") : 8192L);

            Assert(bridge.GetString("k1").Status == SyncStorageStatus.NotFound, "Missing key must return NotFound");
            Assert(bridge.SetString("k1", "v1") == SyncStorageStatus.Ok, "SetString failed");
            Assert(bridge.GetString("k1").Value == "v1" && bridge.GetRemainingBytes() == 8192L, "GetString/Quota failed");
            Assert(bridge.SetString("empty", string.Empty) == SyncStorageStatus.Ok && bridge.GetString("empty").Status == SyncStorageStatus.Ok && bridge.GetString("empty").Value == string.Empty,
                "Empty string value must remain Ok when hasKey is true");
            Assert(bridge.Remove("k1") == SyncStorageStatus.Ok && bridge.GetString("k1").Status == SyncStorageStatus.NotFound, "Remove failed");

            throwOnHost = true;
            Assert(bridge.GetString("empty").Status == SyncStorageStatus.HostError, "Host exception on GetString must map to HostError");
            Assert(bridge.SetString("empty", "x") == SyncStorageStatus.HostError, "Host exception on SetString must map to HostError");
            Assert(bridge.Remove("empty") == SyncStorageStatus.HostError, "Host exception on Remove must map to HostError");
            Assert(bridge.GetRemainingBytes() == null, "Host exception on GetRemainingBytes must return null");
        }

        private static void UI_FullscreenCulling_InputBlockerHooks_And_DescriptorRegistration()
        {
            var ui = new UIService();
            var acquireCount = 0;
            var releaseCount = 0;
            ui.SetInputBlockerHooks(() => acquireCount++, () => releaseCount++);
            ui.RegisterWindowDescriptors(new[]
            {
                new RegisteredWindowDescriptor(typeof(TestPresenter), UILayer.Hud, false, false, true, "ui/hud"),
                new RegisteredWindowDescriptor(typeof(FullscreenTestPresenter), UILayer.Popup, false, true, true, "ui/shop")
            });
            Assert(ui.RegisteredDescriptorCount == 2 && ui.TryGetDescriptor(typeof(FullscreenTestPresenter), out var d) && d.Address == "ui/shop",
                "Descriptor registration failed");

            var lowerView = new FakeView();
            var upperView = new FakeView();
            ui.RegisterFactory(() => { var p = new TestPresenter(); p.AttachView(lowerView); return p; });
            ui.RegisterFactory(() => { var p = new FullscreenTestPresenter(); p.AttachView(upperView); return p; });

            var lower = ui.OpenAsync<TestPresenter, string>("hud").GetAwaiter().GetResult();
            Assert(lowerView.Visible && !lower.IsCulledByFullscreen, "Lower window should be visible");

            // Opening a Fullscreen window culls lower window visibility!
            var upper = ui.OpenAsync<FullscreenTestPresenter, string>("shop").GetAwaiter().GetResult();
            Assert(upperView.Visible && lower.IsCulledByFullscreen && !lowerView.Visible, "Fullscreen window must cull lower window");
            Assert(acquireCount == 2 && releaseCount == 2, "InputBlocker hooks must bracket every open");

            // Closing Fullscreen window restores lower window visibility!
            Assert(ui.Close<FullscreenTestPresenter>(), "Close fullscreen failed");
            Assert(!lower.IsCulledByFullscreen && lowerView.Visible, "Closing fullscreen must restore lower window");
        }

        private static void Assets_OwnerTagLeakDiagnostics_TracksAndClearsOnDispose()
        {
            var assets = new LocalAssetService();
            assets.RegisterLogicalAddress("tex/hero", _ => UniTask.FromResult<object>(new object()));
            var lease1 = assets.LoadAsync<object>("tex/hero", "ShopWindow").GetAwaiter().GetResult();
            var lease2 = assets.LoadAsync<object>("tex/hero", "HudBar").GetAwaiter().GetResult();

            var diags = assets.GetActiveLeaseDiagnostics();
            Assert(diags.Count == 1 && diags[0].RefCount == 2 && diags[0].Owners.Contains("ShopWindow") && diags[0].Owners.Contains("HudBar"),
                "OwnerTag leak diagnostics missing active owners");

            lease1.Dispose();
            diags = assets.GetActiveLeaseDiagnostics();
            Assert(diags.Count == 1 && diags[0].RefCount == 1 && !diags[0].Owners.Contains("ShopWindow"), "Lease1 dispose did not drop owner");

            lease2.Dispose();
            Assert(assets.GetActiveLeaseDiagnostics().Count == 0, "All leases disposed must yield 0 active diagnostics");
        }

        private static void UI_PassiveMvp_WindowScope_RedDotTrie_And_PopupQueue()
        {
            // Passive MVP + WindowScope cancellation on close
            var ui = new UIService();
            var view = new FakeView();
            TestPresenter lastPresenter = null;
            ui.RegisterFactory(() => { lastPresenter = new TestPresenter(); lastPresenter.AttachView(view); return lastPresenter; });

            var opened = ui.OpenAsync<TestPresenter, string>("hello").GetAwaiter().GetResult();
            Assert(ui.OpenCount == 1 && opened.IsOpen && view.Visible && opened.LastArg == "hello", "Open failed");
            Assert(!opened.CapturedToken.IsCancellationRequested, "WindowScope token should be active");
            Assert(ui.HandleBackPressed() && ui.OpenCount == 0 && !opened.IsOpen, "Back press close failed");
            Assert(opened.CapturedToken.IsCancellationRequested, "WindowScope token must cancel on close");

            // RedDot prefix-tree rollup
            var red = new RedDotService();
            var rootNotified = 0;
            using var sub = red.Subscribe("home", c => rootNotified = c);
            red.SetCount("home/shop/daily", 2);
            red.SetCount("home/shop/vip", 3);
            Assert(red.GetCount("home/shop") == 5 && red.GetCount("home") == 5 && rootNotified == 5, "RedDot trie rollup failed");
            red.SetCount("home/shop/daily", 0);
            Assert(red.GetCount("home") == 3 && rootNotified == 3, "RedDot decrement rollup failed");

            // PopupQueue priority + canShow + pause/resume
            var pq = new PopupQueueService();
            var order = new List<string>();
            pq.Pause();
            pq.Enqueue(10, () => true, _ => { order.Add("low"); return UniTask.CompletedTask; });
            pq.Enqueue(100, () => true, _ => { order.Add("high"); return UniTask.CompletedTask; });
            pq.Enqueue(50, () => false, _ => { order.Add("skipped"); return UniTask.CompletedTask; });
            Assert(order.Count == 0, "Paused PopupQueue must not show");
            pq.Resume();
            pq.DrainNowAsync().GetAwaiter().GetResult();
            Assert(order.Count == 2 && order[0] == "high" && order[1] == "low", "PopupQueue priority/canShow failed");

            var gate = new UniTaskCompletionSource();
            pq.Enqueue(10, null, async ct => { await gate.Task; ct.ThrowIfCancellationRequested(); });
            pq.Enqueue(5, null, _ => { order.Add("obsolete"); return UniTask.CompletedTask; });
            pq.Clear();
            pq.Enqueue(20, null, ct => { if (!ct.IsCancellationRequested) order.Add("fresh"); return UniTask.CompletedTask; });
            Assert(order.Count == 2, "Closing popup must not overlap its replacement");
            gate.TrySetResult();
            Assert(System.Threading.SpinWait.SpinUntil(() => order.Count == 3, 1500)
                && order[2] == "fresh", "Clear stranded the new popup behind the cancelled drain");
            pq.Dispose();
        }

        private static void Audio_DualFlagInterruptGuard_PrefsBucket_ThrottleAndLowMemory()
        {
            var bus = new StructEventBus();
            var clock = new TestClock { MonoMs = 100 };
            var assets = new LocalAssetService();
            assets.RegisterLogicalAddress("sfx/click", _ => UniTask.FromResult<object>(new object()));

            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("p1")), true);
            var prefs = new AudioPrefsModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { prefs });
            save.LoadForCurrentSession();

            using var audio = new AudioService(prefs, save, clock, assets, bus);
            audio.PlayMusicAsync("bgm/main").GetAwaiter().GetResult();
            Assert(audio.IsMusicActive, "Music should be active");

            // Dual-flag: BOTH AppPause and AudioInterrupt become true; clearing ONLY AudioInterrupt MUST keep suspended!
            bus.Publish(new AppPauseEvent(true));
            bus.Publish(new AudioInterruptEvent(true));
            Assert(audio.IsSuspended && !audio.IsMusicActive, "Should be suspended");
            bus.Publish(new AudioInterruptEvent(false));
            Assert(audio.IsSuspended && !audio.IsMusicActive, "Must stay suspended while AppPause is still true!");
            bus.Publish(new AppPauseEvent(false));
            Assert(!audio.IsSuspended && audio.IsMusicActive, "Should resume only when BOTH flags clear");

            // Prefs persisted in SaveBucket.Prefs (switches + volumes)
            audio.MusicEnabled = false;
            audio.MusicVolume = 0.4f;
            audio.SfxVolume = 0.75f;
            Assert(!prefs.MusicEnabled && Math.Abs(prefs.MusicVolume - 0.4f) < 0.001f && Math.Abs(prefs.SfxVolume - 0.75f) < 0.001f && save.GetSequence(SaveBucket.Prefs) == 3,
                "Audio prefs (switches & volumes) must persist to SaveBucket.Prefs");

            // Reload into fresh AudioPrefsModel verifies binary round-trip
            var reloadedPrefs = new AudioPrefsModel();
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { reloadedPrefs });
            save2.LoadForCurrentSession();
            Assert(!reloadedPrefs.MusicEnabled && reloadedPrefs.SfxEnabled && Math.Abs(reloadedPrefs.MusicVolume - 0.4f) < 0.001f && Math.Abs(reloadedPrefs.SfxVolume - 0.75f) < 0.001f,
                "AudioPrefsModel round-trip mismatch");

            // Preload + low-memory eviction
            audio.PreloadSfxAsync("sfx/click").GetAwaiter().GetResult();
            Assert(audio.CachedSfxCount == 1, "Expected 1 cached SFX");
            using var pressure = new MemoryPressureService(new IMemoryPressureResponder[] { assets, audio });
            pressure.TrimMemoryAsync(1).GetAwaiter().GetResult();
            Assert(assets.CachedCount == 0, "Idle SFX still cached after low memory");
            Assert(audio.CachedSfxCount == 0, "TrimMemoryAsync must release SFX cache");
        }

        private sealed class RecordingHapticsDriver : IHapticsDriver
        {
            public readonly List<HapticIntensity> Triggered = new List<HapticIntensity>();
            public void Trigger(HapticIntensity intensity) => Triggered.Add(intensity);
        }

        private static void Haptics_PrefsBucket_Throttle_And_StrengthMapping()
        {
            var clock = new ManualClock(0, 100);
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("p1")), true);
            var prefs = new HapticsPrefsModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { prefs });
            save.LoadForCurrentSession();

            var driver = new RecordingHapticsDriver();
            var haptics = new HapticsService(prefs, driver, save, clock);

            // 50ms throttle
            haptics.Play(HapticIntensity.Light);
            clock.AdvanceMilliseconds(49);
            haptics.Play(HapticIntensity.Light);
            Assert(((IHapticsDiagnostics)haptics).PlayedCount == 1, "49 ms must still be throttled");
            clock.AdvanceMilliseconds(1);
            haptics.Play(HapticIntensity.Medium);
            Assert(haptics.PlayedCount == 2 && driver.Triggered.Count == 2 && driver.Triggered[0] == HapticIntensity.Light && driver.Triggered[1] == HapticIntensity.Medium,
                "Haptics 50ms throttle failed");

            // Strength mapping: Weak downgrades Heavy -> Medium; Strong upgrades Light -> Medium
            haptics.Strength = HapticStrength.Weak;
            clock.AdvanceMilliseconds(60);
            haptics.Play(HapticIntensity.Heavy);
            Assert(driver.Triggered[driver.Triggered.Count - 1] == HapticIntensity.Medium, "Weak strength must downgrade Heavy to Medium");

            haptics.Strength = HapticStrength.Strong;
            clock.AdvanceMilliseconds(60);
            haptics.Play(HapticIntensity.Light);
            Assert(driver.Triggered[driver.Triggered.Count - 1] == HapticIntensity.Medium, "Strong strength must upgrade Light to Medium");

            // Persisted in SaveBucket.Prefs across reload
            haptics.Enabled = false;
            var reloadedPrefs = new HapticsPrefsModel();
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { reloadedPrefs });
            save2.LoadForCurrentSession();
            Assert(!reloadedPrefs.Enabled && reloadedPrefs.Strength == HapticStrength.Strong,
                "HapticsPrefsModel must persist Enabled and Strength to SaveBucket.Prefs");
        }

        private static void YooAsset_InitProfileSelector_And_TagPreloadPauseResume()
        {
            var offline = new YooAssetRuntimeSettings { EditorOfflinePackageRoot = "Library/Trail", PackageName = "Trail", UseRemoteCdn = true, RemoteBaseUrl = "https://cdn" };
            var remote = new YooAssetRuntimeSettings { EditorRemoteCacheRoot = "Library/TestCache", UseRemoteCdn = true, RemoteBaseUrl = "https://cdn", FallbackBaseUrl = "https://backup" };
            var host = YooInitParametersFactory.SelectProfile(HcgfPlatforms.Editor, remote);
            Assert(host.PlayMode == YooPlayModeChoice.HostRemote && host.FallbackBaseUrl == "https://backup", "Editor host mode");
            remote.EditorOfflinePackageRoot = "Library/Trail";
            bool rejected = false;
            try { YooInitParametersFactory.SelectProfile(HcgfPlatforms.Editor, remote); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, "Conflicting Editor overrides");
            var built = YooInitParametersFactory.SelectProfile(HcgfPlatforms.Editor, offline);
            Assert(built.PlayMode == YooPlayModeChoice.OfflineBundle && built.PackageName == "Trail", "Editor ignored built package");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.DouyinMiniGame, offline).PlayMode == YooPlayModeChoice.WebRemote, "Editor path leaked into WebGL");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.Android, offline).PlayMode == YooPlayModeChoice.HostRemote, "Editor path leaked into native client");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.Editor, true).PlayMode == YooPlayModeChoice.EditorSimulate, "Editor mode");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.WeChatMiniGame, true, "https://cdn").PlayMode == YooPlayModeChoice.WebRemote, "MiniGame mode");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.Android, true, "https://cdn").PlayMode == YooPlayModeChoice.HostRemote, "Host CDN mode");
            Assert(YooInitParametersFactory.SelectProfile(HcgfPlatforms.Android, false).PlayMode == YooPlayModeChoice.OfflineBundle, "Offline mode");

            var preload = new TagPreloadService(new LocalAssetService());
            preload.Pause();
            preload.EnqueueTags(new[] { "level1", "level2" });
            Assert(preload.CompletedCount == 0 && preload.PendingCount == 2, "Paused preload must hold tags");
            preload.Resume();
            preload.DrainAsync().GetAwaiter().GetResult();
            Assert(preload.CompletedCount == 2 && preload.PendingCount == 0, "Resumed preload must drain all tags");
        }

        private static void ConfigPipeline_JsonExport_Projection_RefCheck_LocParity_And_DriftCheck()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-cfg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var tpl = Path.Combine(RepoRoot, "Tools/Templates/ConfigSource/JSON");
                CopyDir(tpl, Path.Combine(tmp, "Sources/ConfigSource/JSON"));

                var exp = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(exp.Succeeded && exp.GeneratedFiles.Count == 8,
                    $"JSON export expected 8 files (4 .g.cs incl. ConfigJsonReader.g.cs + 2 Tables/*.json + 2 Localization/*.json), got {exp.GeneratedFiles.Count}: " + string.Join("; ", exp.Errors));

                // Verify client projection excludes server-only field 'ServerAuditWeight' AND .g.cs has ZERO hardcoded data rows!
                var itemCs = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Core/Configs/Generated/ItemConfig.g.cs"));
                Assert(itemCs.Contains("NameKey") && !itemCs.Contains("ServerAuditWeight"), "c/s projection failed");
                Assert(itemCs.Contains("IReadOnlyList<ItemConfigRow>") && !itemCs.Contains("\"item_coins\""),
                    "Generated .g.cs must be pure schema POCO without hardcoded data rows!");

                var itemJson = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Configs/Tables/ItemConfig.json"));
                Assert(itemJson.Contains("\"coins\"") && !itemJson.Contains("ServerAuditWeight"),
                    "Exported runtime Tables/ItemConfig.json missing data or leaked ServerAuditWeight");
                var zhJson = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Configs/Localization/zh-CN.json"));
                Assert(zhJson.Contains("金币"), "Exported runtime Localization/zh-CN.json missing zh-CN entry");

                // Drift check passes cleanly right after export
                Assert(ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: true).Succeeded, "--check must pass");

                // Tamper generated file -> --check detects drift!
                File.AppendAllText(Path.Combine(tmp, "Assets/Game/Core/Configs/Generated/ItemConfig.g.cs"), "// drift\n");
                var drift = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: true);
                Assert(!drift.Succeeded && drift.Errors.Any(e => e.Contains("drift")), "Drift check failed to catch edit");

                // Break cross-table ref -> export MUST fail
                File.WriteAllText(Path.Combine(tmp, "Sources/ConfigSource/JSON/tables/LevelConfig.json"),
                    "[ { \"LevelId\": 1, \"TargetScore\": 100, \"RewardItemId\": \"ghost_item\", \"RewardAmount\": 10 } ]");
                var badRef = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(!badRef.Succeeded && badRef.Errors.Any(e => e.Contains("Cross-table ref violation")), "Cross-table ref check missed ghost_item");

                // Fix ref, break localization parity -> export MUST fail
                File.Copy(Path.Combine(tpl, "tables/LevelConfig.json"), Path.Combine(tmp, "Sources/ConfigSource/JSON/tables/LevelConfig.json"), true);
                File.WriteAllText(Path.Combine(tmp, "Sources/ConfigSource/JSON/Localization/zh-CN.json"), "{ \"item_coins\": \"金币\" }");
                var badLoc = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(!badLoc.Succeeded && badLoc.Errors.Any(e => e.Contains("Localization parity violation")), "Localization parity check missed missing keys");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void ConfigPipeline_LubanNet10Probe_And_SingleSourceViolation()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-luban-" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Both JSON and Luban present -> Single-ConfigSource violation
                var jsonDir = Path.Combine(tmp, "Sources/ConfigSource/JSON");
                var lubanDir = Path.Combine(tmp, "Sources/ConfigSource/Luban");
                Directory.CreateDirectory(jsonDir);
                Directory.CreateDirectory(Path.Combine(lubanDir, "Tools"));
                File.WriteAllText(Path.Combine(jsonDir, "schema.json"), "{}");
                File.WriteAllText(Path.Combine(lubanDir, "luban.conf"), "{}");

                var both = ConfigPipelineEngine.Export(tmp);
                Assert(!both.Succeeded && both.Errors.Any(e => e.Contains("Single-ConfigSource")), "Expected Single-ConfigSource error");

                // 2. Missing sha256.json fails closed; matching sha256 + mock net10.0 runtimeconfig catches net10.0 incompatibility!
                Directory.Delete(jsonDir, true);
                var dummyDll = Path.Combine(lubanDir, "Tools/Luban.dll");
                File.WriteAllText(dummyDll, "placeholder");
                var noSha = ConfigPipelineEngine.Export(tmp);
                Assert(!noSha.Succeeded && noSha.Errors.Any(e => e.Contains("sha256.json")), "Missing sha256.json must fail closed");

                string shaHex;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    shaHex = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(dummyDll))).Replace("-", "").ToLowerInvariant();
                File.WriteAllText(Path.Combine(lubanDir, "Tools/sha256.json"), $"{{\"Luban.dll\":\"{shaHex}\"}}");
                File.WriteAllText(Path.Combine(lubanDir, "Tools/Luban.runtimeconfig.json"), "{ \"runtimeOptions\": { \"tfm\": \"net10.0\" } }");
                var net10 = ConfigPipelineEngine.Export(tmp);
                Assert(!net10.Succeeded && net10.Errors.Any(e => e.Contains("net10.0")), "Expected net10.0 compatibility error");

                // 3. REAL bundled Luban 4.12.0 (.NET 8.0) Excel pipeline export + real --check drift verification!
                var realTmp = Path.Combine(Path.GetTempPath(), "hcgf-luban-real-" + Guid.NewGuid().ToString("N"));
                try
                {
                    CopyDir(Path.Combine(RepoRoot, "Tools/Templates/ConfigSource/Luban"), Path.Combine(realTmp, "Sources/ConfigSource/Luban"));
                    var expClient = ConfigPipelineEngine.Export(realTmp, ConfigProjectionTarget.Client, checkOnly: false);
                    Assert(expClient.Succeeded && expClient.GeneratedFiles.Count >= 10,
                        "Real Luban client export failed: " + string.Join("; ", expClient.Errors));
                    Assert(File.Exists(Path.Combine(realTmp, "Assets/Game/Configs/Tables/tbitemconfig.json")),
                        "Real Luban missing exported tbitemconfig.json");
                    var itemJson = File.ReadAllText(Path.Combine(realTmp, "Assets/Game/Configs/Tables/tbitemconfig.json"));
                    Assert(itemJson.Contains("\"coins\"") && !itemJson.Contains("ServerWeight"),
                        "Luban client projection leaked ServerWeight or missed coins");

                    // Real --check passes immediately after export
                    var chkOk = ConfigPipelineEngine.Export(realTmp, ConfigProjectionTarget.Client, checkOnly: true);
                    Assert(chkOk.Succeeded, "Real Luban --check failed right after export: " + string.Join("; ", chkOk.Errors));

                    // Tamper exported file -> Real Luban --check catches drift!
                    File.AppendAllText(Path.Combine(realTmp, "Assets/Game/Configs/Tables/tbitemconfig.json"), "\n// drift\n");
                    var chkDrift = ConfigPipelineEngine.Export(realTmp, ConfigProjectionTarget.Client, checkOnly: true);
                    Assert(!chkDrift.Succeeded && chkDrift.Errors.Any(e => e.Contains("drift")),
                        "Real Luban --check failed to catch file drift!");

                    // Server projection exports cleanly into Server/Configs/ without touching Assets/Game/!
                    var expServer = ConfigPipelineEngine.Export(realTmp, ConfigProjectionTarget.Server, checkOnly: false);
                    Assert(expServer.Succeeded && File.Exists(Path.Combine(realTmp, "Server/Configs/Tables/tbitemconfig.json")),
                        "Real Luban server projection failed: " + string.Join("; ", expServer.Errors));
                    Assert(File.ReadAllText(Path.Combine(realTmp, "Server/Configs/Tables/tbitemconfig.json")).Contains("ServerWeight"),
                        "Luban server projection missing ServerWeight");
                }
                finally
                {
                    if (Directory.Exists(realTmp)) Directory.Delete(realTmp, true);
                }
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void Scaffolding_RejectsExistingGameAndIncompleteTemplatesBeforeWrites()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-create-" + Guid.NewGuid().ToString("N"));
            var templates = Path.Combine(RepoRoot, "Tools/Templates/ConfigSource");
            var req = new CreateGameRequest();
            try
            {
                var missing = GameScaffoldingEngine.ApplyCreateGame(tmp, req);
                Assert(!missing.Succeeded && !Directory.Exists(tmp), "Missing JSON template must fail before writing");
                req.FeatureTemplates.AddRange(new[] { "Quest", "MissingExample" });
                Assert(!GameScaffoldingEngine.ApplyCreateGame(tmp, req, templates).Succeeded && !Directory.Exists(tmp),
                    "All selected feature templates must be available before initialization");
                req.FeatureTemplates.Clear();
                var json = Path.Combine(tmp, "Sources/ConfigSource/JSON");
                Directory.CreateDirectory(json);
                var schema = Path.Combine(json, "schema.json");
                File.WriteAllText(schema, "custom");
                Assert(!GameScaffoldingEngine.ApplyCreateGame(tmp, req, templates).Succeeded &&
                    File.ReadAllText(schema) == "custom" && !Directory.Exists(Path.Combine(tmp, "Assets")),
                    "Existing configuration must not be replaced");
                File.Delete(schema);
                Assert(GameScaffoldingEngine.ApplyCreateGame(tmp, req, templates).Succeeded, "Fresh initialization failed");
                var manifest = Path.Combine(tmp, "ProjectSettings/HCGF/game-profile.json");
                var before = File.ReadAllText(manifest);
                req.GameId = "com.other.game";
                req.ConfigSource = ConfigSourceKind.None;
                Assert(!GameScaffoldingEngine.PreviewCreateGame(tmp, req).CanApply &&
                    !GameScaffoldingEngine.ApplyCreateGame(tmp, req, templates).Succeeded &&
                    File.ReadAllText(manifest) == before, "Existing game must not be reinitialized");
                var features = Path.Combine(RepoRoot, "Tools/Templates/Features");
                var file = Path.Combine(tmp, "Assets/Game/Features/Quest/QuestFeature.cs");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, "user code");
                var result = GameScaffoldingEngine.ImportFeatureTemplates(tmp, new[] { "CheckIn", "Quest" }, features);
                Assert(!result.Succeeded && File.ReadAllText(file) == "user code" &&
                    !Directory.Exists(Path.Combine(tmp, "Assets/Game/Features/CheckIn")), "Partial or destructive template import");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void Scaffolding_CreateGameFiveSteps_And_CreateFeatureVerticalSlice()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-scaff-" + Guid.NewGuid().ToString("N"));
            try
            {
                var req = new CreateGameRequest
                {
                    GameId = "com.studio.orbitmerge",
                    DisplayName = "Orbit Merge",
                    Preset = GamePresetKind.Prototype,
                    ConfigSource = ConfigSourceKind.Json
                };
                var preview = GameScaffoldingEngine.PreviewCreateGame(tmp, req, Path.Combine(RepoRoot, "Tools/Templates/ConfigSource"));
                Assert(preview.CanApply &&
                       preview.SelectedModules.Contains("hcgf.ui") &&
                       preview.SelectedModules.Contains("hcgf.config") &&
                       preview.SelectedModules.Contains("hcgf.economy"),
                    "Prototype preset must include UI, Config, and Economy (IWallet)");

                var tplRoot = Path.Combine(RepoRoot, "Tools/Templates/ConfigSource");
                var created = GameScaffoldingEngine.ApplyCreateGame(tmp, req, tplRoot);
                Assert(created.Succeeded && File.Exists(Path.Combine(tmp, "ProjectSettings/HCGF/game-profile.json")), "ApplyCreateGame failed");
                Assert(File.Exists(Path.Combine(tmp, "Assets/Game/Bootstrap/GameScope.cs")), "Missing starter GameScope.cs");
                Assert(File.Exists(Path.Combine(tmp, "Sources/ConfigSource/JSON/schema.json")), "JSON template not copied");
                Assert(!Directory.Exists(Path.Combine(tmp, "Sources/ConfigSource/Luban")), "Must not copy both config sources");

                var featureTplRoot = Path.Combine(RepoRoot, "Tools/Templates/Features");
                var availTpls = GameScaffoldingEngine.ListAvailableFeatureTemplates(featureTplRoot);
                Assert(availTpls.Count == 5 && availTpls.Contains("CheckIn") && availTpls.Contains("BattlePass"),
                    $"Expected 5 feature templates, got {availTpls.Count}");
                var imp = GameScaffoldingEngine.ImportFeatureTemplates(tmp, new[] { "CheckIn", "Quest" }, featureTplRoot);
                Assert(imp.Succeeded &&
                       File.Exists(Path.Combine(tmp, "Assets/Game/Features/CheckIn/CheckInFeature.cs")) &&
                       File.Exists(Path.Combine(tmp, "Assets/Game/Features/Quest/QuestFeature.cs")),
                    "ImportFeatureTemplates failed to copy CheckIn/Quest templates");

                var feat = GameScaffoldingEngine.CreateFeature(tmp, "DailyBonus", withUiWindow: true, withSaveModel: true);
                Assert(feat.Succeeded && feat.CreatedFiles.Count == 5,
                    $"CreateFeature expected 5 v2 files (Save, UseCase, View, Presenter, PlayTests), got {feat.CreatedFiles.Count}");
                var pres = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Features/DailyBonus/DailyBonusPresenter.cs"));
                Assert(pres.Contains("[HcgfWindow(") && pres.Contains("ui/dailybonus") && pres.Contains("WindowPresenter<DailyBonusView>"),
                    "Generated v2 presenter missing [HcgfWindow] or WindowPresenter<DailyBonusView>");
                var saveCode = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Features/DailyBonus/DailyBonusSave.cs"));
                Assert(saveCode.Contains("[HcgfSave(\"game.dailybonus\""), "Generated v2 save model missing [HcgfSave]");
                Assert(File.Exists(Path.Combine(tmp, "Assets/Game/Features/DailyBonus/DailyBonusView.cs")), "Missing generated v2 View");
                Assert(File.Exists(Path.Combine(tmp, "Assets/Game/Tests/PlayMode/DailyBonusPlayTests.cs")), "Missing generated PlayTests");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private sealed class StaticLoader : IConfigTableLoader
        {
            public object Value { get; set; }
            public Type TableType { get; }
            public StaticLoader(Type t, object v) { TableType = t; Value = v; }
            public UniTask<object> LoadTableAsync(CancellationToken ct) => UniTask.FromResult(Value);
        }

        private sealed class TestValidator : IConfigReferenceValidator
        {
            private readonly bool _throw;
            public TestValidator(bool shouldThrow) => _throw = shouldThrow;
            public void ValidateReferences(Func<Type, object> resolveTable)
            {
                resolveTable(typeof(string));
                if (_throw) throw new InvalidOperationException("broken_ref");
            }
        }

        private sealed class StubTransport : IHttpTransport
        {
            private readonly Queue<HttpResponse> _queue = new Queue<HttpResponse>();
            public List<HttpTransportRequest> Requests { get; } = new List<HttpTransportRequest>();
            public void QueueResponse(HttpResponse r) => _queue.Enqueue(r);
            public UniTask<HttpResponse> SendAsync(HttpTransportRequest request, CancellationToken ct)
            {
                Requests.Add(request);
                return UniTask.FromResult(_queue.Count > 0 ? _queue.Dequeue() : new HttpResponse(200, "{}"));
            }
        }

        private sealed class FakeMiniGameBridge : ISyncStorageBridge
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>(StringComparer.Ordinal);
            public long? RemainingBytes { get; set; }
            public bool SimulateHostError { get; set; }
            public SyncStorageResult GetString(string key)
                => SimulateHostError ? new SyncStorageResult(SyncStorageStatus.HostError)
                 : _kv.TryGetValue(key, out var v) ? new SyncStorageResult(SyncStorageStatus.Ok, v)
                 : new SyncStorageResult(SyncStorageStatus.NotFound);
            public SyncStorageStatus SetString(string key, string value)
            {
                if (SimulateHostError) return SyncStorageStatus.HostError;
                _kv[key] = value;
                return SyncStorageStatus.Ok;
            }
            public SyncStorageStatus Remove(string key) { _kv.Remove(key); return SyncStorageStatus.Ok; }
            public long? GetRemainingBytes() => RemainingBytes;
        }

        private sealed class DelayedPopup : WindowPresenterBase<FakeView, UniTaskCompletionSource>
        {
            public override bool CacheOnClose => true;
            public int Starts, Ends;
            public CancellationToken LastToken;
            protected override UniTask OnOpenAsync(UniTaskCompletionSource gate, CancellationToken token)
            {
                Starts++;
                LastToken = token;
                return gate?.Task ?? UniTask.CompletedTask; // simulate a non-cooperative async callback
            }
            protected override void OnBeforeClose() => Ends++;
        }

        private static void RejectDuplicatePopupWhileOpening()
        {
            using var ui = new UIService();
            var popup = new DelayedPopup();
            ui.RegisterFactory(() => popup);
            var gate = new UniTaskCompletionSource();
            var pending = ui.OpenAsync<DelayedPopup, UniTaskCompletionSource>(gate);
            bool rejected = false;
            try { ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { rejected = true; }
            gate.TrySetResult();
            pending.GetAwaiter().GetResult();
            Assert(rejected && popup.Starts == 1 && ui.OpenCount == 1, "Reentrant open bypassed pending guard");
        }

        private static void BackCancelsPendingPopupAndReleasesFirstView()
        {
            using var ui = new UIService();
            int blocks = 0;
            ui.SetInputBlockerHooks(() => blocks++, () => blocks--);
            var view = new FakeView();
            var popup = new DelayedPopup();
            popup.AttachView(view);
            ui.RegisterFactory(() => popup);
            var gate = new UniTaskCompletionSource();
            var pending = ui.OpenAsync<DelayedPopup, UniTaskCompletionSource>(gate);
            Assert(ui.HandleBackPressed(), "Back should target pending popup");
            gate.TrySetResult();
            bool canceled = false;
            try { pending.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && popup.Ends == 1 && ui.OpenCount == 0 && blocks == 0 && view.Destroyed == 1,
                "Back allowed a late success or leaked a never-cached view");
        }

        private static void RefreshPopupResetsScopeAndCanBeCanceled()
        {
            using var ui = new UIService();
            var view = new FakeView();
            var popup = new DelayedPopup();
            popup.AttachView(view);
            ui.RegisterFactory(() => popup);
            ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult();
            var prior = popup.LastToken;
            var gate = new UniTaskCompletionSource();
            var pending = ui.OpenAsync<DelayedPopup, UniTaskCompletionSource>(gate);
            ui.Close<DelayedPopup>();
            gate.TrySetResult();
            bool canceled = false;
            try { pending.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && prior.IsCancellationRequested && popup.Ends == 2 && ui.OpenCount == 0,
                "Refresh must release previous subscriptions and honor close");
            Assert(ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult() == popup && view.Visible && view.Destroyed == 0,
                "Previously cached view must remain reusable");
            ui.Dispose();
            Assert(view.Destroyed == 1 && popup.Ends == 3, "Shutdown must unbind and destroy cached view once");
        }

        private static void DisposeDuringPopupOpenRejectsLateCallback()
        {
            var ui = new UIService();
            var view = new FakeView();
            var popup = new DelayedPopup();
            popup.AttachView(view);
            ui.RegisterFactory(() => popup);
            var gate = new UniTaskCompletionSource();
            var pending = ui.OpenAsync<DelayedPopup, UniTaskCompletionSource>(gate);
            ui.Dispose();
            gate.TrySetResult();
            bool canceled = false;
            try { pending.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && ui.OpenCount == 0 && view.Destroyed == 1 && popup.Ends == 1,
                "Shutdown must terminate pending open before releasing views");
            try { ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult(); }
            catch (ObjectDisposedException) { return; }
            Assert(false, "Disposed service accepted open");
        }

        private sealed class FakeView : IWindowView
        {
            public bool Visible { get; private set; }
            public void SetVisible(bool v) => Visible = v;
            public int Destroyed;
            public void DestroyView() { Visible = false; Destroyed++; }
        }

        private sealed class TestPresenter : WindowPresenterBase<FakeView, string>
        {
            public string LastArg { get; private set; }
            public CancellationToken CapturedToken { get; private set; }
            protected override UniTask OnOpenAsync(string args, CancellationToken windowCt)
            {
                LastArg = args;
                CapturedToken = windowCt;
                return UniTask.CompletedTask;
            }
        }

        private sealed class FullscreenTestPresenter : WindowPresenterBase<FakeView, string>
        {
            public override bool Fullscreen => true;
        }

        private sealed class V2AutoPresenter : WindowPresenter<FakeView>
        {
            public int OpenCalls { get; private set; }
            public int DisposedCount { get; private set; }
            protected override UniTask OnOpenAsync(CancellationToken ct)
            {
                OpenCalls++;
                BindDisposable(new ActionDisp(() => DisposedCount++));
                return UniTask.CompletedTask;
            }
            private sealed class ActionDisp : IDisposable
            {
                private readonly Action _a;
                public ActionDisp(Action a) => _a = a;
                public void Dispose() => _a();
            }
        }

        private static void V2_UnifiedWindowPresenter_AutoDescriptor_And_IUI_Facade()
        {
            using var ui = new UIService();
            IUI facade = ui;
            var view = new FakeView();
            ui.RegisterDescriptor(new RegisteredWindowDescriptor(typeof(V2AutoPresenter), UILayer.Overlay, cache: true, fullscreen: true, closeOnBack: true, address: "ui/v2auto"));
            ui.RegisterFactory(typeof(V2AutoPresenter), () =>
            {
                var p = new V2AutoPresenter();
                p.AttachView(view);
                return p;
            });

            var p1 = facade.OpenAsync<V2AutoPresenter>().GetAwaiter().GetResult();
            Assert(p1.Layer == UILayer.Overlay && p1.CacheOnClose && p1.Fullscreen && p1.OpenCalls == 1,
                "Descriptor metadata was not automatically applied to WindowPresenter");
            Assert(facade.RedDots != null && facade.Popups != null, "IUI facade missing RedDots/Popups");
            facade.RedDots.SetCount("shop/daily", 2);
            Assert(facade.RedDots.GetCount("shop") == 2, "IUI.RedDots aggregation failed");
            Assert(facade.HandleBack() && !p1.IsOpen && p1.DisposedCount == 1 && view.Destroyed == 0,
                "IUI.HandleBack should close cached presenter and dispose WindowScope bindings");
            var p2 = facade.OpenAsync<V2AutoPresenter>().GetAwaiter().GetResult();
            Assert(ReferenceEquals(p1, p2) && p2.OpenCalls == 2, "Cached WindowPresenter was not reused");
        }

        private sealed class PerButtonPresenter : WindowPresenter<FakeView>
        {
            public int CallbackWhileOpenCount;
            public UniTask TriggerKeyedAsync(object key, Func<CancellationToken, UniTask> work)
                => RunBusyAsync(key, work, Scope.OpenToken);
            public UniTask TriggerCommercialAsync<T>(object key, Func<UniTask<T>> work, Action<T> onDone)
                => RunCommercialBusyAsync(key, work, r => { CallbackWhileOpenCount++; onDone?.Invoke(r); });
            public bool CheckKeyBusy(object key) => IsKeyBusy(key);
        }

        private static void UI_RejectReopenWhileClosing()
        {
            using var ui = new UIService();
            ui.RegisterFactory(() => new PerButtonPresenter());
            var original = ui.OpenAsync<PerButtonPresenter>().GetAwaiter().GetResult();
            var rejected = false;
            // Acquire runs inside CloseAsync before the first await, including on CI without Unity.
            ui.SetInputBlockerHooks(() =>
            {
                ui.SetInputBlockerHooks(null, null);
                try { ui.OpenAsync<PerButtonPresenter>().GetAwaiter().GetResult(); }
                catch (InvalidOperationException) { rejected = true; }
            }, null);
            Assert(ui.CloseAsync<PerButtonPresenter>().GetAwaiter().GetResult() && rejected && !original.IsOpen,
                "A reentrant Open must not slip between CloseAsync and its removal from the stack");
            Assert(ui.OpenAsync<PerButtonPresenter>().GetAwaiter().GetResult().IsOpen,
                "A completed close must release the type guard");
        }

        private static void V2_UI_CloseAsync_PerButtonBusy_CommercialClick_And_AudioLazyPlay()
        {
            // 1. IUI.CloseAsync closes cleanly & prevents double-close
            using var ui = new UIService();
            IUI facade = ui;
            var p = new PerButtonPresenter();
            p.AttachView(new FakeView());
            ui.RegisterFactory(() => p);

            facade.OpenAsync<PerButtonPresenter>().GetAwaiter().GetResult();
            Assert(p.IsOpen && ui.OpenCount == 1, "Presenter failed to open");

            // 2. Per-button busy keys do not block sibling buttons
            var gateA = new UniTaskCompletionSource();
            var bRan = false;
            var taskA = p.TriggerKeyedAsync("btnA", async ct => await gateA.Task);
            Assert(p.CheckKeyBusy("btnA") && !p.CheckKeyBusy("btnB"), "Busy key A should not block key B");
            p.TriggerKeyedAsync("btnB", _ => { bRan = true; return UniTask.CompletedTask; }).GetAwaiter().GetResult();
            Assert(bRan, "Sibling button B should execute while button A is busy");
            gateA.TrySetResult();
            taskA.GetAwaiter().GetResult();

            // 3. Commercial click outlives window close while suppressing stale UI callback
            var txGate = new UniTaskCompletionSource<int>();
            var txCompleted = false;
            var commTask = p.TriggerCommercialAsync("buyBtn", async () =>
            {
                var v = await txGate.Task;
                txCompleted = true;
                return v;
            }, _ => { });

            Assert(facade.CloseAsync<PerButtonPresenter>().GetAwaiter().GetResult(), "IUI.CloseAsync should return true");
            Assert(!p.IsOpen && ui.OpenCount == 0, "Window should be closed after CloseAsync");
            Assert(!facade.CloseAsync<PerButtonPresenter>().GetAwaiter().GetResult(), "Closing already-closed window must return false");

            txGate.TrySetResult(77);
            commTask.GetAwaiter().GetResult();
            Assert(txCompleted && p.CallbackWhileOpenCount == 0,
                "Commercial work must finish after close without invoking UI callback on closed presenter");

            // 4. AudioService first-play lazy load plays SFX instead of silently dropping + configurable settings
            var assets = new LocalAssetService();
            assets.RegisterLogicalAddress("sfx/click", _ => UniTask.FromResult<object>("clip_obj"));
            var clock = new TestClock { MonoMs = 100 };
            var settings = new AudioRuntimeSettings { MaxSfxPoolSize = 4, SfxThrottleMs = 20, PlayAfterLazyLoad = true };
            using var audio = new AudioService(new AudioPrefsModel(), clock: clock, assets: assets, settings: settings);
            audio.PlaySfx("sfx/click");
            Assert(audio.CachedSfxCount == 1 && audio.SfxPlayedCount == 1,
                $"Expected lazy first-play to cache & play SFX, cached={audio.CachedSfxCount}, played={audio.SfxPlayedCount}");
            clock.MonoMs = 110; // within 20ms throttle
            audio.PlaySfx("sfx/click");
            Assert(audio.SfxPlayedCount == 1, "Throttle should block repeat within 20ms");
            clock.MonoMs = 125; // past 20ms throttle
            audio.PlaySfx("sfx/click");
            Assert(audio.SfxPlayedCount == 2, "SFX should play after custom 20ms throttle");
        }

        private static void V2_IConfig_Facade_Aggregates_Tables_Remote_And_Experiments()
        {
            var tables = new ConfigService(new IConfigTableLoader[] { new StaticLoader(typeof(string), "demo_table") });
            var remote = new FiveLayerRemoteConfigService();
            remote.SetStaticDefault("max_lives", "5");
            remote.SetEmergencySwitch("kill_event", true);
            IConfig config = new ConfigFacade(tables, remote, remote);

            config.LoadAllAsync().GetAwaiter().GetResult();
            Assert(config.IsLoaded && config.Get<string>() == "demo_table", "IConfig static table lookup failed");
            Assert(config.GetInt("max_lives") == 5 && config.IsEmergencyStopped("kill_event"), "IConfig remote/emergency lookup failed");
            Assert(config.GetVariant("exp_shop", "control") == "control", "IConfig experiment fallback failed");
        }

        private sealed class TestClock : IClock
        {
            public long UtcNowMilliseconds => 1700000000000L;
            public long MonoMs;
            public long MonotonicMilliseconds => MonoMs;
        }

        private sealed class StubFaultSource : ISimulationFaultSource
        {
            public bool Active;
            public SimulationFaultSnapshot Snapshot;
            public bool IsActive => Active;
            public SimulationFaultSnapshot Current => Snapshot;
            public bool TryGetActiveFault(string domain, out string faultKey) { faultKey = null; return false; }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.framework")))
                dir = dir.Parent;
            return dir?.FullName ?? Directory.GetCurrentDirectory();
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(src, f);
                var outPath = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.Copy(f, outPath, true);
            }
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
