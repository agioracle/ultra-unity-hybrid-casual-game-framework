using System.Collections;
using System.Collections.Generic;
using Game.Bootstrap;
using Game.Features.TapForge;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VContainer;
using VContainer.Unity;

namespace Starter.Tests.PlayMode
{
    public sealed class PrototypePlayTests
    {
        [UnityTest]
        public IEnumerator GameScopeOpensPlayableTapForge()
        {
            var store = new InMemoryBucketStore();
            using var install = LifetimeScope.Enqueue(builder =>
                builder.Register<ISaveBucketStore>(_ => store, Lifetime.Transient));
            var host = new GameObject("Prototype");
            var existingBridge = Object.FindObjectOfType<ApplicationLifecycleBridge>();
            var fps = Application.targetFrameRate;
            var sleepTimeout = Screen.sleepTimeout;
            try
            {
                var scope = host.AddComponent<GameScope>();
                Assert.AreSame(store, scope.Container.Resolve<ISaveBucketStore>());
                var boot = scope.Container.Resolve<HcgfBootCoordinator>();
                var deadline = Time.realtimeSinceStartup + 10f;
                while (!boot.FirstInteractiveReached && Time.realtimeSinceStartup < deadline)
                    yield return null;

                Assert.IsTrue(boot.FirstInteractiveReached, "GameScope did not finish opening TapForge.");
                Assert.AreEqual(1, scope.Container.Resolve<IUI>().OpenCount);
                var view = host.GetComponentInChildren<TapForgeView>();
                Assert.IsNotNull(view);
                Assert.IsNotNull(view.GetComponentInParent<UIRoot>());
                Assert.IsTrue(view.GetComponent<Canvas>().enabled);
                Assert.AreEqual(1f, view.GetComponent<CanvasGroup>().alpha, 0.01f);
                Assert.IsNotNull(EventSystem.current);
                Assert.IsNotNull(EventSystem.current.currentInputModule);

                var header = view.transform.Find("Header").GetComponent<Text>();
                var status = view.transform.Find("Status").GetComponent<Text>();
                Assert.AreEqual("Stage 1 | Coins 0 | Forge Lv.0", header.text);
                Assert.AreEqual("Ready to forge", status.text);
                Click(view.ClearStageButton);
                Assert.AreEqual("Stage 2 | Coins 20 | Forge Lv.0", header.text);
                Assert.AreEqual("Stage cleared!", status.text);
                Click(view.DailyBonusButton);
                Assert.IsFalse(view.DailyBonusButton.IsInteractable());
                Click(view.UpgradeButton);
                Assert.AreEqual("Stage 2 | Coins 45 | Forge Lv.1", header.text);
                Assert.AreEqual("Forge upgraded!", status.text);
            }
            finally
            {
                Object.Destroy(host);
                var bridge = Object.FindObjectOfType<ApplicationLifecycleBridge>();
                if (bridge != null && existingBridge == null) Object.Destroy(bridge.gameObject);
                Application.targetFrameRate = fps;
                Screen.sleepTimeout = sleepTimeout;
            }
            yield return null;
        }

        private static void Click(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), button.name);
            var rect = (RectTransform)button.transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            Assert.IsTrue(new Rect(0, 0, Screen.width, Screen.height).Contains(point), button.name);
            var pointer = new PointerEventData(EventSystem.current) { position = point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, button.name);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreEqual(button.gameObject, target, button.name);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }
    }
}
