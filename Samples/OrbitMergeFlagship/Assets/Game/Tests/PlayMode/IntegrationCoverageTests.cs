using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Bootstrap;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Modules;
using HCGF.Network;
using HCGF.Runtime.Settings;
using HCGF.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed class IntegrationCoverageTests
    {
#if UNITY_EDITOR
        [Test]
        public void Profile_ReloadExternalAssets_OverrideAndFallback()
        {
            var folder = "Assets/ProfileTest_" + System.Guid.NewGuid().ToString("N");
            UnityEditor.AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            try
            {
                NetworkSettingsAsset Make(string key, int seconds)
                {
                    var asset = ScriptableObject.CreateInstance<NetworkSettingsAsset>();
                    asset.baseOriginUrl = "https://" + key + ".example.com";
                    asset.timeoutSeconds = seconds;
                    UnityEditor.AssetDatabase.CreateAsset(asset, folder + "/" + key + ".asset");
                    return asset;
                }

                var profile = ScriptableObject.CreateInstance<HcgfRuntimeProfileAsset>();
                var fallback = Make("default", 12);
                var wx = Make("wechat", 8);
                var priority = Make("preferred", 3);
                profile.Configure(new HcgfModuleSettingsAsset[] { null, fallback }, new[]
                {
                    new PlatformSettingsOverrideEntry { platforms = HcgfPlatforms.WeChatMiniGame, settings = priority, priority = 10 },
                    new PlatformSettingsOverrideEntry { platforms = HcgfPlatforms.WeChatMiniGame, settings = wx },
                    new PlatformSettingsOverrideEntry { platforms = HcgfPlatforms.DouyinMiniGame, settings = null },
                    new PlatformSettingsOverrideEntry { platforms = HcgfPlatforms.None, settings = wx }
                });
                var path = folder + "/Profile.asset";
                UnityEditor.AssetDatabase.CreateAsset(profile, path);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(profile);
                Resources.UnloadAsset(profile);
                Resources.UnloadAsset(priority);
                var reloaded = UnityEditor.AssetDatabase.LoadAssetAtPath<HcgfRuntimeProfileAsset>(path);
                var registry = reloaded.BuildRegistry();
                NetworkRuntimeSettings Resolve(HcgfPlatforms platform) =>
                    new RuntimeModuleInstallContext(platform, false, registry).GetSettingsOrDefault<NetworkRuntimeSettings>();
                Assert.AreEqual(3, Resolve(HcgfPlatforms.WeChatMiniGame).TimeoutSeconds);
                Assert.AreEqual("https://preferred.example.com", Resolve(HcgfPlatforms.WeChatMiniGame).BaseOriginUrl);
                Assert.AreEqual(12, Resolve(HcgfPlatforms.DouyinMiniGame).TimeoutSeconds);
                Assert.AreEqual(12, Resolve(HcgfPlatforms.Android).TimeoutSeconds);
            }
            finally { UnityEditor.AssetDatabase.DeleteAsset(folder); }
        }
#endif

        [UnityTest]
        public IEnumerator Bindings_Language_Badge_SafeArea_And_Debug() => UniTask.ToCoroutine(async () =>
        {
            await SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var scope = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var loc = scope.Resolve<HCGF.Contracts.Config.ILocalizationService>();
            var bus = scope.Resolve<HCGF.Contracts.Lifecycle.IEventBus>();
            var label = new GameObject("Label", typeof(RectTransform), typeof(UnityEngine.UI.Text), typeof(LocalizedTextView));
            var dot = new GameObject("Dot", typeof(RectTransform), typeof(RedDotBadgeView));
            var root = new GameObject("Area", typeof(RectTransform), typeof(SafeAreaFitter));
            var language = loc.CurrentLanguage;
            try
            {
                loc.SetLanguage("en");
                label.GetComponent<LocalizedTextView>().Bind(loc, bus, "ui_play");
                Assert.AreEqual("Play", label.GetComponent<UnityEngine.UI.Text>().text);
                loc.SetLanguage("zh-CN");
                Assert.AreEqual("开始游戏", label.GetComponent<UnityEngine.UI.Text>().text);
                var badge = dot.GetComponent<RedDotBadgeView>();
                var dots = new RedDotService();
                badge.Bind(dots, "Inbox");
                Assert.IsFalse(dot.activeSelf);
                dots.SetCount("Inbox", 2);
                Assert.IsTrue(dot.activeSelf);
                Assert.AreEqual(2, badge.CurrentCount);
                badge.Bind(dots, "Other");
                dots.SetCount("Inbox", 4);
                Assert.AreEqual(0, badge.CurrentCount);
                root.GetComponent<SafeAreaFitter>().Bind(null);
                var rect = root.GetComponent<RectTransform>();
                Assert.AreEqual(Mathf.Clamp01(Screen.safeArea.xMin / Screen.width), rect.anchorMin.x, 0.001f);
                Assert.AreEqual(Mathf.Clamp01(Screen.safeArea.yMax / Screen.height), rect.anchorMax.y, 0.001f);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                var commands = new HCGF.Debug.DebugCommandRegistry();
                root.AddComponent<HCGF.Debug.GMDebugOverlay>().Bind(commands);
                int hits = 0;
                using (commands.Register("Lab", "Test", () => hits++))
                {
                    await UniTask.NextFrame();
                    Assert.IsTrue(commands.TryInvoke("Lab", "Test"));
                }
                Assert.IsFalse(commands.TryInvoke("Lab", "Test"));
                Assert.AreEqual(1, hits);
#endif
            }
            finally
            {
                loc.SetLanguage(language);
                Object.Destroy(label);
                Object.Destroy(dot);
                Object.Destroy(root);
            }
        });

        public sealed class Panel : ViewBase { }
        private class Hud : WindowPresenterBase<Panel, int>
        {
            public override UILayer Layer => UILayer.Hud;
            public Panel Attached => View;
        }
        private sealed class Cover : Hud
        {
            public override UILayer Layer => UILayer.Main;
            public override bool Fullscreen => true;
        }
        private sealed class Popup : Hud
        {
            public override UILayer Layer => UILayer.Popup;
        }

        private sealed class PanelAssets : IAssetService
        {
            public GameObject Prefab;
            public int Released;
            public bool ContainsAddress(string address) => address == "panel";
            public UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class
                => UniTask.FromResult(new AssetLease<T>(address, Prefab as T, () => Released++));
            public UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default) => UniTask.CompletedTask;
            public UniTask UnloadUnusedAsync(CancellationToken ct = default) => UniTask.CompletedTask;
        }

        [UnityTest]
        public IEnumerator Composition_Transition_Cancellation_Culling_Attachment() => UniTask.ToCoroutine(async () =>
        {
            await SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var transition = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<IViewTransition>();
            Debug.Log("[Integration] Transition " + transition.GetType().FullName);
            var host = new GameObject("UI coverage", typeof(RectTransform), typeof(UIRoot));
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Panel));
            var previous = Time.timeScale;
            try
            {
                var group = panel.GetComponent<CanvasGroup>();
                Time.timeScale = 0;
                await transition.HideAsync(panel);
                Assert.AreEqual(0f, group.alpha, 0.001f);
                using (var cancel = new CancellationTokenSource())
                {
                    var show = transition.ShowAsync(panel, cancel.Token);
                    cancel.Cancel();
                    Assert.IsTrue(await show.SuppressCancellationThrow());
                }
                await transition.ShowAsync(panel);
                Assert.AreEqual(1f, group.alpha, 0.001f);
                Assert.AreEqual(1f, panel.transform.localScale.x, 0.001f);
                var assets = new PanelAssets { Prefab = panel };
                using (var ui = new UIService(assets, transition: transition))
                {
                    ui.BindUnityHost(host.GetComponent<UIRoot>());
                    ui.RegisterFactory(() => new Hud());
                    ui.RegisterFactory(() => new Cover());
                    ui.RegisterFactory(() => new Popup());
                    ui.RegisterDescriptor(new RegisteredWindowDescriptor(typeof(Hud), UILayer.Hud, false, false, true, "panel"));
                    var hud = await ui.OpenAsync<Hud>();
                    Assert.IsNotNull(hud.Attached);
                    Assert.AreNotSame(panel, hud.Attached.gameObject);
                    Assert.IsFalse(hud.TryAttachView(group));
                    var canvas = hud.Attached.GetComponent<Canvas>();
                    Assert.IsTrue(canvas.enabled);
                    var popup = await ui.OpenAsync<Popup>();
                    await ui.OpenAsync<Cover>();
                    Assert.IsTrue(hud.IsCulledByFullscreen);
                    Assert.IsFalse(canvas.enabled);
                    Assert.IsFalse(hud.Attached.GetComponent<CanvasGroup>().blocksRaycasts);
                    Assert.IsFalse(popup.IsCulledByFullscreen);
                    Assert.IsTrue(ui.Close<Cover>());
                    Assert.IsTrue(canvas.enabled);
                    Assert.IsFalse(hud.IsCulledByFullscreen);
                    Assert.IsTrue(ui.Close<Hud>());
                    Assert.IsFalse(ui.Close<Hud>());
                    Assert.AreEqual(1, assets.Released);
                }
            }
            finally
            {
                Time.timeScale = previous;
                Object.Destroy(panel);
                Object.Destroy(host);
            }
        });
    }
}
