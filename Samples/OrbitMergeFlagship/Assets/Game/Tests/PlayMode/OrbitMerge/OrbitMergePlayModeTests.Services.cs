using Game.Features.Expedition;
using System.Collections;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Lifecycle;
using HCGF.Runtime.Privacy;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Config;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        [UnityTest]
        public IEnumerator DebugLab_LocalGoTime_AnchorsGameWithoutMutatingLab()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var clock = services.Resolve<HCGF.Contracts.Time.ITrustedClock>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            yield return null;
            Click(view.CellButton(8));
            Assert.AreEqual(0L, clock.LastServerAnchorUtcMs);
            if (DebugDeactivated)
            {
                Click(view.CellButton(14));
                yield return null;
                StringAssert.Contains("Debug off", view.RenderedStatusText);
                Assert.AreEqual(0L, clock.LastServerAnchorUtcMs);
                yield break;
            }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var start = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                Click(view.CellButton(14));
                float deadline = Time.realtimeSinceStartup + 8f;
                while (view.RenderedStatusText.Contains("Requesting") && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.GreaterOrEqual(clock.LastServerAnchorUtcMs, start, view.RenderedStatusText);
                Assert.LessOrEqual(clock.LastServerAnchorUtcMs, System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                StringAssert.Contains("Game: ServerAnchored " + clock.LastServerAnchorUtcMs, view.RenderedStatusText);
                StringAssert.Contains("T 86400s   LocalUnverified", view.RenderedStatsText);
                yield return null;
            }
            var anchor = clock.LastServerAnchorUtcMs;
            Click(view.CellButton(7));
            Click(view.CellButton(15));
            Click(view.MergeButton);
            Assert.AreEqual(anchor, clock.LastServerAnchorUtcMs);
        }

        [UnityTest]
        public IEnumerator EventLab_Privacy_Retry_Reload_AndBatch()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var baseline = services.Resolve<IConsentService>().CurrentState;
            void Tap(int index) => Click(view.CellButton(index));
            void Message(string text) => StringAssert.Contains(text, view.RenderedStatusText);
            void Stats(string text) => StringAssert.Contains(text, view.RenderedStatsText);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.FlushButton);
            Click(view.QueueButton); Message("Trace 2 stages. Masked");
            Click(view.FlushButton); Message("Revenue B: Ads 0   IAP 0");
            Tap(0); Click(view.FlushButton); Message("Revenue B: Ads 1   IAP 1");
            Tap(12); Click(view.FlushButton); Message("Revenue B: Ads 0   IAP 0"); Stats("Consent Off");
            Tap(0); Tap(12); Click(view.FlushButton); Message("Revenue B: Ads 1   IAP 0"); Stats("Consent Off");
            Tap(15);
            Tap(2); Message("Track blocked"); Stats("Consent Off   Queue 0   A 0   B 0");
            Tap(0); Tap(4); Message("Schema rejected 1");
            Tap(5); Message("Filtered 1");
            Tap(6); Tap(10); Message("Stored 0 B   Write errors 1");
            Tap(11); StringAssert.DoesNotContain("Stored 0 B", view.RenderedStatusText);
            Tap(9); Stats("Queue 0");
            Tap(13); Message("Flushed 1   Batches 1");
            Tap(3); Message("both masked, mode preserved");
            Tap(12); Tap(2); Stats("Queue 0   A 2   B 2");
            Tap(12); Tap(2); Stats("Queue 1   A 3   B 2");
            Tap(12); Tap(13); Stats("Queue 0   A 4   B 3");
            Tap(7); Message("Dropped 2"); Stats("Queue 8");
            Tap(8); Tap(9); Tap(13); Message("Flushed 8   Batches 3");
            Tap(6); Tap(8); Tap(1); Message("Stored 0 B"); Stats("Consent Off   Queue 0");
            Tap(0); Tap(9); Tap(13); Message("Flushed 0");
            Tap(6); Tap(6); Tap(14); Message("A revoked consent. B received 0");
            Stats("Consent Off   Queue 0   A 13   B 11");
            Tap(15); Stats("Consent Off   Queue 0   A 0   B 0");
            Click(view.CloudSyncButton); Message("FileBucketStore");
            Tap(1); Message("Stored 0 B");
            Tap(0); Tap(6); Tap(8); Message("Masked   Errors 0");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, services.Resolve<IConsentService>().CurrentState);

            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var next = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !next.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(next.CommercialReadyReached);
            view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.LiveButton); Click(view.ToggleLangButton); Click(view.FlushButton);
            Click(view.CloudSyncButton); Stats("Host Consent Off");
            Tap(2); Message("Track blocked");
            Click(view.ToggleLangButton); Message("Masked   Errors 0");
            Tap(0); Tap(13); Message("Flushed 1   Batches 1");
            Tap(3); Message("both masked, mode preserved");
            Click(view.ToggleLangButton); Message("Stored 0 B");
            Tap(7); Tap(11); Message("Masked   Errors 0");
            Click(view.CloudSyncButton); Click(view.CloudSyncButton);
            Tap(1); Message("Stored 0 B");
            Tap(0); Tap(13); Message("Flushed 0");
            Tap(6); Tap(8); Tap(15); Message("Stored 0 B");
            Click(view.MergeButton);
        }

        private static bool DebugDeactivated =>
            System.Array.IndexOf(HCGF.Generated.HcgfGeneratedBootstrap.DeactivatedModuleIds, "hcgf.debug") >= 0;

        [UnityTest]
        public IEnumerator DebugLab_CommandOwnership_AnchoredTime_AndIsolation()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            var baseline = view.RenderedStatsText;
            var liveRead = HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.ReadFaultSnapshot;
            if (DebugDeactivated) Assert.IsNull(liveRead);
            else Assert.IsNotNull(liveRead);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            yield return null;
            void Tap(int cell) => Click(view.CellButton(cell));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            var timings = services.Resolve<BootTimings>();
            Assert.That(timings.PlatformMs, Is.GreaterThanOrEqualTo(0L));
            Assert.That(timings.ConfigMs, Is.GreaterThanOrEqualTo(timings.PlatformMs));
            Assert.That(timings.HudMs, Is.GreaterThanOrEqualTo(timings.ConfigMs));
            Assert.That(timings.CommercialMs, Is.GreaterThanOrEqualTo(timings.HudMs));
            Click(view.InboxButton);
            Stats($"Boot ms   Platform {timings.PlatformMs}   Config {timings.ConfigMs}");
            string summary = view.RenderedStatusText;
            Message($"HUD {timings.HudMs} ms   Commercial {timings.CommercialMs} ms   Providers ");
            int count = int.Parse(summary.Substring(summary.LastIndexOf(' ') + 1));
            Assert.That(count, Is.InRange(1, 128));
            var rows = new System.Collections.Generic.HashSet<string>();
            for (int i = 1; i <= count; i++)
            {
                Click(view.InboxButton);
                Stats($"{i}/{count}   I");
                Assert.IsTrue(rows.Add(view.RenderedStatusText), view.RenderedStatusText);
            }
            CollectionAssert.Contains(rows, "Sim   hcgf.monetization.ads.sim");
            CollectionAssert.Contains(rows, "Prod   hcgf.save.file");
            Click(view.InboxButton);
            Assert.AreEqual(summary, view.RenderedStatusText);
            Debug.Log($"[OrbitMerge] {summary}   Platform {timings.PlatformMs}   Config {timings.ConfigMs}");
            var modules = services.Resolve<IModuleReadinessRegistry>();
            Assert.IsTrue(modules.QueryCapability<IConfigService>().IsOperational);
            Assert.IsTrue(modules.IsModuleOperational("hcgf.runtime.core"));
            var ids = modules.GetRegisteredModuleIds();
            var off = modules.GetDeactivatedModuleIds();
            Tap(13); Message($"Modules {ids.Count}   Off {off.Count}");
            foreach (var id in ids) { Tap(13); Message(id + "   Enabled"); }
            foreach (var id in off) { Tap(13); Message(id + "   Deactivated"); }
            Tap(13); Message("Ad gate");
            Debug.Log($"[OrbitMerge] Debug Lab inspected {ids.Count} registered and {off.Count} disabled modules");
            if (DebugDeactivated)
            {
                CollectionAssert.Contains(off, "hcgf.debug");
                CollectionAssert.DoesNotContain(ids, "hcgf.debug");
                Tap(0); Message("Debug off");
                Tap(1); Message("Debug off");
                Stats("Disabled");
                Click(view.MergeButton);
                Assert.AreEqual(baseline, view.RenderedStatsText);
                yield break;
            }
            void Profile(string expected)
            {
                Click(view.InterstitialButton);
                Message(expected);
                Stats("Pending 0   Last -");
            }
            void Buffer() => Click(view.RewardedAdButton);
            Buffer(); Stats("Window 150 ms   Pending 2   Last -");
            Profile("Android base   150 ms");
            Profile("WeChat   240 ms");
            Profile("Douyin   300 ms");
            Profile("Douyin Dev   400 ms");
            Buffer(); Stats("Window 400 ms   Pending 2   Last -");
            Buffer(); Stats("Pending 1   Last A");
            Buffer(); Stats("Pending 0   Last D"); Message("+400 ms");
            Profile("Installed   150 ms");
            Buffer(); Tap(15); Buffer(); Stats("Pending 2   Last -");
            Tap(15);
            Tap(1); Message("not bound");
            Tap(0); Tap(1); Stats("Points 1 ");
            Tap(2); Tap(1); Stats("Points 6 ");
            Tap(3); Tap(1); Message("not bound");
            Tap(4); Tap(5); Stats("T 10s   RollbackDetected");
            Tap(11); Message("Anchor required");
            Tap(7); Tap(6); Stats("T 10s   ServerAnchored");
            Tap(11); Stats("Claims 1 ");
            Tap(11); Message("Already claimed");
            Tap(8); Stats("T 86410s");
            Tap(12); Message("Fault 86400s");
            Assert.IsFalse(liveRead().HasAnyActiveFault);
            Tap(11); Stats("Claims 2 ");
            Tap(9); Tap(11); Message("Already claimed");
            Tap(10); Tap(11); Stats("Claims 2   T 10s");
            Tap(0); Tap(15); Tap(1); Message("not bound");
            Stats("Points 0   Claims 0   T 0s");
            Tap(2); Tap(8); Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreSame(liveRead, HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.ReadFaultSnapshot);
            Assert.IsFalse(liveRead().HasAnyActiveFault);
        }

        [UnityTest]
        public IEnumerator EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas()
        {
            // Keep the generated cloud registration while retaining the isolated file store.
            _override.Dispose();
            InstallDevice(_saveDir, useTestServer: false);
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;

            var platform = services.Resolve<IPlatformService>();
            Assert.AreEqual(PlatformKind.Editor, platform.Kind);
            Assert.IsFalse(platform.IsMiniGame);
            var safe = Screen.safeArea;
            Assert.AreEqual(new SafeAreaRect(safe.x, safe.y, safe.width, safe.height), platform.GetSafeArea());
            var driver = services.Resolve<IHapticsDriver>();
            Assert.AreEqual("HCGF.Platform.DefaultHapticsDriver", driver.GetType().FullName);
            driver.Trigger(HapticIntensity.None);
            driver.Trigger(HapticIntensity.Heavy);
            var sidebar = services.Resolve<ISidebarService>();
            Assert.IsFalse(sidebar.IsSupported);
            yield return UniTask.ToCoroutine(async () =>
            {
                var login = await platform.LoginAsync();
                Assert.IsTrue(login.Succeeded);
                Assert.AreEqual("guest_local", login.Value);
                Assert.IsFalse(await sidebar.CheckEnteredFromSidebarAsync());
                var result = await sidebar.NavigateToSidebarAsync();
                Assert.IsFalse(result.Succeeded);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.PlatformUnsupported, result.Reason);
            });

            var cloud = services.Resolve<ICloudSaveTransport>();
            Assert.AreEqual("HCGF.Online.Simulation.DevSimCloudSaveTransport", cloud.GetType().FullName);
            var id = services.Resolve<IPlayerSession>().Current.Scope.StorageId;
            var game = services.Resolve<OrbitMergeUseCase>();
            for (int i = 0; i < 10; i++) Assert.IsTrue(game.MergePair());
            var beforeRefill = services.Resolve<ExpeditionUseCase>().Coins;
            Assert.IsFalse(game.MergePair());
            Assert.AreEqual(beforeRefill, services.Resolve<ExpeditionUseCase>().Coins);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.CloudSyncButton);
            for (int i = 0; i < 120 && !view.RenderedStatusText.StartsWith("Cloud synced"); i++) yield return null;
            Assert.AreEqual("Cloud synced v1", view.RenderedStatusText);
            yield return UniTask.ToCoroutine(async () =>
            {
                var first = await cloud.GetLatestAsync(id, default);
                Assert.IsTrue(first.Succeeded);
                Assert.AreEqual(1, first.Value.Version);
                Assert.IsTrue(OrbitBoardCheckpoint.TryRead(first.Value.PayloadBase64, out var refill));
                Assert.AreEqual(10, refill.TotalMerges);
                Assert.AreEqual(OrbitBoardCheckpoint.Encode(game.Board), first.Value.PayloadBase64);
                Assert.IsTrue(game.MergePair());
                var awarded = services.Resolve<ExpeditionUseCase>().Coins;
                Assert.Greater(awarded, beforeRefill);
                Assert.IsTrue(game.UndoLastMerge());
                Assert.IsFalse(game.MergePair());
                Assert.IsTrue(game.MergePair());
                Assert.AreEqual(awarded, services.Resolve<ExpeditionUseCase>().Coins);
                var stale = await cloud.PutCasAsync(id, 0, "AQ==", default);
                Assert.IsTrue(stale.Succeeded);
                Assert.IsTrue(stale.Value.Conflict);
                Assert.IsFalse(stale.Value.Succeeded);
                var latest = await cloud.GetLatestAsync(id, default);
                Assert.IsTrue(latest.Succeeded);
                Assert.AreEqual(1, latest.Value.Version);
                Assert.AreEqual(first.Value.PayloadBase64, latest.Value.PayloadBase64);
            });
        }

        [UnityTest]
        public IEnumerator Device_UnsupportedRecording_AndNumberRush()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            var baseline = view.RenderedStatsText;
            Click(view.LiveButton);
            Click(view.InboxButton);
            yield return null;
            StringAssert.Contains("Rec N/A", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(4).interactable);
            Click(view.CellButton(1));
            StringAssert.Contains("Sidebar unavailable", view.RenderedStatusText);
            Click(view.CellButton(0));
            StringAssert.Contains("Area ", view.RenderedStatusText);
            Click(view.QueueButton);
            StringAssert.Contains("Sidebar unavailable", view.RenderedStatusText);
            Click(view.CellButton(8));
            StringAssert.Contains("Wrong order", view.RenderedStatusText);
            foreach (int index in new[] { 9, 14, 11, 8, 13, 10, 15, 12 }) Click(view.CellButton(index));
            StringAssert.Contains("Win", view.RenderedStatsText);
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator ConfigLab_RealInputs_Freeze_Stop_Rollback_AndStickyExposure()
        {
            OrbitMergeHudViewBehaviour view = null;
            IEnumerator LoadPanel()
            {
                yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
                var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
                for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
                Assert.IsTrue(boot.CommercialReadyReached);
                view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
                yield return null;
                Click(view.LiveButton);
                Click(view.UndoButton);
                StringAssert.Contains("Drop 2", view.RenderedStatsText);
            }
            void Tap(int index) => Click(view.CellButton(index));
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);

            yield return LoadPanel();
            var tables = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<IConfigService>();
            var levels = tables.Get<Game.Core.Configs.Generated.LevelConfigTable>();
            var items = tables.Get<Game.Core.Configs.Generated.ItemConfigTable>();
            for (var cycle = 0; cycle < 2; cycle++)
            {
                Click(view.UndoButton); Status("Bad ref blocked: 50 coins");
                Click(view.UndoButton); Status("Canceled: 50 coins");
                Click(view.UndoButton); Status("Retry applied: 90 coins");
                Assert.AreSame(levels, tables.Get<Game.Core.Configs.Generated.LevelConfigTable>());
                Assert.AreSame(items, tables.Get<Game.Core.Configs.Generated.ItemConfigTable>());
            }
            Tap(0); Status("Reward 50 coins");
            Tap(0); Status("Reward 80 coins");
            Tap(0); Status("Reward 5 gems");
            Tap(1); Stats("Drop 3   v1");
            Tap(4); Stats("Drop 3   bad");
            Tap(5); Stats("Drop 3   bad");
            Tap(6); Stats("Drop 2   empty");
            Tap(1);
            Tap(10);
            Tap(2); Stats("Drop 3   v2");
            Tap(10); Status("Already frozen");
            Tap(12);
            Tap(15); Status("Meteor disabled");
            Click(view.MeteorButton); Status("Meteor disabled");
            Tap(13);
            Tap(11); Stats("Drop 4   v2");
            Tap(3); Stats("Drop 3   v1");
            Tap(8);
            var interval = view.RenderedStatsText.Contains("AB A") ? 5 : 6;
            Stats("Drop " + interval);
            Tap(14); Status("No exposure recorded");
            Tap(15); Stats("Drop in " + interval);
            Tap(12); Stats("Drop in " + (interval - 1));
            Click(view.LiveButton);
            yield return null;
            Click(view.UndoButton);
            Tap(14); Status("Sector 1");
            var first = view.RenderedStatusText;
            Tap(9); Stats("Drop 3   v1");
            yield return LoadPanel();
            Tap(8); Stats("Drop " + interval);
            Tap(15);
            Click(view.LiveButton);
            yield return null;
            Click(view.UndoButton);
            Tap(14);
            Assert.AreEqual(first, view.RenderedStatusText, "Replaying must not rewrite the first exposure");
        }

        [UnityTest]
        public IEnumerator Privacy_LateNativeReply_CannotOverrideDenialOrCancellation()
        {
            var response = new UniTaskCompletionSource<ConsentState>();
            var consent = new LocalConsentService(new ConsentPrefsModel(), promptBridge: _ => response.Task);
            var pending = consent.EnsureConsentAsync();
            yield return null;
            consent.ApplyDecision(ConsentState.Denied);
            response.TrySetResult(ConsentState.GrantedPersonalized);
            yield return null;
            Assert.AreEqual(ConsentState.Denied, pending.GetAwaiter().GetResult());
            Assert.IsFalse(consent.AllowsThirdPartySdks);

            consent.ApplyDecision(ConsentState.Unknown);
            response = new UniTaskCompletionSource<ConsentState>();
            using var window = new System.Threading.CancellationTokenSource();
            var canceled = consent.EnsureConsentAsync(window.Token);
            window.Cancel();
            response.TrySetResult(ConsentState.GrantedNonPersonalized);
            yield return null;
            Assert.Catch<System.OperationCanceledException>(() => canceled.GetAwaiter().GetResult());
            Assert.AreEqual(ConsentState.Unknown, consent.CurrentState);
            Assert.IsFalse(consent.AllowsThirdPartySdks);

            response = new UniTaskCompletionSource<ConsentState>();
            var retry = consent.EnsureConsentAsync();
            response.TrySetResult(ConsentState.GrantedNonPersonalized);
            yield return null;
            Assert.AreEqual(ConsentState.GrantedNonPersonalized, retry.GetAwaiter().GetResult());
            Assert.IsTrue(consent.AllowsThirdPartySdks);
        }

        private sealed class StartupProbe : IRedDotService, IEventBus, IHapticsService, IConfigService
        {
            public bool IsLoaded => throw new System.InvalidOperationException("snapshot");
            public TTable Get<TTable>() where TTable : class => null;
            public UniTask LoadAllAsync(System.Threading.CancellationToken ct = default) => UniTask.CompletedTask;

            public int FailAt;
            public int Attempts;
            public int Active;

            private sealed class Watch : System.IDisposable
            {
                private readonly StartupProbe _owner;
                public Watch(StartupProbe owner) => _owner = owner;
                public void Dispose() => _owner.Active--;
            }

            private System.IDisposable Acquire()
            {
                if (++Attempts == FailAt) throw new System.InvalidOperationException("subscribe");
                Active++;
                return new Watch(this);
            }

            public System.IDisposable Subscribe(string path, System.Action<int> listener) => Acquire();
            public System.IDisposable Subscribe<T>(System.Action<T> handler) where T : struct => Acquire();
            public void Publish<T>(in T evt) where T : struct { }
            public void SetCount(string path, int count) { }
            public int GetCount(string path) => 0;
            public bool Enabled { get; set; }
            public HapticStrength Strength { get; set; }
            public void Play(HapticIntensity intensity) { }
        }

        [Test]
        public void HudConstruction_ReleasesSubscriptionsAfterEveryFailure()
        {
            using var owner = new HCGF.Runtime.Lifecycle.PlayerSessionService();
            var claims = new HCGF.Runtime.Save.LocalClaimLedgerModel();
            var save = new HCGF.Runtime.Save.ShardedSaveService(new HCGF.Runtime.Save.InMemoryBucketStore(),
                owner, new HCGF.Contracts.Save.ISaveableModel[] { claims });
            var probe = new StartupProbe();
            // No game is opened. Fail in validation, in each subscription, then in the first snapshot.
            OrbitMergeUseCase Construct(bool valid) => new OrbitMergeUseCase(
                new OrbitMergeSaveModel(), new OrbitPreferences(), save, claims,
                fulfillment: null, economy: null, entitlements: null, config: probe, loc: null,
                consent: null, ads: null, purchases: null, cloud: null, redDots: probe, haptics: probe,
                moves: null, body: null, createLab: null, vault: null, device: null, trail: null,
                pressure: null, createTurn: null, beacon: null, events: probe, live: null, sound: null,
                tuning: null, analytics: null, setOffline: null, redacted: null, showToast: null,
                debugLab: null, adLab: null, orderLab: null, summit: null, eventsLab: null,
                sessions: null, rail: null, createDuel: () => null, createStage: valid ? _ => null : null);
            Assert.Throws<System.ArgumentNullException>(() => Construct(false));
            Assert.AreEqual(0, probe.Attempts);
            for (var step = 1; step <= 5; step++)
            {
                probe.Attempts = 0;
                probe.FailAt = step;
                var error = Assert.Throws<System.InvalidOperationException>(() => Construct(true));
                Assert.AreEqual(step == 5 ? "snapshot" : "subscribe", error.Message);
                Assert.AreEqual(System.Math.Min(step, 4), probe.Attempts);
                Assert.AreEqual(0, probe.Active, "Leaked subscription at step " + step);
            }
        }

        [UnityTest]
        public IEnumerator LabFactoryFailure_RestoresMergeAndAllowsNavigation()
        {
            var calls = 0;
            using var install = VContainer.Unity.LifetimeScope.Enqueue(builder =>
                builder.Register<IRailLab>(_ =>
                {
                    calls++;
                    throw new System.InvalidOperationException("rail factory");
                }, Lifetime.Transient));
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var game = services.Resolve<OrbitMergeUseCase>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var merge = view.RenderedStatsText;
            Assert.AreEqual(0, calls);
            for (var i = 0; i < 2; i++)
            {
                game.SelectMode(Game.Core.BoardMode.Snake);
                var error = Assert.Throws<System.InvalidOperationException>(() => game.SelectMode(Game.Core.BoardMode.Rail));
                Assert.AreEqual("rail factory", error.Message);
                Assert.AreEqual(Game.Core.BoardMode.Merge, game.CurrentMode);
                Assert.AreEqual(merge, view.RenderedStatsText);
                Assert.AreEqual(0, game.AccessedLabCount);
            }
            Assert.AreEqual(1, calls, "Lazy caches factory failures");
            Assert.DoesNotThrow(game.Dispose);
        }

        private sealed class FailingSessionLab : ISessionLab
        {
            public string Stats => "test";
            public string Open() => "open";
            public string Tap(int index) => "tap";
            public void Dispose() => throw new System.InvalidOperationException("session cleanup");
        }

        [UnityTest]
        public IEnumerator LabCleanupFailure_StillReleasesHudSubscriptions()
        {
            var dots = new StartupProbe();
            using var install = VContainer.Unity.LifetimeScope.Enqueue(builder =>
            {
                builder.RegisterInstance<IRedDotService>(dots);
                builder.RegisterInstance<ISessionLab>(new FailingSessionLab());
            });
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var game = services.Resolve<OrbitMergeUseCase>();
            game.SelectMode(Game.Core.BoardMode.SessionLab);
            Assert.AreEqual(3, dots.Active);
            Assert.AreEqual("session cleanup", Assert.Throws<System.InvalidOperationException>(game.Dispose).Message);
            Assert.AreEqual(0, dots.Active);
            Assert.DoesNotThrow(game.Dispose);
        }
    }
}
