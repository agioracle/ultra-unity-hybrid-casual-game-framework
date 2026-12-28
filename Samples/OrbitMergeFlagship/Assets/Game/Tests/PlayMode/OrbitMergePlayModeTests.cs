using System.IO;
using HCGF.Contracts.Save;
using HCGF.Contracts.CloudSave;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Online.CloudSave;
using HCGF.Runtime.Save;
using VContainer.Unity;
using Game.Bootstrap;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;

namespace Game.Tests.PlayMode
{
    // One NUnit fixture across the topic files. Keep setup, teardown and input routing here.
    public sealed partial class OrbitMergePlayModeTests
    {
        private string _saveDir;
        private System.IDisposable _override;

        // Resolve the topmost hit so hidden, off-screen or obstructed controls fail the test.
        private static void Click(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), button.name);
            var rect = (RectTransform)button.transform;
            var center = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            Assert.IsTrue(new Rect(0, 0, Screen.width, Screen.height).Contains(center),
                $"{button.name} off screen at {center} in {Screen.width}x{Screen.height}");
            var pointer = new PointerEventData(EventSystem.current) { position = center };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, button.name);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreEqual(button.gameObject, target, button.name);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }

        [SetUp]
        public void IsolateSaveDirectory()
        {
            _saveDir = Path.Combine(Application.temporaryCachePath, "orbit-" + System.Guid.NewGuid().ToString("N"));
            InstallDevice(_saveDir);
        }

        private void InstallDevice(string path, bool useTestServer = true, ISaveBucketStore device = null)
        {
            var store = device ?? new FileBucketStore(path);
            _override = LifetimeScope.Enqueue(builder =>
            {
                builder.Register<ISaveBucketStore>(_ => store, Lifetime.Transient);
                if (!useTestServer) return;
                var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
                if (!ushort.TryParse(port, out var number) || number == 0) return;
                var session = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                builder.RegisterInstance<ICloudSaveTransport>(new HttpCloudSaveTransport(session));
            });
        }

        [TearDown]
        public void ReleaseTestStore()
        {
            _override?.Dispose();
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }
    }
}
