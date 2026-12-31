using System.Collections.Generic;
using System.IO;
using HCGF.Audio;
using HCGF.Contracts.Debug;
using HCGF.Runtime.DI;
using VContainer;
using HCGF.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Network;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Pooling;
using HCGF.Runtime.Settings;
using HCGF.Studio.Editor;
using HCGF.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.Framework.Tests
{
    public sealed class UnityEngineEditModeTests
    {
        private sealed class SampleView : ViewBase { }

        [Test]
        public void Debug_LiveBridgeBelongsToLastResolvedContainer()
        {
            IObjectResolver Build()
            {
                var builder = new ContainerBuilder();
                HCGF.Generated.Manifests._HCGF_Debug.__HcgfAssemblyManifest.InstallModule_hcgf_debug(
                    new VContainerRegistrar(builder), new RuntimeModuleInstallContext(HcgfPlatforms.Editor, true));
                return builder.Build();
            }

            var apply = HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot;
            var read = HcgfLiveDiagnosticsBridge.ReadFaultSnapshot;
            var clear = HcgfLiveDiagnosticsBridge.ClearFaults;
            try
            {
                using var a = Build();
                var first = a.Resolve<ISimulationFaultSource>();
                Assert.AreSame(first, HcgfLiveDiagnosticsBridge.ReadFaultSnapshot.Target);
                using (var b = Build())
                {
                    var second = b.Resolve<ISimulationFaultSource>();
                    Assert.AreNotSame(first, second);
                    a.Dispose();
                    using (Build()) { } // An unresolved scope must not steal or detach B.
                    Assert.AreSame(second, HcgfLiveDiagnosticsBridge.ReadFaultSnapshot.Target);
                    Assert.AreSame(second, HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot.Target);
                    Assert.AreSame(second, HcgfLiveDiagnosticsBridge.ClearFaults.Target);
                }
                Assert.IsNull(HcgfLiveDiagnosticsBridge.ReadFaultSnapshot);
                Assert.IsNull(HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot);
                Assert.IsNull(HcgfLiveDiagnosticsBridge.ClearFaults);
            }
            finally
            {
                HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot = apply;
                HcgfLiveDiagnosticsBridge.ReadFaultSnapshot = read;
                HcgfLiveDiagnosticsBridge.ClearFaults = clear;
            }
        }

        [Test]
        public void CloudSave_AuthorityHeaderStaysOnTrustedOrigin()
        {
            var origin = new System.Uri("https://game.example");
            const string key = "x-server-authority-token";
            var proof = new Dictionary<string, string> { [key] = "fixture" };
            var same = HttpSecurityPolicy.BuildSafeHeaderSnapshot(origin, "https://game.example/v1/save", null, proof);
            Assert.AreEqual("fixture", same["X-Server-Authority-Token"]);
            const string other = "https://cdn.example/data";
            Assert.IsFalse(HttpSecurityPolicy.BuildSafeHeaderSnapshot(origin, other, proof, null).ContainsKey(key));
            Assert.Throws<System.InvalidOperationException>(() =>
                HttpSecurityPolicy.BuildSafeHeaderSnapshot(origin, other, null, proof));
        }

        [Test]
        public void ViewBase_TogglesCanvasAndCanvasGroupWithoutDeactivatingGameObject()
        {
            var go = new GameObject("TestView");
            try
            {
                var view = go.AddComponent<SampleView>();
                var canvas = go.GetComponent<Canvas>();
                var group = go.GetComponent<CanvasGroup>();

                view.SetVisible(false);
                Assert.IsTrue(go.activeSelf, "ViewBase must keep GameObject active to avoid uGUI layout rebuild spikes.");
                Assert.IsFalse(canvas.enabled);
                Assert.AreEqual(0f, group.alpha);
                Assert.IsFalse(group.blocksRaycasts);

                view.SetVisible(true);
                Assert.IsTrue(canvas.enabled);
                Assert.AreEqual(1f, group.alpha);
                Assert.IsTrue(group.blocksRaycasts);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UIRoot_InputBlocker_And_LocalizedTextView_WorkInRealUnityScene()
        {
            var rootGo = new GameObject("TestUIRoot");
            var blockerGo = new GameObject("TestBlocker", typeof(CanvasGroup));
            var textGo = new GameObject("TestLocText", typeof(Text));
            try
            {
                var uiRoot = rootGo.AddComponent<UIRoot>();
                var hud = uiRoot.GetLayerRoot(UILayer.Hud);
                var popup = uiRoot.GetLayerRoot(UILayer.Popup);
                Assert.Greater(popup.GetComponent<Canvas>().sortingOrder, hud.GetComponent<Canvas>().sortingOrder);

                var blocker = blockerGo.AddComponent<InputBlocker>();
                var cg = blockerGo.GetComponent<CanvasGroup>();
                blocker.Acquire();
                blocker.Acquire();
                Assert.IsTrue(cg.blocksRaycasts);
                blocker.Release();
                Assert.IsTrue(cg.blocksRaycasts, "Ref-counted InputBlocker must stay locked until last release.");
                blocker.Release();
                Assert.IsFalse(cg.blocksRaycasts);

                var bus = new StructEventBus();
                var loc = new LocalizationService(bus);
                loc.RegisterLanguageTable("en", new Dictionary<string, string> { { "play", "Play" } });
                loc.RegisterLanguageTable("zh-CN", new Dictionary<string, string> { { "play", "开始" } });

                var locView = textGo.AddComponent<LocalizedTextView>();
                locView.Bind(loc, bus, "play");
                Assert.AreEqual("Play", textGo.GetComponent<Text>().text);

                loc.SetLanguage("zh-CN");
                Assert.AreEqual("开始", textGo.GetComponent<Text>().text);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(blockerGo);
                Object.DestroyImmediate(textGo);
            }
        }

        [Test]
        public void AudioService_DualFlagSuspension_WorksInUnityRuntime()
        {
            var bus = new StructEventBus();
            using var audio = new AudioService(new AudioPrefsModel(), eventBus: bus);
            audio.PlayMusicAsync("bgm/title").GetAwaiter().GetResult();
            Assert.IsTrue(audio.IsMusicActive);

            bus.Publish(new HCGF.Contracts.Lifecycle.AppPauseEvent(true));
            bus.Publish(new HCGF.Contracts.Lifecycle.AudioInterruptEvent(true));
            Assert.IsFalse(audio.IsMusicActive);
            bus.Publish(new HCGF.Contracts.Lifecycle.AudioInterruptEvent(false));
            Assert.IsFalse(audio.IsMusicActive, "Must not falsely resume BGM while still paused.");
            bus.Publish(new HCGF.Contracts.Lifecycle.AppPauseEvent(false));
            Assert.IsTrue(audio.IsMusicActive);
            Assert.IsTrue(audio.HasUnityAudioHost, "AudioService should manage a real Unity AudioSource host.");
            Assert.IsFalse(audio.IsUnityBgmMuted, "Unity BGM AudioSource should unmute when both flags clear.");
        }

        [Test]
        public void AudioService_LazySfx_AllocatesOnlyForLoadedClips()
        {
            var clip = AudioClip.Create("Tap", 441, 1, 44100, false);
            try
            {
                var assets = new LocalAssetService();
                assets.RegisterLogicalAddress("sfx/tap", _ => Cysharp.Threading.Tasks.UniTask.FromResult(clip));
                using var audio = new AudioService(new AudioPrefsModel(), assets: assets);
                audio.PlaySfx("sfx/missing");
                Assert.AreEqual(0, audio.UnitySfxPoolCount);
                Assert.AreEqual(0, audio.SfxPlayedCount);

                audio.PlaySfx("sfx/tap");
                Assert.AreEqual(1, audio.CachedSfxCount);
                Assert.AreEqual(1, audio.SfxPlayedCount);
                Assert.GreaterOrEqual(audio.UnitySfxPoolCount, 1, "AudioService should lazily allocate a Unity SFX AudioSource.");
            }
            finally
            {
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void GameObjectPool_PrewarmAsync_And_AssetReleaseOnDestroy_WorkInUnityRuntime()
        {
            var prefab = new GameObject("PoolPrefab");
            var root = new GameObject("PoolRoot");
            var host = new GameObject("LeaseHost");
            try
            {
                using var pool = new GameObjectPool(prefab, maxIdle: 8, inactiveRoot: root.transform);
                var yields = 0;
                var prewarmed = pool.PrewarmAsync(
                    4,
                    frameBudgetMs: 0.0001,
                    yieldStep: _ => { yields++; return Cysharp.Threading.Tasks.UniTask.CompletedTask; }).GetAwaiter().GetResult();
                Assert.AreEqual(4, prewarmed);
                Assert.AreEqual(4, pool.IdleCount);
                Assert.GreaterOrEqual(yields, 1, "PrewarmAsync must yield when frame budget is exceeded.");

                var h = pool.Rent(Vector3.zero, Quaternion.identity);
                Assert.AreEqual(1, pool.ActiveCount);
                Assert.AreEqual(3, pool.IdleCount);
                Assert.IsTrue(pool.Return(in h));
                Assert.AreEqual(4, pool.IdleCount);

                // AssetReleaseOnDestroy automatically disposes attached lease when GameObject is destroyed
                var assets = new LocalAssetService();
                assets.RegisterLogicalAddress("prefabs/coin", _ => Cysharp.Threading.Tasks.UniTask.FromResult<object>(new object()));
                var lease = assets.LoadAsync<object>("prefabs/coin", "CoinWidget").GetAwaiter().GetResult();
                Assert.AreEqual(1, assets.GetActiveLeaseDiagnostics().Count);

                AssetReleaseOnDestroy.Bind(host, lease);
                Object.DestroyImmediate(host);
                host = null;
                Assert.AreEqual(0, assets.GetActiveLeaseDiagnostics().Count, "Destroying GameObject must release bound AssetLease.");
            }
            finally
            {
                if (host != null) Object.DestroyImmediate(host);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(prefab);
            }
        }

        private sealed class FakeBackUIService : IUIService
        {
            public bool BackHandledResult;
            public int BackCalls;
            public int OpenCount => 0;
            public Cysharp.Threading.Tasks.UniTask<TPresenter> OpenAsync<TPresenter>(System.Threading.CancellationToken ct = default) where TPresenter : class, IWindowPresenter => throw new System.NotImplementedException();
            public Cysharp.Threading.Tasks.UniTask<TPresenter> OpenAsync<TPresenter, TArgs>(TArgs args, System.Threading.CancellationToken ct = default) where TPresenter : class, IWindowPresenter => throw new System.NotImplementedException();
            public bool Close<TPresenter>() where TPresenter : class, IWindowPresenter => false;
            public bool HandleBackPressed() { BackCalls++; return BackHandledResult; }
        }

        [Test]
        public void RedDotBadgeView_And_UIBackButtonHandler_WorkInUnityRuntime()
        {
            var hostGo = new GameObject("RedDotHost");
            var dotGo = new GameObject("RedDotVisual");
            var labelGo = new GameObject("RedDotLabel", typeof(Text));
            var backGo = new GameObject("BackHandler");
            try
            {
                var redDots = new RedDotService();
                var badge = hostGo.AddComponent<RedDotBadgeView>();
                var label = labelGo.GetComponent<Text>();
                badge.Configure(dotGo, countText: label, maxDisplayCount: 99, showCountText: true);
                badge.Bind(redDots, "home");

                Assert.IsFalse(dotGo.activeSelf);
                Assert.AreEqual(string.Empty, label.text);

                redDots.SetCount("home/shop/daily", 5);
                Assert.IsTrue(dotGo.activeSelf);
                Assert.AreEqual("5", label.text);

                redDots.SetCount("home/mail", 120);
                Assert.AreEqual("99+", label.text);

                redDots.SetCount("home/shop/daily", 0);
                redDots.SetCount("home/mail", 0);
                Assert.IsFalse(dotGo.activeSelf);

                var fakeUi = new FakeBackUIService { BackHandledResult = true };
                var fallbackCount = 0;
                var backHandler = backGo.AddComponent<UIBackButtonHandler>();
                backHandler.Bind(fakeUi, () => fallbackCount++);

                Assert.IsTrue(backHandler.DispatchBack());
                Assert.AreEqual(1, fakeUi.BackCalls);
                Assert.AreEqual(0, fallbackCount);

                fakeUi.BackHandledResult = false;
                Assert.IsFalse(backHandler.DispatchBack());
                Assert.AreEqual(1, fallbackCount);
            }
            finally
            {
                Object.DestroyImmediate(backGo);
                Object.DestroyImmediate(labelGo);
                Object.DestroyImmediate(dotGo);
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void ApplicationLifecycleBridge_And_PrefabPoolRegistry_WorkInUnityRuntime()
        {
            var bridgeGo = new GameObject("LifecycleBridge");
            var prefabA = new GameObject("PrefabA");
            var prefabB = new GameObject("PrefabB");
            var rootGo = new GameObject("PoolRegistryRoot");
            try
            {
                var bus = new StructEventBus();
                var shutdown = new ShutdownCoordinator();
                var pauseStates = new List<bool>();
                var quitEvents = 0;
                var shutdownRan = false;

                using var pSub = bus.Subscribe<AppPauseEvent>(e => pauseStates.Add(e.IsPaused));
                using var qSub = bus.Subscribe<AppQuitEvent>(_ => quitEvents++);
                shutdown.Register(10, "flush", _ => { shutdownRan = true; return Cysharp.Threading.Tasks.UniTask.CompletedTask; });

                var bridge = bridgeGo.AddComponent<ApplicationLifecycleBridge>();
                bridge.Bind(bus, shutdown);

                bridge.TriggerPause(true);
                bridge.TriggerPause(true); // deduplicated
                bridge.TriggerPause(false);
                Assert.AreEqual(2, pauseStates.Count);
                Assert.IsTrue(pauseStates[0]);
                Assert.IsFalse(pauseStates[1]);

                bus.Publish(new PlatformVisibilityEvent(true));
                bus.Publish(new PlatformVisibilityEvent(true));
                bridge.TriggerPause(true);
                bridge.TriggerPause(false);
                Assert.IsTrue(bridge.IsPaused);
                bus.Publish(new PlatformVisibilityEvent(false));
                Assert.IsFalse(bridge.IsPaused);
                bridge.TriggerPause(true);
                bus.Publish(new PlatformVisibilityEvent(true));
                bus.Publish(new PlatformVisibilityEvent(false));
                Assert.IsTrue(bridge.IsPaused);
                bridge.TriggerPause(false);
                CollectionAssert.AreEqual(new[] { true, false, true, false, true, false }, pauseStates);
                var replacement = new StructEventBus();
                bridge.Bind(replacement);
                bus.Publish(new PlatformVisibilityEvent(true));
                Assert.IsFalse(bridge.IsPaused);
                bridge.Bind(bus, shutdown);

                bridge.TriggerQuit();
                bridge.TriggerQuit(); // idempotent
                Assert.AreEqual(1, quitEvents);
                Assert.IsTrue(shutdownRan);

                using var registry = new PrefabPoolRegistry(defaultMaxIdle: 8, inactiveRoot: rootGo.transform);
                var preA = registry.PrewarmAsync(prefabA, 2).GetAwaiter().GetResult();
                var preB = registry.PrewarmAsync(prefabB, 3).GetAwaiter().GetResult();
                Assert.AreEqual(2, preA);
                Assert.AreEqual(3, preB);
                Assert.AreEqual(2, registry.PoolCount);

                var hA = registry.Rent(prefabA, Vector3.one, Quaternion.identity);
                var hB = registry.Rent(prefabB, Vector3.zero, Quaternion.identity);
                Assert.IsTrue(registry.Return(prefabA, in hA));
                Assert.IsTrue(registry.Return(prefabB, in hB));

                registry.TrimMemoryAsync(2, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                Assert.AreEqual(0, registry.GetOrCreatePool(prefabA).IdleCount);
                Assert.AreEqual(0, registry.GetOrCreatePool(prefabB).IdleCount);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(prefabB);
                Object.DestroyImmediate(prefabA);
                Object.DestroyImmediate(bridgeGo);
            }
        }

        [Test]
        public void WebGL_ResourcesBudget_CombinesRuntimeFoldersAndRecovers()
        {
            var root = Path.Combine(Path.GetTempPath(), "hcgf_budget_" + System.Guid.NewGuid().ToString("N"));
            const int limit = 4 * 1024 * 1024;
            void Write(string relative, int size)
            {
                var path = Path.Combine(root, "Assets", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var stream = File.Create(path);
                stream.SetLength(size);
            }

            BuildPreflightResult Check(BuildTarget target) =>
                HcgfBuildPreprocessor.ValidateBuild(root, target, releaseMode: true);
            int BudgetErrors(BuildPreflightResult result) =>
                result.Errors.FindAll(e => e.StartsWith("[MiniGameAssets]")).Count;

            try
            {
                Write("Resources/base.bytes", 1);
                Write("Game/Resources/Art/title.OTF", limit - 1);
                Write("Game/Resources/Art/title.OTF.meta", 1);
                Write("Editor/Resources/tool.bytes", limit);
                Write("Game/Resources/Editor/tool.ttf", limit);
                Write("Game/ResourcesBackup/ignored.bytes", limit);
                var atLimit = Check(BuildTarget.WebGL);
                Assert.AreEqual(0, BudgetErrors(atLimit));
                Write("TextMesh Pro/Resources/extra.bytes", 1);
                Assert.AreEqual(1, BudgetErrors(Check(BuildTarget.WebGL)), "Nested Resources bypassed the 4 MiB limit");
                Assert.AreEqual(1, atLimit.Warnings.FindAll(w => w.StartsWith("[MiniGameAssets]")).Count);
                Assert.AreEqual(0, BudgetErrors(Check(BuildTarget.Android)));
                Write("TextMesh Pro/Resources/extra.bytes", 0);
                Assert.AreEqual(0, BudgetErrors(Check(BuildTarget.WebGL)));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public void BuildProcessors_ValidateBuild_And_IosInfoPlistPatch_WorkCleanly()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var preflight = HcgfBuildPreprocessor.ValidateBuild(projectRoot, BuildTarget.WebGL, releaseMode: true);
            Assert.IsTrue(preflight.Passed, $"Release WebGL preflight failed: {string.Join("; ", preflight.Errors)}");

            var tmpPlist = Path.Combine(Path.GetTempPath(), $"hcgf_test_info_{System.Guid.NewGuid():N}.plist");
            try
            {
                File.WriteAllText(tmpPlist,
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                    "<plist version=\"1.0\">\n" +
                    "<dict>\n" +
                    "  <key>CFBundleName</key>\n" +
                    "  <string>TestGame</string>\n" +
                    "</dict>\n" +
                    "</plist>\n");

                var ids = new[] { "cstr6suwn9.skadnetwork", "4fzdc2evr5.skadnetwork" };
                Assert.IsTrue(IosPackageBuildProcessor.ApplyInfoPlistPatch(tmpPlist, "Custom ATT", ids));
                // Idempotent second run makes no duplicate changes
                Assert.IsFalse(IosPackageBuildProcessor.ApplyInfoPlistPatch(tmpPlist, "Custom ATT", ids));

                var content = File.ReadAllText(tmpPlist);
                StringAssert.Contains("NSUserTrackingUsageDescription", content);
                StringAssert.Contains("Custom ATT", content);
                StringAssert.Contains("cstr6suwn9.skadnetwork", content);
                StringAssert.Contains("4fzdc2evr5.skadnetwork", content);
            }
            finally
            {
                if (File.Exists(tmpPlist)) File.Delete(tmpPlist);
            }
        }

        [Test]
        public void RuntimeProfileAsset_DecentralizedSettings_And_PlatformOverrides_WorkInUnityRuntime()
        {
            var profile = ScriptableObject.CreateInstance<HcgfRuntimeProfileAsset>();
            var appBase = ScriptableObject.CreateInstance<AppRuntimeSettingsAsset>();
            var netBase = ScriptableObject.CreateInstance<NetworkSettingsAsset>();
            var netWx = ScriptableObject.CreateInstance<NetworkSettingsAsset>();
            var uiBase = ScriptableObject.CreateInstance<UISettingsAsset>();
            var uiRootGo = new GameObject("SettingsUIRoot");
            try
            {
                appBase.gameId = "com.studio.orbitmerge";
                appBase.targetFrameRate = 60;
                appBase.keepScreenOn = true;

                netBase.baseOriginUrl = "https://api.example.com";
                netBase.timeoutSeconds = 12;
                netBase.maxGetRetries = 3;

                netWx.baseOriginUrl = "https://wx-api.example.com";
                netWx.timeoutSeconds = 8;
                netWx.maxGetRetries = 1;

                uiBase.referenceResolution = new Vector2(750f, 1334f);
                uiBase.matchWidthOrHeight = 0.5f;

                profile.Configure(
                    baseSettings: new HcgfModuleSettingsAsset[] { appBase, netBase, uiBase },
                    platformOverrides: new[]
                    {
                        new PlatformSettingsOverrideEntry
                        {
                            platforms = HcgfPlatforms.WeChatMiniGame,
                            priority = 0,
                            settings = netWx
                        }
                    });

                var registry = profile.BuildRegistry();

                var androidCtx = new RuntimeModuleInstallContext(HcgfPlatforms.Android, false, registry);
                Assert.AreEqual("com.studio.orbitmerge", androidCtx.GetSettingsOrDefault<AppRuntimeSettings>().GameId);
                Assert.AreEqual("https://api.example.com", androidCtx.GetSettingsOrDefault<NetworkRuntimeSettings>().BaseOriginUrl);
                Assert.AreEqual(12, androidCtx.GetSettingsOrDefault<NetworkRuntimeSettings>().TimeoutSeconds);

                var wxCtx = new RuntimeModuleInstallContext(HcgfPlatforms.WeChatMiniGame, false, registry);
                Assert.AreEqual("https://wx-api.example.com", wxCtx.GetSettingsOrDefault<NetworkRuntimeSettings>().BaseOriginUrl);
                Assert.AreEqual(8, wxCtx.GetSettingsOrDefault<NetworkRuntimeSettings>().TimeoutSeconds);

                var uiRoot = uiRootGo.AddComponent<UIRoot>();
                uiRoot.ApplySettings(androidCtx.GetSettingsOrDefault<UIRuntimeSettings>());
                var scaler = uiRootGo.GetComponent<CanvasScaler>();
                Assert.IsNotNull(scaler);
                Assert.AreEqual(new Vector2(750f, 1334f), scaler.referenceResolution);
                Assert.AreEqual(0.5f, scaler.matchWidthOrHeight, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(uiRootGo);
                Object.DestroyImmediate(uiBase);
                Object.DestroyImmediate(netWx);
                Object.DestroyImmediate(netBase);
                Object.DestroyImmediate(appBase);
                Object.DestroyImmediate(profile);
            }
        }
    }
}
