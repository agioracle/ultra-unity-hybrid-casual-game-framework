using System.Collections.Generic;
using HCGF.Audio;
using HCGF.Config;
using HCGF.Contracts.Modules;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Events;
using HCGF.Runtime.Pooling;
using HCGF.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.Framework.Tests
{
    public sealed class M3UnityEngineEditModeTests
    {
        private sealed class SampleView : ViewBase { }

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

            audio.PlaySfx("sfx/tap");
            Assert.GreaterOrEqual(audio.UnitySfxPoolCount, 1, "AudioService should lazily allocate a Unity SFX AudioSource.");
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
    }
}
