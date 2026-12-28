using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Bootstrap;
using Game.Core.Configs.Generated;
using HCGF.Config;
using HCGF.Runtime.Assets;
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
        // Only the fixture depends on AssetDatabase. A player supplies its own address registrations.
        private static void RegisterText(LocalAssetService local, string address, string path)
        {
            local.RegisterLogicalAddress<TextAsset>(address, _ =>
            {
                var text = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (!text) throw new System.Collections.Generic.KeyNotFoundException(address);
                return UniTask.FromResult(text);
            });
        }

        private static ConfigService CreateItemConfig(IAssetService assets)
        {
            var loader = JsonConfigTableLoader<ItemConfigTable>.FromAssetService<TextAsset>(
                assets, "tables/items", asset => asset.text, json =>
                {
                    var table = ItemConfigTable.ParseJson(json);
                    // The generated reader tolerates missing fields. Reject unusable tables before publication.
                    if (!table.TryGet("coins", out var coins) || coins.MaxStack <= 0)
                        throw new System.FormatException("Missing or invalid coins row");
                    return table;
                });
            return new ConfigService(new[] { loader });
        }

        [UnityTest]
        public IEnumerator AssetTable_ReloadPreservesPublishedRows() => UniTask.ToCoroutine(async () =>
        {
            var local = new LocalAssetService();
            const string address = "tables/items";
            RegisterText(local, address, ItemConfigTable.DefaultAssetPath);
            var config = CreateItemConfig(local);
            await config.LoadAllAsync();
            var published = config.Get<ItemConfigTable>();
            Assert.IsTrue(published.TryGet("coins", out var row));
            Assert.AreEqual(999999, row.MaxStack);

            async UniTask CheckReleased()
            {
                Assert.IsEmpty(local.GetActiveLeaseDiagnostics());
                await local.UnloadUnusedAsync();
                Assert.AreEqual(0, local.CachedCount);
                Assert.IsTrue(config.IsLoaded);
                Assert.AreSame(published, config.Get<ItemConfigTable>());
            }

            await CheckReleased();
            RegisterText(local, address, "Assets/Game/Configs/Tables/Missing.json");
            try { await config.LoadAllAsync(); Assert.Fail("Missing asset accepted"); }
            catch (System.Collections.Generic.KeyNotFoundException) { }
            await CheckReleased();

            local.RegisterLogicalAddress<TextAsset>(address, _ => UniTask.FromResult(new TextAsset("not-json")),
                asset => Object.Destroy(asset));
            try { await config.LoadAllAsync(); Assert.Fail("Invalid table accepted"); }
            catch (System.FormatException) { }
            await CheckReleased();

            RegisterText(local, address, ItemConfigTable.DefaultAssetPath);
            Assert.IsTrue(await config.LoadAllAsync(new CancellationToken(true)).SuppressCancellationThrow());
            await CheckReleased();
            await config.LoadAllAsync();
            Assert.AreNotSame(published, config.Get<ItemConfigTable>());
            Assert.IsTrue(config.Get<ItemConfigTable>().TryGet("coins", out _));
            Assert.IsEmpty(local.GetActiveLeaseDiagnostics());
            await local.UnloadUnusedAsync();
        });

        private static UniTask<bool> LoadLanguage(LocalizationService language, IAssetService assets,
            string code, string address, CancellationToken ct = default)
        {
            return LocalizationJsonLoader.LoadFromAssetAsync<TextAsset>(language, assets, code, address,
                asset => string.IsNullOrWhiteSpace(asset.text)
                    ? throw new System.FormatException("Empty translation asset") : asset.text, ct);
        }

        [UnityTest]
        public IEnumerator AssetLanguage_SwitchRefreshAndRelease() => UniTask.ToCoroutine(async () =>
        {
            var local = new LocalAssetService();
            RegisterText(local, "lang/en", "Assets/Game/Configs/Localization/en.json");
            RegisterText(local, "lang/zh", "Assets/Game/Configs/Localization/zh-CN.json");
            local.RegisterLogicalAddress<TextAsset>("lang/null", _ => UniTask.FromResult<TextAsset>(null));
            local.RegisterLogicalAddress<TextAsset>("lang/empty", _ => UniTask.FromResult(new TextAsset(" ")),
                asset => Object.Destroy(asset));
            var bus = new HCGF.Runtime.Events.StructEventBus();
            var language = new LocalizationService(bus);
            var host = new GameObject("Language example", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            try
            {
                var label = host.GetComponent<UnityEngine.UI.Text>();
                void Refresh() => label.text = language.Get("item_coins");
                using var subscription = bus.Subscribe<HCGF.Contracts.Lifecycle.LanguageChangedEvent>(_ => Refresh());
                Assert.IsTrue(await LoadLanguage(language, local, "en", "lang/en"));
                Refresh();
                Assert.AreEqual("Coins", label.text);
                Assert.IsTrue(await LoadLanguage(language, local, "zh-CN", "lang/zh"));
                language.SetLanguage("zh-CN");
                Assert.AreEqual("金币", label.text);
                Assert.IsEmpty(local.GetActiveLeaseDiagnostics());
                await local.UnloadUnusedAsync();
                Assert.IsFalse(await LoadLanguage(language, local, "zh-CN", "lang/missing"));
                try { await LoadLanguage(language, local, "zh-CN", "lang/null"); Assert.Fail("Null asset accepted"); }
                catch (System.InvalidOperationException ex) { StringAssert.Contains("lang/null", ex.Message); }
                try { await LoadLanguage(language, local, "zh-CN", "lang/empty"); Assert.Fail("Blank language accepted"); }
                catch (System.FormatException) { }
                var cancelled = await LoadLanguage(language, local, "zh-CN", "lang/en",
                    new CancellationToken(true)).SuppressCancellationThrow();
                Assert.IsTrue(cancelled.IsCanceled);
                Assert.AreEqual("金币", language.Get("item_coins"));
                Assert.IsEmpty(local.GetActiveLeaseDiagnostics());
                await local.UnloadUnusedAsync();
                Assert.AreEqual(0, local.CachedCount);
                language.SetLanguage("en");
                Assert.AreEqual("Coins", label.text);
            }
            finally { Object.Destroy(host); }
        });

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
