using System.Collections;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        public sealed class PoolCallback : MonoBehaviour, HCGF.Runtime.Pooling.IPoolable
        {
            public bool FailRent;
            public bool FailReturn;
            public Vector3 RentPosition;
            public void OnRent()
            {
                RentPosition = transform.position;
                if (FailRent) throw new System.InvalidOperationException("rent");
            }

            public void OnReturn()
            {
                if (FailReturn) throw new System.InvalidOperationException("return");
            }
        }

        [UnityTest]
        public IEnumerator Pool_CallbackFailure_DiscardsFaultyObjects_AndRecovers()
        {
            var model = new GameObject("Callback template");
            var callback = model.AddComponent<PoolCallback>();
            using var pool = new HCGF.Runtime.Pooling.GameObjectPool(model, 1);
            try
            {
                callback.FailRent = true;
                Assert.Throws<System.InvalidOperationException>(() => pool.Rent(Vector3.zero, Quaternion.identity));
                Assert.AreEqual(0, pool.ActiveCount);
                Assert.AreEqual(0, pool.IdleCount);
                callback.FailRent = false;
                var first = pool.Rent(Vector3.one, Quaternion.identity);
                var marker = first.Item.GetComponent<PoolCallback>();
                Assert.AreEqual(Vector3.one, marker.RentPosition);
                marker.FailReturn = true;
                Assert.Throws<System.InvalidOperationException>(() => pool.Return(first));
                Assert.AreEqual(0, pool.ActiveCount);
                Assert.AreEqual(0, pool.IdleCount);
                Assert.IsFalse(pool.Return(first));
                yield return null;
                Assert.IsTrue(first.Item == null);
                var clean = pool.Rent(Vector3.zero, Quaternion.identity);
                Assert.IsTrue(pool.Return(clean));
                Assert.AreEqual(1, pool.IdleCount);
            }
            finally { Object.Destroy(model); }
        }

        private sealed class AbortLoad : System.IProgress<float>
        {
            public readonly System.Threading.CancellationTokenSource Source = new System.Threading.CancellationTokenSource();
            public void Report(float progress) => Source.Cancel();
        }

        [UnityTest]
        public IEnumerator Assets_ConcurrentPrefabLoad_CancelFirst_KeepSecond_AndEvict()
        {
            var assets = new HCGF.Runtime.Assets.LocalAssetService();
            int loads = 0;
            int evictions = 0;
            assets.RegisterLogicalAddress<GameObject>("marker", async ct =>
            {
                loads++;
                var op = Resources.LoadAsync<GameObject>("OrbitTrailMarker");
                do { await UniTask.Yield(); } while (!op.isDone);
                return op.asset as GameObject;
            }, _ => evictions++);

            yield return UniTask.ToCoroutine(async () =>
            {
                using var owner = new System.Threading.CancellationTokenSource();
                var a = assets.LoadAsync<GameObject>("marker", "first", owner.Token);
                var b = assets.LoadAsync<GameObject>("marker", "second");
                owner.Cancel();
                var cancelled = await a.SuppressCancellationThrow();
                Assert.IsTrue(cancelled.IsCanceled);
                using (var survivor = await b)
                {
                    Assert.AreEqual("OrbitTrailMarker", survivor.Asset.name);
                    Assert.AreEqual(1, loads);
                    var active = assets.GetActiveLeaseDiagnostics();
                    Assert.AreEqual(1, active.Count);
                    Assert.AreEqual(1, active[0].RefCount);
                    Assert.AreEqual("second", active[0].Owners[0]);
                    await assets.UnloadUnusedAsync();
                    Assert.AreEqual(0, evictions);
                }
                await assets.UnloadUnusedAsync();
                Assert.AreEqual(1, evictions);
                Assert.AreEqual(0, assets.CachedCount);
                using var retry = await assets.LoadAsync<GameObject>("marker");
                Assert.AreEqual(2, loads);
            });
        }

        [UnityTest]
        public IEnumerator Pool_ParentlessRent_EscapesInactiveRoot_AndDoesNotReusePreviousParent()
        {
            var stash = new GameObject("Inactive");
            var model = new GameObject("Template");
            var previous = new GameObject("Previous");
            stash.SetActive(false);
            using var pool = new HCGF.Runtime.Pooling.GameObjectPool(model, 2, stash.transform);
            try
            {
                var first = pool.Rent(Vector3.zero, Quaternion.identity, previous.transform);
                Assert.IsTrue(pool.Return(first));
                var second = pool.Rent(Vector3.one, Quaternion.identity);
                Assert.AreSame(first.Item, second.Item);
                Assert.IsNull(second.Item.transform.parent);
                Assert.IsTrue(second.Item.activeInHierarchy);
                Assert.IsFalse(pool.Return(first));
                Assert.IsTrue(pool.Return(second));
            }
            finally
            {
                Object.Destroy(stash);
                Object.Destroy(previous);
                Object.Destroy(model);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pool_DisposeDuringPrewarm_DoesNotRepopulateIdle()
        {
            var model = new GameObject("Template");
            using var pool = new HCGF.Runtime.Pooling.GameObjectPool(model, 4);
            try
            {
                yield return UniTask.ToCoroutine(async () =>
                {
                    await pool.PrewarmAsync(4, double.Epsilon, default, token =>
                    {
                        pool.Dispose();
                        return UniTask.CompletedTask;
                    });
                });
                Assert.AreEqual(0, pool.IdleCount);
            }
            finally
            {
                pool.TrimInactive();
                Object.Destroy(model);
            }
        }

        private sealed class SlowTrim : HCGF.Contracts.Assets.IAssetService
        {
            public readonly HCGF.Runtime.Assets.LocalAssetService Local = new HCGF.Runtime.Assets.LocalAssetService();
            public readonly UniTaskCompletionSource Gate = new UniTaskCompletionSource();
            public bool Waiting;
            public bool ContainsAddress(string address) => Local.ContainsAddress(address);
            public UniTask<HCGF.Contracts.Assets.AssetLease<T>> LoadAsync<T>(string address, System.Threading.CancellationToken ct = default) where T : class
                => Local.LoadAsync<T>(address, ct);
            public UniTask PreloadGroupAsync(string groupId, System.Threading.CancellationToken ct = default) => Local.PreloadGroupAsync(groupId, ct);
            public async UniTask UnloadUnusedAsync(System.Threading.CancellationToken ct = default)
            {
                Waiting = true;
                await Gate.Task;
                await Local.UnloadUnusedAsync(ct);
            }
        }

        [UnityTest]
        public IEnumerator Trail_RestartCannotRaceDelayedTrim() => UniTask.ToCoroutine(async () =>
        {
            var factory = TrailContent.Create;
            var slow = new SlowTrim();
            slow.Local.RegisterLogicalAddress<GameObject>("marker", _ => UniTask.FromResult(Resources.Load<GameObject>("OrbitTrailMarker")));
            TrailContent.Create = _ => new TrailContent
            {
                Scenes = new HCGF.Runtime.Assets.LocalSceneService(), Assets = slow, Marker = "marker",
                Prepare = token => UniTask.CompletedTask, LeaseCount = () => slow.Local.GetActiveLeaseDiagnostics().Count
            };
            try
            {
                await SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
                var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
                var boot = services.Resolve<OrbitMergeBootEntry>();
                for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) await UniTask.Yield();
                Assert.IsTrue(boot.CommercialReadyReached);
                var game = services.Resolve<OrbitMergeUseCase>();
                var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
                game.SelectMode(Game.Core.BoardMode.Trail);
                await game.TapAsync(0, default);
                Assert.IsNotNull(Object.FindObjectOfType<TrailMap>());
                var closing = game.TapAsync(16, default);
                for (int i = 0; i < 240 && !slow.Waiting; i++) await UniTask.Yield();
                Assert.IsTrue(slow.Waiting);
                Assert.IsNull(Object.FindObjectOfType<TrailMap>());
                Assert.IsFalse(view.MergeButton.interactable);
                game.PrimaryAction();
                Assert.AreEqual(0, slow.Local.GetActiveLeaseDiagnostics().Count);
                slow.Gate.TrySetResult();
                await closing;
                Assert.IsTrue(view.MergeButton.interactable);
                await game.TapAsync(0, default);
                game.PrimaryAction();
                Assert.IsNotNull(Object.FindObjectOfType<TrailMap>());
                await game.TapAsync(16, default);
                Assert.AreEqual(0, slow.Local.GetActiveLeaseDiagnostics().Count);
            }
            finally { slow.Gate.TrySetResult(); TrailContent.Create = factory; }
        });

        [UnityTest]
        public IEnumerator Trail_Buttons_Restart_Win_Unload_Reenter_AndExit()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            bool yoo = TrailContent.Create != null;
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_YOOASSET_SOURCE")))
                Assert.IsTrue(yoo, "Optional YooAsset bridge was not loaded");
            int initial = SceneManager.sceneCount;
            void Tap(int i) => Click(view.CellButton(i));
            IEnumerator WaitStatus(string expected)
            {
                float deadline = Time.realtimeSinceStartup + 8;
                while (!view.RenderedStatusText.Contains(expected) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                StringAssert.Contains(expected, view.RenderedStatusText);
            }
            Click(view.LiveButton);
            Click(view.FlushButton);
            yield return null;
            if (System.Environment.GetEnvironmentVariable("HCGF_YOOASSET_OFFLINE") == "1")
            {
                // Only the disposable SDK test project gets this environment variable.
                var bundles = Directory.GetFiles("Library/OrbitTrailBundles", "*.bundle", SearchOption.AllDirectories);
                var file = System.Array.Find(bundles, path => path.Replace('\\', '/').Contains("/BuiltIn/OrbitTrailDemo/") &&
                    path.IndexOf("orbittrailmarker", System.StringComparison.OrdinalIgnoreCase) >= 0);
                Assert.IsNotNull(file, "No offline marker file");
                string hidden = file + ".missing";
                File.Move(file, hidden);
                try
                {
                    Tap(0);
                    yield return WaitStatus("Trail bundle missing");
                    Assert.AreEqual(initial, SceneManager.sceneCount);
                    StringAssert.Contains("Yoo 0", view.RenderedStatsText);
                    Debug.Log("[OrbitMerge] Missing Trail bundle rejected before opening scene");
                }
                finally { File.Move(hidden, file); }
            }
            if (System.Environment.GetEnvironmentVariable("HCGF_TRAIL_REPAIR") == "1")
            {
                const string outage = "../../trail-origin/backup.offline";
                Assert.IsTrue(File.Exists(outage));
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(
                    @"URL : http://127\.0\.0\.1:\d+/primary/assets_game_resources_orbittrailmarker_[a-f0-9]+\.bundle Error : .*503"));
                Tap(0);
                yield return WaitStatus("Trail download failed. Tap Load to retry.");
                StringAssert.DoesNotContain("http", view.RenderedStatusText);
                StringAssert.Contains("Pool 0/0   Refs 0", view.RenderedStatsText);
                Assert.AreEqual(initial, SceneManager.sceneCount);
                Assert.IsNull(Object.FindObjectOfType<TrailMap>());
                StringAssert.Contains("Yoo 0", view.RenderedStatsText);
                Debug.Log("[OrbitMerge] Remote Trail outage rejected before opening scene");
                File.Move(outage, outage + ".resolved");
            }
            else
            {
                Tap(1);
                yield return WaitStatus("Cancelled");
                Assert.AreEqual(initial, SceneManager.sceneCount);
            }
            Tap(0);
            yield return WaitStatus("Cover");
            Assert.AreEqual(initial + 1, SceneManager.sceneCount);
            Assert.IsNotNull(Object.FindObjectOfType<TrailMap>());
            bool remoteTrail = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TRAIL_PORT"));
            if (remoteTrail || System.Environment.GetEnvironmentVariable("HCGF_YOOASSET_OFFLINE") == "1")
            {
                bool sceneBundle = false, markerBundle = false;
                foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (bundle.isStreamedSceneAssetBundle)
                        sceneBundle |= System.Array.Exists(bundle.GetAllScenePaths(), p => p.EndsWith("/OrbitTrail.unity", System.StringComparison.OrdinalIgnoreCase));
                    else
                        markerBundle |= System.Array.Exists(bundle.GetAllAssetNames(), p => p.EndsWith("/OrbitTrailMarker.prefab", System.StringComparison.OrdinalIgnoreCase));
                }
                Assert.IsTrue(sceneBundle && markerBundle, "Expected both loaded Trail AssetBundles");
                Debug.Log(remoteTrail ? "[OrbitMerge] Remote Trail scene and marker bundles loaded" : "[OrbitMerge] Offline Trail scene and marker bundles loaded");
            }
            var assets = root.Container.Resolve<HCGF.Runtime.Assets.LocalAssetService>();
            int MarkerRefs()
            {
                if (yoo)
                {
                    StringAssert.Contains("Yoo", view.RenderedStatsText);
                    var expected = view.RenderedStatsText.Contains("Refs 1") ? 1 : 0;
                    StringAssert.Contains("Yoo " + expected, view.RenderedStatsText);
                    return expected;
                }
                foreach (var item in assets.GetActiveLeaseDiagnostics())
                    if (item.Address == "trail/marker") return item.RefCount;
                return 0;
            }
            Transform Marker(int tile) => view.CellAnchor(tile).Find("OrbitTrailMarker(Clone)");
            Assert.AreEqual(1, MarkerRefs());
            StringAssert.Contains("Pool 0/4", view.RenderedStatsText);
            Tap(2);
            StringAssert.Contains("Move one tile", view.RenderedStatusText);
            Tap(1);
            var marker = Marker(0);
            Assert.IsNotNull(marker);
            Assert.IsTrue(marker.gameObject.activeInHierarchy);
            Assert.IsFalse(marker.GetComponent<Image>().raycastTarget);
            StringAssert.Contains("Pool 1/3", view.RenderedStatsText);
            Click(view.CloudSyncButton);
            StringAssert.Contains("Pool 1/0", view.RenderedStatsText);
            Assert.IsTrue(marker.gameObject.activeInHierarchy);
            Click(view.MergeButton);
            StringAssert.Contains("Pool 0/1", view.RenderedStatsText);
            Assert.IsFalse(marker.gameObject.activeInHierarchy);
            Tap(1);
            Assert.AreSame(marker, Marker(0));
            Tap(2); Tap(3); Tap(7); Tap(11);
            StringAssert.Contains("last", view.RenderedStatusText);
            Click(view.MergeButton);
            foreach (int i in new[] { 1, 2, 3, 7, 6, 10, 9, 8, 12, 13, 14, 15, 11 }) Tap(i);
            StringAssert.Contains("Win! Quest +1", view.RenderedStatusText);
            StringAssert.Contains("Tiles 14/14", view.RenderedStatsText);
            StringAssert.Contains("Pool 13/0", view.RenderedStatsText);
            Click(view.MergeButton);
            StringAssert.Contains("Pool 0/6", view.RenderedStatsText);
            Tap(1);
            StringAssert.Contains("Pool 1/5", view.RenderedStatsText);
            var retained = Marker(0);
            Click(view.ToggleLangButton);
            StringAssert.Contains("Low memory simulated", view.RenderedStatusText);
            StringAssert.Contains("Pool 1/0", view.RenderedStatsText);
            Assert.AreSame(retained, Marker(0));
            Assert.IsTrue(retained.gameObject.activeInHierarchy);
            Assert.AreEqual(1, MarkerRefs());
            Tap(2);
            StringAssert.Contains("Pool 2/0", view.RenderedStatsText);
            Click(view.UndoButton);
            yield return WaitStatus("Unloaded");
            Assert.AreEqual(0, MarkerRefs());
            Assert.IsNull(Marker(0));
            StringAssert.Contains("Pool 0/0   Refs 0", view.RenderedStatsText);
            Assert.AreEqual(initial, SceneManager.sceneCount);
            Assert.IsNull(Object.FindObjectOfType<TrailMap>());
            AssertTrailBundlesReleased();
            if (!yoo)
            {
                int windows = System.Environment.GetEnvironmentVariable("ORBIT_SOAK") == "1" ? 5 : 1;
                for (int window = 0; window < windows; window++)
                {
                    // Compare after the same cleanup at both ends. Never force collection in gameplay.
                    yield return Resources.UnloadUnusedAssets();
                    var managed = System.GC.GetTotalMemory(true);
                    var allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    for (int cycle = 0; cycle < 20; cycle++)
                    {
                        Tap(0);
                        yield return WaitStatus("Cover");
                        Assert.AreEqual(1, MarkerRefs());
                        Tap(1);
                        Assert.IsNotNull(Marker(0));
                        Click(view.UndoButton);
                        yield return WaitStatus("Unloaded");
                        Assert.AreEqual(initial, SceneManager.sceneCount);
                        Assert.AreEqual(0, MarkerRefs());
                        Assert.IsNull(Marker(0));
                        Assert.IsNull(Object.FindObjectOfType<TrailMap>());
                    }
                    yield return Resources.UnloadUnusedAssets();
                    long delta = System.GC.GetTotalMemory(true) - managed;
                    long total = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - allocated;
                    Debug.Log($"[PERF] Trail cycles=20 managedDelta={delta} editorAllocatedDelta={total} refs=0");
                }
            }
            Tap(0);
            yield return WaitStatus("Cover");
            StringAssert.Contains("Tiles 1/14", view.RenderedStatsText);
            Assert.AreEqual(1, MarkerRefs());
            Tap(1);
            yield return ExitTrail(root, view, initial);
            if (remoteTrail && Application.isBatchMode)
            {
                // Unity 2022.3 can finalize scene AsyncOperations after PhysicsManager shutdown
                // when the CLI runs this test alone. Drain only after checking actual release.
                System.GC.Collect();
                System.GC.WaitForPendingFinalizers();
                Debug.Log("[OrbitMerge] Remote Trail scene finalizers drained before batch exit");
            }
            if (!yoo) Assert.AreEqual(0, MarkerRefs());
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
        }

        private static IEnumerator ExitTrail(OrbitMergeLifetimeScope root, OrbitMergeHudViewBehaviour view, int initial)
        {
            var stage = root.Container.Resolve<System.Collections.Generic.IEnumerable<IMemoryPressureResponder>>()
                .OfType<ITrailStage>().Single();
            Assert.IsTrue(stage.Loaded);
            Click(view.LiveButton);
            float deadline = Time.realtimeSinceStartup + 8;
            while ((stage.Busy || SceneManager.sceneCount != initial) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(initial, SceneManager.sceneCount);
            Assert.IsFalse(stage.Busy, "Trail exit returned before scene unload completed");
            Assert.IsFalse(stage.Loaded);
            Assert.IsNull(Object.FindObjectOfType<TrailMap>());
            StringAssert.Contains("Pool 0/0   Refs 0", stage.MarkerStats);
            if (TrailContent.Create != null) StringAssert.StartsWith("Yoo 0   ", stage.MarkerStats);
            AssertTrailBundlesReleased();
        }

        private static void AssertTrailBundlesReleased()
        {
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                bool scene = bundle.isStreamedSceneAssetBundle;
                var paths = scene ? bundle.GetAllScenePaths() : bundle.GetAllAssetNames();
                string suffix = scene ? "/OrbitTrail.unity" : "/OrbitTrailMarker.prefab";
                Assert.IsFalse(paths.Any(path => path.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)),
                    "Trail bundle still loaded: " + bundle.name);
            }
        }

        [UnityTest]
        public IEnumerator Trail_Slide_Single_RoundTrip()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 240 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var scopes = root.Container.Resolve<HCGF.Runtime.Lifecycle.LifecycleScopeRegistry>();
            var oldScene = scopes.SceneScope.Token;
            Click(view.LiveButton);
            Click(view.FlushButton);
            Assert.IsFalse(oldScene.IsCancellationRequested);
            Click(view.CellButton(2));
            float deadline = Time.realtimeSinceStartup + 12;
            while (!GameObject.Find("SlideBoard") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(GameObject.Find("SlideBoard"), view ? view.RenderedStatusText : "No Slide HUD");
            yield return null;
            Assert.IsTrue(view == null && root == null);
            Assert.IsTrue(oldScene.IsCancellationRequested);
            Assert.AreEqual("OrbitTrail", SceneManager.GetActiveScene().name);
            Assert.AreEqual(1, SceneManager.sceneCount);
            Assert.AreEqual(1, Object.FindObjectsOfType<EventSystem>().Length);
            Button Control(string id) => GameObject.Find("Slide" + id).GetComponent<Button>();
            string Status() => GameObject.Find("SlideStatus").GetComponent<TMPro.TMP_Text>().text;
            void Tap(int i) => Click(Control(i.ToString()));
            Assert.IsFalse(Control("2").interactable);
            Tap(1); Tap(0); Tap(1); Tap(0);
            StringAssert.Contains("Out of moves", Status());
            Click(Control("Undo"));
            StringAssert.Contains("1 move left", Status());
            Click(Control("Next"));
            StringAssert.Contains("4 moves left", Status());
            foreach (var steps in new[] { new[] { 3, 4, 7, 8 }, new[] { 5, 2, 1, 0, 3, 4, 7, 8 },
                new[] { 6, 7, 8, 5, 2, 1, 0, 3, 4, 7, 8 } })
            {
                foreach (var tile in steps) Tap(tile);
                StringAssert.Contains(steps.Length == 11 ? "All three solved" : "Solved!", Status());
                Assert.IsFalse(Control("Undo").interactable);
                Click(Control("Next"));
            }
            StringAssert.Contains("4 moves left", Status());
            Click(Control("Home"));
            deadline = Time.realtimeSinceStartup + 12;
            while (!Object.FindObjectOfType<OrbitMergeLifetimeScope>() && Time.realtimeSinceStartup < deadline) yield return null;
            var next = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            Assert.IsNotNull(next);
            var restarted = next.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 240 && !restarted.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(restarted.CommercialReadyReached);
            yield return null;
            Assert.AreEqual(1, SceneManager.sceneCount);
            Assert.AreEqual(1, Object.FindObjectsOfType<EventSystem>().Length);
            Assert.IsNull(GameObject.Find("SlideBoard"));
            var hud = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(hud.LiveButton);
            Click(hud.FlushButton);
            Click(hud.CellButton(0));
            deadline = Time.realtimeSinceStartup + 8;
            while (!hud.RenderedStatsText.Contains("Tiles 1/14") && Time.realtimeSinceStartup < deadline) yield return null;
            StringAssert.Contains("Tiles 1/14", hud.RenderedStatsText);
            yield return ExitTrail(next, hud, 1);
            Debug.Log("[OrbitMerge] Single Slide solved 4/8/11, Merge restarted, additive retry OK: " +
                (TrailContent.Create == null ? "Local" : "YooAsset"));
        }

        [UnityTest]
        public IEnumerator Trail_PathCancellation_Retry_Duplicate_Unload()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var scenes = root.Container.Resolve<HCGF.Contracts.Assets.ISceneService>();
            const string path = "Assets/Game/Scenes/OrbitTrail.unity";
            const HCGF.Contracts.Assets.SceneLoadMode mode = HCGF.Contracts.Assets.SceneLoadMode.Additive;
            int initial = SceneManager.sceneCount;
            yield return UniTask.ToCoroutine(async () =>
            {
                var content = TrailContent.Create?.Invoke(root.Container.Resolve<HCGF.Runtime.Lifecycle.LifecycleScopeRegistry>());
                if (content != null)
                {
                    await content.Prepare(default);
                    scenes = content.Scenes;
                    var cancelledToken = new System.Threading.CancellationToken(true);
                    Assert.IsTrue(await content.Assets.PreloadGroupAsync("trail", cancelledToken).SuppressCancellationThrow());
                    var cancelledAsset = await content.Assets.LoadAsync<GameObject>(content.Marker, cancelledToken).SuppressCancellationThrow();
                    Assert.IsTrue(cancelledAsset.IsCanceled);
                    Assert.AreEqual(0, content.LeaseCount());
                    var lease = await content.Assets.LoadAsync<GameObject>(content.Marker);
                    var copy = lease;
                    Assert.AreEqual(1, content.LeaseCount());
                    Assert.AreEqual("OrbitTrailMarker", lease.Asset.name);
                    lease.Dispose();
                    copy.Dispose();
                    Assert.IsFalse(copy.IsValid);
                    Assert.AreEqual(0, content.LeaseCount());
                    await content.Assets.UnloadUnusedAsync();
                }
                var abort = new AbortLoad();
                using var source = abort.Source;
                bool cancelled = await scenes.LoadSceneAsync(path, mode, abort, source.Token).SuppressCancellationThrow();
                Assert.IsTrue(cancelled);
                Assert.AreEqual(initial, SceneManager.sceneCount, "Cancelled scene still present");
                await scenes.LoadSceneAsync(path, mode);
                Assert.AreEqual(initial + 1, SceneManager.sceneCount);
                Assert.IsTrue(SceneManager.GetSceneByPath(path).isLoaded);
                bool duplicate = false;
                try { await scenes.LoadSceneAsync(content == null ? "OrbitTrail" : "Assets/Game/Scenes/OrbitTrail", mode); }
                catch (System.InvalidOperationException) { duplicate = true; }
                Assert.IsTrue(duplicate, "Scene alias bypassed duplicate guard");
                Assert.IsTrue(await scenes.UnloadSceneAsync(path, source.Token).SuppressCancellationThrow());
                Assert.IsTrue(SceneManager.GetSceneByPath(path).isLoaded);
                await scenes.UnloadSceneAsync(content == null ? path : "Assets/Game/Scenes/OrbitTrail");
                Assert.AreEqual(initial, SceneManager.sceneCount);
                Assert.IsFalse(SceneManager.GetSceneByPath(path).isLoaded);
                if (content != null) await content.Assets.UnloadUnusedAsync();
                AssertTrailBundlesReleased();
            });
        }
    }
}
