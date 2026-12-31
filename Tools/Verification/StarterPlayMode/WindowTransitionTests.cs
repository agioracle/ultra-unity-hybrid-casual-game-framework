using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.TapForge;
using HCGF.Contracts.Modules;
using HCGF.Runtime.Assets;
using HCGF.UI;
using NUnit.Framework;
using UnityEngine;

namespace Starter.Tests.PlayMode
{
    public sealed class WindowTransitionTests
    {
        private sealed class Window : WindowPresenter<TapForgeView>
        {
            public TapForgeView BoundView => View;
        }

        private sealed class PausedHide : IViewTransition
        {
            public readonly UniTaskCompletionSource Finish = new UniTaskCompletionSource();
            public UniTask ShowAsync(GameObject window, CancellationToken ct) => UniTask.CompletedTask;
            public UniTask HideAsync(GameObject window, CancellationToken ct) => Finish.Task;
        }

        [Test]
        public void FactoryViewSkipsPrefabLoad()
        {
            var root = new GameObject("Root", typeof(Canvas), typeof(UIRoot));
            var sceneView = new GameObject("SceneView", typeof(RectTransform), typeof(TapForgeView));
            sceneView.transform.SetParent(root.transform, false);
            try
            {
                var assets = new LocalAssetService();
                var loads = 0;
                assets.RegisterLogicalAddress("ui/test", _ =>
                {
                    loads++;
                    return UniTask.FromResult(sceneView);
                });
                using var ui = new UIService(assets);
                ui.BindUnityHost(root.GetComponent<UIRoot>());
                ui.RegisterDescriptor(new RegisteredWindowDescriptor(typeof(Window), UILayer.Popup, true, false, true, "ui/test"));
                var view = sceneView.GetComponent<TapForgeView>();
                var window = new Window();
                window.AttachView(view);
                ui.RegisterFactory(() => window);
                var opening = ui.OpenAsync<Window>();
                Assert.AreEqual(UniTaskStatus.Succeeded, opening.Status);
                Assert.AreSame(view, opening.GetAwaiter().GetResult().BoundView);
                Assert.AreEqual(0, loads);
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        [Test]
        public void ReopenWaitsForHideCompletion()
        {
            var root = new GameObject("Root", typeof(Canvas), typeof(UIRoot));
            var prefab = new GameObject("Template", typeof(RectTransform), typeof(TapForgeView));
            var transition = new PausedHide();
            try
            {
                var assets = new LocalAssetService();
                assets.RegisterLogicalAddress("ui/test", _ => UniTask.FromResult(prefab));
                using var ui = new UIService(assets, transition: transition);
                ui.BindUnityHost(root.GetComponent<UIRoot>());
                ui.RegisterDescriptor(new RegisteredWindowDescriptor(typeof(Window), UILayer.Popup, true, false, true, "ui/test"));
                ui.RegisterFactory(() => new Window());
                var window = ui.OpenAsync<Window>().GetAwaiter().GetResult();
                var closing = ui.CloseAsync<Window>();
                Assert.AreEqual(UniTaskStatus.Pending, closing.Status);
                Assert.Throws<InvalidOperationException>(() => ui.OpenAsync<Window>().GetAwaiter().GetResult());
                Assert.IsFalse(ui.CloseAsync<Window>().GetAwaiter().GetResult());
                transition.Finish.TrySetResult();
                Assert.IsTrue(closing.GetAwaiter().GetResult());
                Assert.IsFalse(window.IsOpen);
                Assert.AreSame(window, ui.OpenAsync<Window>().GetAwaiter().GetResult());
                Assert.IsTrue(window.IsOpen);
                Assert.AreEqual(1, ui.OpenCount);
            }
            finally
            {
                transition.Finish.TrySetResult();
                UnityEngine.Object.Destroy(prefab);
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
