using Game.Features.Expedition;
using Manifests = HCGF.Generated.Manifests;
using HCGF.Kernel.Identity;
using HCGF.Economy;
using System.Collections;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Contracts.Modules;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Lifecycle;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Online.CloudSave;
using HCGF.Runtime.Save;
using HCGF.Runtime.Privacy;
using VContainer.Unity;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Config;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// End-to-end Unity PlayMode verification loading the REAL OrbitMergeFlagship.unity scene,
    /// verifying Roslyn HcgfGeneratedBootstrap + StagedBootPipeline + FileBucketStore + R3 Passive MVP
    /// + real uGUI Button clicks across Merge, Undo, Fail-Closed Consent, Rewarded Ad, IAP No-Ads,
    /// Cloud Sync, and Localization!
    /// </summary>
    public sealed class OrbitMergePlayModeTests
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

        [Test]
        public void BffDevelopmentOrigin_RestrictsLoopback_AndRejectsMalformedFlags()
        {
            Assert.AreEqual("http://127.0.0.1:80", DevelopmentBff.Origin(80, DevelopmentBff.UseHttps(null)));
            Assert.AreEqual("https://127.0.0.1:65535", DevelopmentBff.Origin(65535, DevelopmentBff.UseHttps("1")));
            Assert.IsFalse(DevelopmentBff.UseHttps("0"));
            Assert.Throws<System.ArgumentException>(() => DevelopmentBff.UseHttps("yes"));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => DevelopmentBff.Origin(0, true));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => DevelopmentBff.Origin(65536, false));
        }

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

        private sealed class LostAcknowledgementStore : ISaveBucketStore
        {
            private readonly FileBucketStore _disk;
            public bool Full;
            public int Writes;
            public LostAcknowledgementStore(string path) => _disk = new FileBucketStore(path);
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot) => _disk.ReadSlotBytes(scope, bucket, slot);
            public void DeleteScope(string scope) => _disk.DeleteScope(scope);
            public long? GetRemainingCapacityBytes() => Full ? 0L : (long?)null;
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, System.ReadOnlySpan<byte> data)
            {
                Writes++;
                if (Full) return BucketWriteOutcome.CapacityExceeded;
                var result = _disk.WriteSlotBytes(scope, bucket, slot, data);
                return result == BucketWriteOutcome.Succeeded ? BucketWriteOutcome.Indeterminate : result;
            }
        }

        [Test]
        public void SaveLab_ClaimRecovery_AfterDiskWriteAndLostAcknowledgement()
        {
            using var owner = new HCGF.Runtime.Lifecycle.PlayerSessionService();
            owner.SignIn(new PlatformScope("com.sample.forge", "disk", PlayerId.Parse("smith")), true);
            var store = new LostAcknowledgementStore(_saveDir);
            var claims = new LocalClaimLedgerModel();
            var save = new ShardedSaveService(store, owner, new ISaveableModel[] { claims });
            save.LoadForCurrentSession();
            void Claim(OperationId id)
            {
                using var batch = save.BeginBatch(SaveBucket.HotProgress);
                Assert.IsTrue(claims.TryReserveOnce(batch, id));
                Assert.AreEqual(SaveCommitStatus.Indeterminate, save.Commit(batch).Status);
            }
            void CheckDisk(OperationId id, bool expected, long sequence)
            {
                var copy = new LocalClaimLedgerModel();
                var reader = new ShardedSaveService(new FileBucketStore(_saveDir), owner, new ISaveableModel[] { copy });
                reader.LoadForCurrentSession();
                Assert.IsFalse(reader.LastLoadHadCorruption);
                Assert.AreEqual(expected, copy.HasClaimed(id));
                Assert.AreEqual(sequence, reader.GetSequence(SaveBucket.HotProgress));
            }
            var first = OperationId.Compose("forge", "first");
            var next = OperationId.Compose("forge", "next");
            Claim(first);
            save.RollbackPendingRecovery();
            CheckDisk(first, false, 0);
            Claim(first);
            store.Full = true;
            int writes = store.Writes;
            Assert.IsTrue(save.RetryPendingRecovery().Succeeded);
            Assert.AreEqual(writes, store.Writes);
            CheckDisk(first, true, 1);
            store.Full = false;
            Claim(next);
            store.Full = true;
            Assert.Throws<IOException>(() => save.RollbackPendingRecovery());
            Assert.IsTrue(save.RecoveryRequired);
            store.Full = false;
            save.RollbackPendingRecovery();
            Assert.IsFalse(save.RecoveryRequired);
            CheckDisk(first, true, 1);
            CheckDisk(next, false, 1);
            Debug.Log("[OrbitMerge] Disk claim rollback 0, exact recovery 1, full rollback locked, retry preserved only first claim");
        }

        private sealed class UncertainStore : ISaveBucketStore
        {
            private readonly InMemoryBucketStore _device = new InMemoryBucketStore();
            public bool Offline, LostAck;
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot) => _device.ReadSlotBytes(scope, bucket, slot);
            public void DeleteScope(string scope) => _device.DeleteScope(scope);
            public long? GetRemainingCapacityBytes() => null;
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, System.ReadOnlySpan<byte> data)
            {
                if (bucket != SaveBucket.HotProgress || (!Offline && !LostAck))
                    return _device.WriteSlotBytes(scope, bucket, slot, data);
                if (LostAck) _device.WriteSlotBytes(scope, bucket, slot, data);
                return BucketWriteOutcome.Indeterminate;
            }
        }

        [UnityTest]
        public IEnumerator MergeAndExpedition_RecoverOriginalFrameBeforeAnotherAction()
        {
            _override.Dispose();
            var device = new UncertainStore();
            InstallDevice(_saveDir, false, device);
            long initialCoins = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
                var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
                var boot = services.Resolve<OrbitMergeBootEntry>();
                for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
                Assert.IsTrue(boot.CommercialReadyReached);
                var game = services.Resolve<OrbitMergeUseCase>();
                var battle = services.Resolve<ExpeditionUseCase>();
                var save = services.Resolve<ISaveService>();
                if (pass == 1)
                {
                    Assert.AreEqual(2, game.Board.TotalMerges);
                    Assert.AreEqual(game.Board.Score + 20, battle.Coins - initialCoins);
                    Assert.AreEqual("Battle in progress", battle.Start());
                    break;
                }
                initialCoins = battle.Coins;
                device.Offline = true;
                Assert.IsFalse(game.MergePair());
                Assert.IsTrue(save.RecoveryRequired);
                Assert.IsFalse(game.MergePair());
                Assert.IsFalse(game.UndoLastMerge());
                StringAssert.Contains("pending", battle.Start());
                device.Offline = false;
                Assert.IsFalse(game.MergePair(), "The recovery tap must not advance the board.");
                Assert.AreEqual(1, game.Board.TotalMerges);
                device.LostAck = true;
                Assert.IsTrue(game.MergePair());
                Assert.IsFalse(save.RecoveryRequired);
                Assert.AreEqual(initialCoins + game.Board.Score, battle.Coins);
                StringAssert.Contains("Choose", battle.Start());
                battle.Move(Game.Core.ForgeMove.Charge);
                battle.Move(Game.Core.ForgeMove.Fire);
                battle.Move(Game.Core.ForgeMove.Charge);
                battle.Move(Game.Core.ForgeMove.Charge);
                device.LostAck = false;
                device.Offline = true;
                StringAssert.Contains("pending", battle.Move(Game.Core.ForgeMove.Fire));
                StringAssert.Contains("pending", battle.Start());
                device.Offline = false;
                StringAssert.Contains("recovered", battle.Start());
                Assert.AreEqual(initialCoins + game.Board.Score + 20, battle.Coins);
                StringAssert.Contains("Choose", battle.Start());
            }
        }

        [Test]
        public void Expedition_Reload_Rollback_AndOfflineStamina()
        {
            using var owner = new HCGF.Runtime.Lifecycle.PlayerSessionService();
            owner.SignIn(new PlatformScope("com.sample.forge", "memory", PlayerId.Parse("smith")), true);
            var store = new InMemoryBucketStore();
            var clock = new HCGF.Kernel.Time.ManualClock();
            void Boot(System.Action<ExpeditionUseCase> act)
            {
                var items = new DualLedgerInventoryModel();
                var claims = new LocalClaimLedgerModel();
                var progress = new ExpeditionProgress();
                var save = new ShardedSaveService(store, owner, new ISaveableModel[] { items, claims, progress });
                save.LoadForCurrentSession();
                using var economy = new EconomyService(save, items, claims, clock);
                act(new ExpeditionUseCase(progress, clock, save, new EconomyFulfillmentPort(items, clock), economy, economy));
            }
            Boot(game =>
            {
                game.Start();
                game.Move(Game.Core.ForgeMove.Charge);
                game.Move(Game.Core.ForgeMove.Fire);
                game.Move(Game.Core.ForgeMove.Charge);
                game.Move(Game.Core.ForgeMove.Charge);
            });
            Boot(game =>
            {
                Assert.AreEqual("Battle in progress", game.Start());
                store.NextWriteOutcome = BucketWriteOutcome.CapacityExceeded;
                StringAssert.Contains("Save failed", game.Move(Game.Core.ForgeMove.Fire));
                Assert.AreEqual(0, game.Coins);
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                game.Move(Game.Core.ForgeMove.Fire);
                Assert.AreEqual(20, game.Coins);
            });
            Boot(game =>
            {
                Assert.AreEqual(20, game.Coins);
                for (int i = 0; i < 2; i++)
                {
                    game.Start();
                    for (int j = 0; j < 6; j++) game.Move(Game.Core.ForgeMove.Charge);
                }
                clock.AdvanceMilliseconds(59999);
                StringAssert.Contains("Resting", game.Start());
            });
            clock.AdvanceMilliseconds(1);
            Boot(game => StringAssert.Contains("Choose", game.Start()));
        }

        [UnityTest]
        public IEnumerator Hud_ReservesMenuClearance_WhenSafeAreaChanges()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var hud = (RectTransform)view.transform;
            var safe = (RectTransform)hud.parent;
            var original = safe.sizeDelta;
            var corners = new Vector3[4];
            try
            {
                // Host overlays measured on Nexus 5, SE 2 and 15 Pro, normalized to 1080 wide.
                // Test both full-canvas fallback and a reduced safe area.
                foreach (var (height, clearance) in new[] { (1920, 200), (1800, 180), (2340, 284),
                             (2080, 180), (2520, 300) })
                {
                    safe.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1080);
                    safe.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                    foreach (var button in new[] { view.LiveButton, view.FlushButton, view.MeteorButton,
                                 view.QueueButton, view.NewsButton, view.VibrationButton })
                    {
                        ((RectTransform)button.transform).GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = safe.InverseTransformPoint(corner);
                            Assert.LessOrEqual(point.y, safe.rect.yMax - clearance, button.name);
                            Assert.GreaterOrEqual(point.y, safe.rect.yMin + 36, button.name);
                            Assert.LessOrEqual(Mathf.Abs(point.x), 540, button.name);
                        }
                    }
                }
                Assert.AreEqual(Vector3.one, hud.localScale);
                Assert.AreEqual(Vector2.zero, hud.anchoredPosition);
            }
            finally
            {
                safe.sizeDelta = original;
            }
            yield return null;
            Click(view.LiveButton);
            StringAssert.Contains("Merge", view.LiveButton.GetComponentInChildren<TMPro.TMP_Text>().text);
        }

        [UnityTest]
        public IEnumerator Expedition_RefreshesWhileOpen_StopsWhenCached() => UniTask.ToCoroutine(async () =>
        {
            using var owner = new HCGF.Runtime.Lifecycle.PlayerSessionService();
            owner.SignIn(new PlatformScope("com.sample.forge", "memory", PlayerId.Parse("smith")), true);
            var clock = new HCGF.Kernel.Time.ManualClock();
            var items = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            var progress = new ExpeditionProgress();
            var save = new ShardedSaveService(new InMemoryBucketStore(), owner, new ISaveableModel[] { items, claims, progress });
            save.LoadForCurrentSession();
            using var economy = new EconomyService(save, items, claims, clock);
            var game = new ExpeditionUseCase(progress, clock, save, new EconomyFulfillmentPort(items, clock), economy, economy);
            game.Start();
            game.Move(Game.Core.ForgeMove.Charge);
            game.Move(Game.Core.ForgeMove.Fire);
            game.Move(Game.Core.ForgeMove.Charge);
            game.Move(Game.Core.ForgeMove.Charge);
            game.Move(Game.Core.ForgeMove.Fire);
            game.Start();
            var root = new GameObject("Test expedition", typeof(RectTransform));
            try
            {
                using var presenter = new ExpeditionPresenter(game, null, null, null);
                presenter.AttachView(new ExpeditionView((RectTransform)root.transform));
                await presenter.OpenInternalAsync(null, default);
                var labels = root.GetComponentsInChildren<TMPro.TMP_Text>();
                bool Shows(string text) => System.Array.Exists(labels, label => label.text.Contains(text));
                Assert.IsTrue(Shows("Stamina 1/3") && Shows("1/2 wins"));
                clock.AdvanceMilliseconds(60000);
                await UniTask.Delay(1500, ignoreTimeScale: true);
                Assert.IsTrue(Shows("Stamina 2/3") && Shows("Battle resumed"));
                presenter.BeginClose();
                presenter.CloseInternal();
                clock.AdvanceMilliseconds(86400000);
                await UniTask.Delay(1500, ignoreTimeScale: true);
                Assert.IsTrue(Shows("Stamina 2/3") && Shows("1/2 wins"));
                await presenter.OpenInternalAsync(null, default);
                Assert.IsTrue(Shows("Stamina 3/3") && Shows("0/2 wins"));
            }
            finally { Object.Destroy(root); }
        });

        [UnityTest]
        public IEnumerator Expedition_Suspend_Settle_Upgrade_AndDailyChest()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var game = services.Resolve<Game.Features.Expedition.ExpeditionUseCase>();
            var initial = game.Coins;
            void Tap(string name) => Click(GameObject.Find(name).GetComponent<Button>());
            void Play(params int[] keys)
            {
                foreach (var key in keys) Tap("Expedition" + key);
            }
            Tap("OpenSamples");
            yield return null;
            Tap("PlayExpedition");
            yield return null;
            Play(4, 0, 3);
            Assert.AreEqual("Battle in progress", game.Start());
            Play(8);
            yield return null;
            Tap("PlayExpedition");
            yield return null;
            Play(0, 0, 3);
            Assert.AreEqual(initial + 20, game.Coins);
            Assert.AreEqual("Start a battle first", game.Move(Game.Core.ForgeMove.Fire));
            Play(5);
            Assert.AreEqual(1, game.Armor);
            Assert.AreEqual(initial, game.Coins);
            Play(4, 0, 3, 0, 0, 3, 1);
            Assert.AreEqual(initial + 40, game.Coins);
            Play(6);
            Assert.AreEqual("No chest available", game.Claim());
            Assert.AreEqual(initial + 90, game.Coins);
            Play(4, 0, 3, 2, 0, 0, 2, 3, 0, 3);
            Assert.AreEqual(initial + 150, game.Coins);
            Assert.IsTrue(game.Start().StartsWith("Resting"));
            Play(8);
            yield return null;
            Tap("SamplesClose");
            Assert.IsNull(GameObject.Find("ForgeMask"));
            var hud = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            StringAssert.Contains($"Coins: {initial + 150} |", hud.RenderedStatsText);
            Tap("OpenSamples");
            yield return null;
            Tap("PlayExpedition");
            yield return null;
            Play(5);
            Assert.IsTrue(services.Resolve<IUIService>().HandleBackPressed());
            Assert.IsNull(GameObject.Find("ForgeMask"));
            StringAssert.Contains($"Coins: {initial + 130} |", hud.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator SamplesMenu_CachedPopup_AllRoutes_AndPausedRound()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var game = services.Resolve<OrbitMergeUseCase>();
            var before = view.RenderedStatsText;
            void Tap(string name)
            {
                var target = GameObject.Find(name);
                Assert.IsNotNull(target, name);
                Click(target.GetComponent<Button>());
            }
            Tap("OpenSamples");
            yield return null; // The popup layer needs a rendered frame to establish raycast depth.
            var popup = GameObject.Find("SamplesMask");
            Assert.IsNotNull(popup);
            string Heading() => GameObject.Find("SamplesTitle0").GetComponent<TMPro.TMP_Text>().text;
            var previous = Heading();
            Assert.IsTrue(ui.HandleBackPressed());
            Assert.IsNull(GameObject.Find("SamplesMask"));
            Assert.IsFalse(ui.HandleBackPressed());

            var tabs = new[] { "Puzzles", "Arcade", "Systems", "Store", "Online" };
            var rowCounts = new[] { 7, 7, 7, 6, 6 };
            IEnumerator Open(int page)
            {
                Tap("OpenSamples");
                yield return null;
                Assert.AreSame(popup, GameObject.Find("SamplesMask"));
                Assert.AreEqual(previous, Heading(), "Cached menu should reopen on the last category");
                var tab = GameObject.Find("SamplesTab" + page);
                Assert.AreEqual(tabs[page], tab.GetComponentInChildren<TMPro.TMP_Text>().text);
                Tap(tab.name);
                yield return null; // A tab switch may reactivate the seventh row.
                previous = Heading();
                var hint = GameObject.Find("SamplesHint").GetComponent<TMPro.TMP_Text>();
                StringAssert.Contains("Assets/Game", hint.text);
                Assert.IsFalse(hint.isTextOverflowing, hint.text);
                Assert.IsNull(GameObject.Find("SamplesItem" + rowCounts[page]), tabs[page]);
            }
            var visited = new System.Collections.Generic.HashSet<Game.Core.BoardMode>();
            var routes = 0;
            for (var page = 0; page < tabs.Length; page++)
            {
                for (var row = 0; row < rowCounts[page]; row++)
                {
                    yield return Open(page);
                    var item = GameObject.Find("SamplesItem" + row);
                    Assert.IsNotNull(item, tabs[page] + " row " + row);
                    var source = GameObject.Find("SamplesSource" + row).GetComponent<TMPro.TMP_Text>();
                    StringAssert.EndsWith(".cs", source.text);
                    if (Application.isEditor)
                        Assert.IsTrue(File.Exists(Path.Combine(Application.dataPath, "Game", source.text)), source.text);
                    var title = GameObject.Find("SamplesTitle" + row).GetComponent<TMPro.TMP_Text>();
                    Assert.IsNotEmpty(title.text);
                    Canvas.ForceUpdateCanvases();
                    Assert.IsFalse(source.isTextOverflowing, source.text);
                    Assert.IsFalse(title.isTextOverflowing, title.text);
                    Click(item.GetComponent<Button>());
                    Assert.IsNull(GameObject.Find("SamplesMask"));
                    routes++;
                    visited.Add(game.CurrentMode);
                }
            }
            Assert.AreEqual(33, routes);
            CollectionAssert.AreEquivalent(System.Enum.GetValues(typeof(Game.Core.BoardMode)), visited);
            yield return Open(0);
            Tap("SamplesItem0");
            Assert.AreEqual(before, view.RenderedStatsText);
            yield return Open(0);
            Tap("SamplesItem1");
            Click(view.CellButton(1));
            yield return Open(0);
            Tap("SamplesItem1");
            Assert.AreEqual("X", view.CellButton(1).GetComponent<TMPro.TMP_Text>().text);
            yield return Open(1);
            Tap("SamplesItem2");
            Assert.AreEqual(Game.Core.BoardMode.Beacon, game.CurrentMode);
            yield return Open(2);
            Tap("SamplesClose");
            StringAssert.Contains("Paused", view.RenderedStatusText);
            Click(view.UndoButton);
            StringAssert.Contains("Back in play", view.RenderedStatusText);
            yield return Open(0);
            Tap("SamplesItem0");
            Assert.AreEqual(before, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Duel_WinOnce_Restart_AndReturn_ThroughHud()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var scope = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = scope.Container.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            string Mark(int index) => view.CellButton(index).GetComponent<TMPro.TMP_Text>().text;
            var before = view.RenderedStatsText;
            Click(view.ModeButton);
            StringAssert.Contains("You play X", view.RenderedStatusText);
            Assert.AreEqual("+", Mark(1));
            Click(view.CellButton(1));
            Assert.AreEqual("X", Mark(1));
            Assert.AreEqual("O", Mark(5));
            Click(view.CellButton(2));
            Assert.AreEqual("O", Mark(0));
            Click(view.CellButton(3));
            StringAssert.Contains("You win", view.RenderedStatusText);
            for (var i = 0; i < 16; i++) Assert.IsFalse(view.CellButton(i).interactable);
            Click(view.MergeButton);
            Assert.AreEqual("+", Mark(3));
            Assert.IsTrue(view.CellButton(3).interactable);
            Click(view.ModeButton);
            Assert.AreEqual(before, view.RenderedStatsText);
            Click(view.LiveButton);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
            StringAssert.Contains("XP 50 ", view.RenderedStatsText);
            Click(view.LiveButton);
            Click(view.ModeButton);
            Assert.AreEqual("+", Mark(5));
            Click(view.ModeButton);
            Click(view.LiveButton);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
        }

        [Test]
        public void Duel_BlocksLine_ThenWinsAcrossDiagonal()
        {
            var board = new Game.Core.LineDuel();
            Assert.IsFalse(board.Play(-1));
            Assert.IsTrue(board.Play(0));
            Assert.AreEqual(2, board[5]);
            Assert.IsFalse(board.Play(5));
            Assert.AreEqual(2, board.Moves);
            Assert.IsTrue(board.Play(1));
            Assert.AreEqual(2, board[2], "AI must block the top row");
            Assert.IsTrue(board.Play(3));
            Assert.AreEqual(2, board[8]);
            Assert.AreEqual(2, board.Winner);
            Assert.IsFalse(board.Play(9));
            Assert.AreEqual(6, board.Moves);
        }

        [Test]
        public void Meteor_AllSectors_RequireTwelveHitsAndLockAtCompletion()
        {
            for (var sector = 1; sector <= 4; sector++)
            {
                var defense = new Game.Core.MeteorDefense(sector);
                Assert.IsFalse(defense.Fire(0));
                Assert.IsFalse(defense.Fire(16));
                foreach (var lane in new[] { 0,0,1, 1,1,2, 2,2,3, 3,3,0 })
                    Assert.IsTrue(defense.Fire(12 + (lane + sector - 1) % 4));
                Assert.AreEqual(12, defense.Shots);
                Assert.IsTrue(defense.Won && defense.Finished);
                Assert.IsFalse(defense.Fire(12));
            }
        }

        [Test]
        public void Meteor_EachConfiguredIntervalIsPlayable()
        {
            for (var interval = 2; interval <= 6; interval++)
            {
                var board = new Game.Core.MeteorDefense(1, interval);
                for (var shot = 0; shot < 24 && !board.Finished; shot++)
                {
                    Assert.AreEqual(interval - shot % interval, board.UntilDrop);
                    var lane = 0;
                    for (int i = 11; i >= 0; i--)
                    {
                        if (board[i] == 0) continue;
                        lane = i % 4;
                        break;
                    }
                    Assert.IsTrue(board.Fire(12 + lane));
                }
                Assert.IsTrue(board.Won, "Interval " + interval);
            }
        }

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

        [UnityTest]
        public IEnumerator Summit_Routes_Exclusion_Fog_Budget_AndRetry()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var baseline = view.RenderedStatsText;
            var ledger = HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.QueryEconomyLedger;
            Assert.NotNull(ledger);
            void Tap(int i) => Click(view.CellButton(i));
            void Stats(string text) => StringAssert.Contains(text, view.RenderedStatsText);
            void Message(string text) => StringAssert.Contains(text, view.RenderedStatusText);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.QueueButton);
            Stats("Height 0/15   Rope 3   Flare 1");
            Tap(8); Message("Fog:flare locked");
            Assert.IsFalse(view.CellButton(13).interactable);
            Tap(4); Tap(0); Tap(13);
            Stats("Height 1/15   Rope 3   Flare 1");
            foreach (int old in new[] { 0, 4, 8, 13 }) Assert.IsFalse(view.CellButton(old).interactable);
            Tap(9); Tap(13); Tap(10); Message("insufficient_balance");
            Stats("Height 4/15   Rope 3   Flare 0");
            Tap(2); Tap(13); Tap(3); Tap(13);
            Message("Short of summit");
            Tap(15);
            for (int camp = 0; camp < 4; camp++)
            {
                if (camp == 3) { Tap(7); Message("insufficient_balance"); }
                Tap(12); Message("best possible 15");
                Tap(13);
            }
            Stats("Height 15/15   Rope 0   Flare 0   Camps 4/4");
            Message("Summit reached");

            // Exercise all 3^4 routes through the HUD, including the first blocked step.
            int wins = 0, complete = 0;
            int[] gains = { 1, 1, 1, 1, 2, 4, 3, 5, 5, 3, 6, 7 };
            int[] ropeCosts = { 1, 2, 1, 2 };
            for (int route = 0; route < 81; route++)
            {
                Tap(15);
                int height = 0, rope = 3, flare = 1, digits = route;
                for (int camp = 0; camp < 4; camp++, digits /= 3)
                {
                    int row = digits % 3;
                    Tap(camp + row * 4);
                    if ((row == 2 && (camp == 0 || flare == 0)) || (row == 1 && rope < ropeCosts[camp]))
                    {
                        Assert.IsFalse(view.CellButton(13).interactable);
                        Stats($"Height {height}/15   Rope {rope}   Flare {flare}   Camps {camp}/4");
                        break;
                    }
                    if (row == 1) rope -= ropeCosts[camp];
                    if (row == 2) flare--;
                    height += gains[camp + row * 4];
                    Tap(13);
                    Stats($"Height {height}/15   Rope {rope}   Flare {flare}   Camps {camp + 1}/4");
                    if (camp != 3) continue;
                    complete++;
                    if (height >= 15) wins++;
                    Message(height >= 15 ? "Summit reached" : "Short of summit");
                }
                if (route % 9 == 8) yield return null;
            }
            Assert.AreEqual(1, wins);
            Assert.AreEqual(30, complete);
            void Mode() => Click(view.ConsentButton);
            void Free() => Click(view.InterstitialButton);
            void Video() => Click(view.RewardedAdButton);
            void Shop() => Click(view.BuyNoAdsButton);
            Tap(15);
            Video(); Message("ad_not_ready");
            Shop(); Message("iap_not_ready");
            Mode(); Message("ad cancels");
            Video(); Video(); Message("Sim: Cancelled");
            Shop(); Shop(); Message("Sim: Rejected");
            Stats("Rope 3");
            Mode(); Message("store ready");
            Shop(); Message("500 gems");
            Mode(); Shop(); Message("iap_not_ready");
            Free(); Free(); Message("Supply +1");
            Shop(); Message("already taken");
            Stats("Rope 4");
            Tap(15);
            Mode(); Mode();
            Free(); Video(); Message("Tap Sim Ad again");
            Stats("Rope 3");
            Video(); Message("Supply +2");
            Free(); Message("already taken");
            Stats("Rope 5");
            Tap(15);
            Mode(); Mode();
            Shop(); Shop(); Message("Supply +3");
            Shop(); Message("already taken");
            Video(); Message("already taken");
            Stats("Rope 6");
            Tap(12); Message("best possible 17");
            foreach (int index in new[] { 4, 5, 10, 7 }) { Tap(index); Tap(13); }
            Stats("Height 17/15   Rope 1   Flare 0   Camps 4/4");
            Message("Summit reached");
            Debug.Log("[OrbitMerge] Summit supply denied, cancelled, declined, +1/+2/+3, exclusive and 17 high");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreSame(ledger, HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.QueryEconomyLedger,
                "Closing a private expedition must not disconnect the main economy inspector");
        }

        [UnityTest]
        public IEnumerator LocalGoBff_GrantIntent_SurvivesPlayerRestart()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_REFUND_MARKER")))
                Assert.Ignore("Run run_unity_tests.sh sample for cross-process recovery");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            var deadline = UnityEngine.Time.realtimeSinceStartup + 12;
            while (!boot.GrantCheckFinished && UnityEngine.Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(boot.FirstInteractiveReached && boot.CommercialReadyReached && boot.GrantCheckFinished);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.CloudSyncButton);
            var phase = System.Environment.GetEnvironmentVariable("HCGF_TEST_RESUME_GRANT");
            if (phase == "GrantResume")
            {
                StringAssert.Contains("Auto: Recovered   Remote 7   Stars 4", view.RenderedStatusText);
                UnityEngine.Debug.Log("[OrbitMerge] Grant recovered before any player retry");
            }
            else if (phase == "GrantDone")
            {
                StringAssert.Contains("Auto: Already applied   Stars 4", view.RenderedStatusText);
                UnityEngine.Debug.Log("[OrbitMerge] Completed grant loaded locally");
            }
            else
            {
                StringAssert.Contains("Test store", view.RenderedStatusText);
                if (phase == "GrantStart")
                {
                    Click(view.InterstitialButton);
                    deadline = UnityEngine.Time.realtimeSinceStartup + 12;
                    while (view.RenderedStatusText == "Checking order..." && UnityEngine.Time.realtimeSinceStartup < deadline)
                        yield return null;
                    StringAssert.Contains("Restart now   Remote 7   Stars 0", view.RenderedStatusText);
                    UnityEngine.Debug.Log("[OrbitMerge] Grant intent persisted before local staging");
                }
            }
            StringAssert.Contains("Coins 0   Gems 0   Pending 0   Ack 0", view.RenderedStatsText);
            Click(view.MergeButton);
        }

        [UnityTest]
        public IEnumerator LocalGoBff_OrderLab_ReceiptBinding_AndLostAck()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run the sample with run_unity_tests.sh for local BFF integration");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var baseline = view.RenderedStatsText;
            IEnumerator Step(int index, string expected)
            {
                Click(index == 20 ? view.RewardedAdButton : index == 19 ? view.BuyNoAdsButton : index == 17 ? view.CloudSyncButton : index == 16 ? view.ToggleLangButton : view.CellButton(index));
                var until = UnityEngine.Time.realtimeSinceStartup + 12;
                while (view.RenderedStatusText == "Checking order..." && UnityEngine.Time.realtimeSinceStartup < until)
                    yield return null;
                if (expected != null) StringAssert.Contains(expected, view.RenderedStatusText, "Order action " + index);
            }
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.CloudSyncButton);
            Stats("Coins 0   Gems 0");
            yield return Step(0, "com.studio.orbitmerge.starter.ios");
            yield return Step(1, "Checkout Completed");
            yield return Step(6, "Completed   Bundle True");
            yield return Step(2, "Verify Completed");
            yield return Step(3, "Checkout Rejected");
            foreach (var invalid in new[] { 8, 9, 10 }) yield return Step(invalid, "Verify Rejected");
            yield return Step(11, "Checkout Cancelled");
            Stats("Coins 2000   Gems 50   Pending 0   Ack 1");
            yield return Step(4, "PendingRecovery");
            yield return Step(6, "Fulfilled   Bundle True");
            Stats("Coins 2000   Gems 550   Pending 1   Ack 2");
            yield return Step(5, "Recover Completed");
            yield return Step(5, "Recover Completed");
            foreach (var channel in new[] { 12, 13 })
            {
                yield return Step(channel, "created");
                yield return Step(channel, "same order");
                yield return Step(14, "Waiting for push. No grant.");
            }
            Stats("Coins 2000   Gems 550   Pending 2   Ack 3");
            yield return Step(19, "WX retry same. TT blocked: order_pending");
            yield return Step(19, "WX retry same. TT blocked: order_pending");
            yield return Step(14, "Waiting for push. No grant.");
            Stats("Coins 2000   Gems 550   Pending 3   Ack 3");
            yield return Step(7, "Interrupted   Remote 7   Stars 0");
            yield return Step(6, "Bundle True");
            yield return Step(7, "Applied   Remote 7   Stars 4");
            yield return Step(7, "Applied   Remote 7   Stars 4");
            Stats("Coins 2000   Gems 550   Pending 3   Ack 3");
            var fixture = System.Environment.GetEnvironmentVariable("HCGF_TEST_REFUND_MARKER");
            if (!string.IsNullOrEmpty(fixture))
            {
                System.IO.File.WriteAllText(fixture + ".poll", "ready");
                var pollDeadline = Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".poll.done") && Time.realtimeSinceStartup < pollDeadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".poll.done"), "Missing poll fault");
                yield return Step(14, "Poll PendingRecovery network_unavailable");
                yield return Step(6, "StorePending");
                Stats("Coins 2000   Gems 550   Pending 3   Ack 3");
                Debug.Log("[OrbitMerge] Failed poll retained all three orders");
                System.IO.File.WriteAllText(fixture + ".push", "ready");
                var pushDeadline = Time.realtimeSinceStartup + 30;
                while (!System.IO.File.Exists(fixture + ".push.done") && Time.realtimeSinceStartup < pushDeadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".push.done"), "No isolated push response");
                yield return Step(6, "StorePending");
                yield return Step(14, "Poll Completed");
                Stats("Coins 2000   Gems 1650   Pending 0   Ack 3");
                yield return Step(6, "Completed");
                yield return Step(14, "Poll Completed");
                yield return Step(5, "Recover Completed");
                Stats("Coins 2000   Gems 1650   Pending 0   Ack 3");
                yield return Step(17, "Server 2000/1650   Match");
                Debug.Log("[OrbitMerge] Push replay settled three orders once");
            }
            yield return Step(15, "Test store");
            Stats("Coins 0   Gems 0");
            if (!string.IsNullOrEmpty(fixture))
            {
                yield return Step(0, "Catalog");
                yield return Step(1, "Checkout Completed");
                yield return Step(16, "Rows 0   Handled 0   Bundle True");
                yield return Step(17, "Server 2000/50   Match");
                // The test runner alone sends the authenticated webhook to its disposable BFF.
                System.IO.File.WriteAllText(fixture, "ready");
                var deadline = UnityEngine.Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".done") && UnityEngine.Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".done"), "Missing refund fixture response");
                // Unity may abandon nested enumerators on an assertion failure. Restore
                // the shared fixture before asserting so later cases cannot inherit the outage.
                yield return Step(17, null);
                var walletFailure = view.RenderedStatusText;
                yield return Step(16, null);
                var refundFailure = view.RenderedStatusText;
                yield return Step(6, null);
                var localReload = view.RenderedStatusText;
                System.IO.File.WriteAllText(fixture + ".restore", "ready");
                deadline = UnityEngine.Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".online") && UnityEngine.Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".online"), "Missing storage recovery");
                StringAssert.Contains("Wallet unavailable", walletFailure);
                StringAssert.Contains("Refunds Unavailable network_unavailable", refundFailure);
                StringAssert.Contains("Completed   Bundle True", localReload);
                Stats("Coins 2000   Gems 50   Pending 0   Ack 1");
                UnityEngine.Debug.Log("[OrbitMerge] Storage outage preserved paid balance and rights");
                yield return Step(17, "Server 0/0   Mismatch");
                Stats("Coins 2000   Gems 50");
                // The service is reachable, but one line is missing from the frozen refund.
                yield return Step(16, null);
                var incomplete = view.RenderedStatusText;
                System.IO.File.WriteAllText(fixture + ".repair", "ready");
                deadline = UnityEngine.Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".repaired") && UnityEngine.Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".repaired"), "Missing bundle repair");
                StringAssert.Contains("Refunds Unavailable network_unavailable", incomplete);
                Stats("Coins 2000   Gems 50   Pending 0   Ack 1");
                yield return Step(6, "Completed   Bundle True");
                Debug.Log("[OrbitMerge] Incomplete refund retained both items and entitlement");
                // The grants are complete again but the original order is no longer linked.
                yield return Step(16, "Refunds Unavailable network_unavailable");
                Stats("Coins 2000   Gems 50   Pending 0   Ack 1");
                yield return Step(6, "Completed   Bundle True");
                System.IO.File.WriteAllText(fixture + ".relink", "ready");
                deadline = UnityEngine.Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".relinked") && UnityEngine.Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".relinked"), "Missing order relink");
                Debug.Log("[OrbitMerge] Detached refund retained both items and entitlement");
                // A refunded order without any event must not look like an empty successful sync.
                yield return Step(16, "Refunds Unavailable network_unavailable");
                Stats("Coins 2000   Gems 50   Pending 0   Ack 1");
                yield return Step(6, "Completed   Bundle True");
                System.IO.File.WriteAllText(fixture + ".events", "ready");
                deadline = UnityEngine.Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".events.done") && UnityEngine.Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".events.done"), "Missing reversal repair");
                Debug.Log("[OrbitMerge] Missing reversal retained both items and entitlement");
                yield return Step(16, "Rows 1   Handled 1   Bundle False");
                yield return Step(6, "Refunded   Bundle False");
                Stats("Coins 0   Gems 0   Pending 0   Ack 1");
                yield return Step(17, "Server 0/0   Match");
                yield return Step(16, "Rows 1   Handled 1   Bundle False");
                yield return Step(1, "Checkout Completed");
                yield return Step(16, "Rows 1   Handled 1   Bundle True");
                yield return Step(6, "Completed   Bundle True");
                Stats("Coins 2000   Gems 50   Pending 0   Ack 2");
                yield return Step(17, "Server 2000/50   Match");
                UnityEngine.Debug.Log("[OrbitMerge] Refund replay retained repurchase and wallet matched");

                yield return Step(13, "created");
                Stats("Coins 2000   Gems 50   Pending 1   Ack 2");
                System.IO.File.WriteAllText(fixture + ".cancel", "ready");
                deadline = Time.realtimeSinceStartup + 20;
                while (!System.IO.File.Exists(fixture + ".cancel.done") && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(System.IO.File.Exists(fixture + ".cancel.done"), "No isolated cancellation");
                for (int pass = 0; pass < 2; pass++)
                {
                    yield return Step(16, "Rows 2   Handled 1   Bundle True");
                    yield return Step(6, "Cancelled   Bundle True");
                    yield return Step(14, "Poll Cancelled");
                    Stats("Coins 2000   Gems 50   Pending 0   Ack 2");
                    yield return Step(17, "Server 2000/50   Match");
                }
                Debug.Log("[OrbitMerge] Unpaid cancellation preserved repurchase without refund callback");

                yield return Step(20, "PendingRecovery storage_capacity_exceeded");
                Stats("Coins 2000   Gems 550   Pending 1   Ack 3");
                yield return Step(6, "Fulfilled   Bundle True");
                yield return Step(17, "Server 2000/550   Match");
                yield return Step(5, "Recover Completed");
                yield return Step(5, "Recover Completed");
                yield return Step(6, "Completed   Bundle True");
                Stats("Coins 2000   Gems 550   Pending 0   Ack 4");
                yield return Step(17, "Server 2000/550   Match");
                Debug.Log("[OrbitMerge] Final ledger write retried without duplicate payment or grant");

            }
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator AdLab_Consent_Banner_FrozenRetry_AndReplay()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var baseline = view.RenderedStatsText;
            var consent = services.Resolve<IConsentService>().CurrentState;
            void Tap(int cell) => Click(view.CellButton(cell));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.ToggleLangButton);
            Stats("Coins 0   Banner Off   Events 0   Consent Off");
            Tap(2); Message("Banner blocked");
            Tap(8); Message("consent_required");
            Tap(0); Tap(2); Stats("Banner On");
            Tap(1); Stats("Banner Off");
            Tap(0); Tap(2); Tap(3); Stats("Banner Off");
            Tap(4); Message("Cancelled"); Tap(11); Message("Frozen 20   Cancelled");
            Tap(5); Message("sim_ad_failed");
            Tap(6); Message("sim_ad_no_fill"); Tap(11); Message("No frozen quote");
            Tap(14); Message("Unavailable");
            Tap(7);
            yield return new WaitForSecondsRealtime(0.6f);
            Message("ad_unconfirmed"); Message("Ignored 3"); Tap(11); Message("Frozen 20   Unconfirmed");
            Stats("Coins 0   Banner Off   Events 0");
            Tap(13); Message("Paid +20"); Message("Ignored 4"); Tap(11); Message("Frozen 20   Fulfilled");
            Tap(10); Message("Paid +0"); Stats("Coins 20   Banner Off   Events 1");
            Tap(9); Stats("Coins 40   Banner Off   Events 3");
            Tap(10); Message("Paid +0"); Stats("Events 3");
            Tap(2); Stats("Banner On");
            Tap(12); Stats("Banner Off"); Tap(2); Message("Banner blocked");
            Tap(15); Stats("Coins 0   Banner Off   Events 0   Consent Off");
            // Retire a run before the lost callback times out, by reset and by navigation.
            Tap(0); Tap(2); Tap(7); Message("Waiting for ad close");
            Tap(15);
            yield return new WaitForSecondsRealtime(0.6f);
            Message("Private wallet"); Stats("Coins 0   Banner Off   Events 0   Consent Off");
            Tap(11); Message("No frozen quote");
            Tap(0); Tap(7); Message("Waiting for ad close");
            Click(view.MergeButton);
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreEqual(consent, services.Resolve<IConsentService>().CurrentState);
            var read = HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.ReadFaultSnapshot;
            if (DebugDeactivated) Assert.IsNull(read);
            else Assert.IsFalse(read().HasAnyActiveFault);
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
        public IEnumerator LocalGoBff_ArchiveRace_Conflict_Union_And_Replay()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var owner = services.Resolve<IPlayerSession>().Current;
            var save = services.Resolve<ISaveService>();
            var before = save.GetSequence(SaveBucket.HotProgress);
            yield return null;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            var local = view.RenderedStatsText;
            IEnumerator Race(string expected)
            {
                Click(view.FlushButton);
                float limit = Time.realtimeSinceStartup + 14;
                while (view.RenderedStatusText.StartsWith("Checking archive") && Time.realtimeSinceStartup < limit)
                    yield return null;
                StringAssert.Contains("BFF " + expected, view.RenderedStatusText);
                Assert.AreEqual(local, view.RenderedStatsText);
            }
            yield return Race("A v1 Red+Gold");
            yield return Race("B conflict. Retry blocked");
            yield return Race("v2 Red+Gold+Blue");
            yield return Race("Verified v2. 3 badges. Hot v0. Offline 2/0");
            yield return Race("C/D blocked. Proof rejected. Hot 0 Cold 2");
            yield return Race("Verified v2. 3 badges. Hot v0. Offline 2/0");
            Assert.AreEqual(before, save.GetSequence(SaveBucket.HotProgress));
            Assert.IsTrue(services.Resolve<IPlayerSession>().IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator SaveLab_MoveGuest_KeepExisting_RejectCorruption_AndReplay()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            var baseline = view.RenderedStatsText;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            yield return null;
            void Tap(int i) => Click(view.CellButton(i));
            void Move() => Click(view.UndoButton);
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            Tap(0); Tap(9); Tap(10); Tap(11); Move();
            Stats("B v2   Seq 1   Score 10   Stars 1");
            Message("Device 1   Archive 1   Ledger 1");
            Move(); Stats("B v2   Seq 1   Score 10");
            Tap(12); Stats("A v2   Seq 0   Score 0");
            Message("Device 1   Archive 0   Ledger 0");
            Tap(0); Tap(1); Tap(2); Tap(13); Tap(2); Move();
            Stats("B v2   Seq 1   Score 10");
            Tap(0); Tap(4); Move(); Message("Kept A");
            Stats("B v2   Seq 0   Score 0");
            Tap(0); Tap(11); Tap(13); Tap(11); Tap(11); Move(); Message("Kept A");
            Tap(12); Stats("Score 10"); Message("Ledger 1");
            Tap(13); Stats("Score 0"); Message("Ledger 2");
            var source = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"))
                ? "Sim" : "BFF";
            for (int i = 0; i < 2; i++)
            {
                Click(view.CloudSyncButton);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (view.RenderedStatusText.StartsWith("Checking") && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Message(source + " guest v0, member v1, replay OK, stale blocked");
            }
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Prism_Mirrors_BurstThrottle_And_Three_Stages()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var buzz = services.Resolve<IHapticsService>();
            var baseline = view.RenderedStatsText;
            void Tap(params int[] cells) { foreach (var i in cells) Click(view.CellButton(i)); }
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.NewsButton);
            StringAssert.Contains("Stage 1/3", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(1).interactable);
            Tap(0,0);
            StringAssert.Contains("Out of shots", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(0).interactable);
            Click(view.MergeButton);
            var enabled = buzz.Enabled;
            if (enabled) Click(view.VibrationButton);
            Tap(2,11,0);
            StringAssert.Contains("Hits 3   Buzz 0/4", view.RenderedStatsText);
            StringAssert.Contains("Beam complete", view.RenderedStatusText);
            Click(view.MergeButton);
            Click(view.VibrationButton);
            yield return new WaitForSecondsRealtime(0.1f);
            Tap(1,9,10,0);
            StringAssert.Contains("Hits 5   Buzz 1/6", view.RenderedStatsText);
            Click(view.MergeButton);
            Tap(3,11,13,0);
            StringAssert.Contains("Miss", view.RenderedStatusText);
            yield return new WaitForSecondsRealtime(0.1f);
            Tap(4,9,0);
            StringAssert.Contains("Hits 8   Buzz 1/9", view.RenderedStatsText);
            StringAssert.Contains("Beam complete", view.RenderedStatusText);
            Click(view.MergeButton);
            StringAssert.Contains("Stage 1/3", view.RenderedStatsText);
            if (!enabled) Click(view.VibrationButton);
            Click(view.LiveButton); Click(view.LiveButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [Test]
        public void Prism_AllMirrorLayouts_HaveOneSolutionPerStage()
        {
            for (int stage = 1; stage <= 3; stage++)
            {
                int solutions = 0, count = 1 << (stage * 2 + 1);
                for (int mask = 0; mask < count; mask++)
                {
                    var board = new Game.Core.PrismRound(stage);
                    int bit = 1;
                    for (int i = 0; i < 16; i++)
                    {
                        if (board[i] != Game.Core.PrismRound.Slash && board[i] != Game.Core.PrismRound.Backslash) continue;
                        if ((mask & bit) != 0) Assert.IsTrue(board.Rotate(i));
                        bit <<= 1;
                    }
                    Assert.AreEqual(count, bit);
                    Assert.IsTrue(board.Fire());
                    Assert.LessOrEqual(board.Collected, board.Total);
                    if (board.Won) solutions++;
                    else Assert.IsTrue(board.Fire());
                    Assert.IsTrue(board.Finished);
                    Assert.IsFalse(board.Fire());
                    Assert.IsFalse(board.Rotate(3));
                }
                Assert.AreEqual(1, solutions);
            }
        }

        [UnityTest]
        public IEnumerator Pulse_Chain_Loss_Retry_And_Three_Stages()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            void Tap(params int[] cells) { foreach (var i in cells) Click(view.CellButton(i)); }
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.InboxButton);
            StringAssert.Contains("Stage 1/3   Shots 2", view.RenderedStatsText);
            Tap(0,1);
            StringAssert.Contains("Out of shots", view.RenderedStatusText);
            Click(view.MergeButton);
            Tap(2);
            Assert.IsFalse(view.CellButton(2).interactable);
            Tap(7);
            StringAssert.Contains("Cleared!", view.RenderedStatusText);
            StringAssert.Contains("earlier", view.RenderedStatusText);
            Click(view.MergeButton);
            Tap(0,0,2);
            StringAssert.Contains("Stage 2/3   Shots 0   Left 0", view.RenderedStatsText);
            Click(view.MergeButton);
            Tap(0,0,1,12);
            StringAssert.Contains("Stage 3/3   Shots 0   Left 0", view.RenderedStatsText);
            Click(view.MergeButton);
            StringAssert.Contains("Stage 1/3   Shots 2   Left 16", view.RenderedStatsText);
            Click(view.LiveButton); Click(view.LiveButton);
            StringAssert.Contains("Score:", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Stages_Switch_Clears_Action_And_Resets_The_Previous_Game()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var game = services.Resolve<OrbitMergeUseCase>();
            string ActionText() => view.MergeButton.GetComponentInChildren<TMPro.TMP_Text>().text;
            string Cell(int i) => view.CellButton(i).GetComponent<TMPro.TMP_Text>().text;
            game.SelectMode(Game.Core.BoardMode.Pulse);
            Click(view.CellButton(2));
            Click(view.CellButton(7));
            Assert.AreEqual("Next Stage", ActionText());
            Assert.AreEqual(".", Cell(0));
            game.SelectMode(Game.Core.BoardMode.Prism);
            Assert.AreEqual("Retry", ActionText());
            Assert.AreEqual("Fire", Cell(0));
            Assert.IsTrue(view.CellButton(0).interactable);
            StringAssert.Contains("Buzz -", view.RenderedStatsText);
            game.SelectMode(Game.Core.BoardMode.Pulse);
            Assert.AreEqual("Retry", ActionText());
            StringAssert.Contains("Stage 1/3   Shots 2   Left 16", view.RenderedStatsText);
            Assert.AreNotEqual(".", Cell(0));
            Assert.IsTrue(view.CellButton(0).interactable);
            game.SelectMode(Game.Core.BoardMode.Merge);
            Assert.AreEqual("Merge Pair", ActionText());
        }

        [Test]
        public void Pulse_Exhaustive_Budget_And_Ring_History()
        {
            for (int stage = 1; stage <= 3; stage++)
            {
                int wins = 0;
                for (int path = 0; path < (1 << (4 * (stage + 1))); path++)
                {
                    var round = new Game.Core.PulseRound(stage);
                    int before = 16;
                    for (int step = 0; step <= stage; step++)
                    {
                        int cell = (path >> (4 * step)) & 15;
                        if (!round.Tap(cell)) break;
                        if (round.Left + round.Chain != before || round.RecentCount + round.Dropped != round.Chain ||
                            round.RecentCount > 4 || round.Shots != stage - step)
                            Assert.Fail($"Pulse stage {stage} path {path} step {step}");
                        for (int i = 0; i < round.RecentCount; i++)
                            if (round[round.Recent(i)] != 0) Assert.Fail("Unspent fuse in burst history");
                        before = round.Left;
                        if (!round.Won) continue;
                        if (round.Shots > 0) Assert.Fail("Unexpected shortcut");
                        wins++;
                    }
                }
                Assert.Greater(wins, 0);
            }
        }

        [UnityTest]
        public IEnumerator RailYard_QueuedShipments_AndOwnerSwitch()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var session = services.Resolve<IPlayerSession>();
            var owner = session.Current;
            void Tap(params int[] cells) { foreach (int index in cells) Click(view.CellButton(index)); }
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.QueueButton);
            Stats("A L1   Orders ABCD   Moves 2"); Status("Listeners 1   Canceled 0   Pending 7");
            Tap(4,12); Status("Select the first order");
            Tap(4,9,11,11,9); Status("Blocked");
            Tap(15); Status("Listeners 1   Canceled 1   Pending 7");
            Tap(4,11,14,8,12); Status("Sent 1   Listeners 1   Errors 2   Pending 5");
            Tap(13); Stats("B L1   Orders ABCD"); Status("Listeners 1   Canceled 1   Pending 7");
            for (int i = 0; i < 9; i++)
            {
                Tap(13);
                Status("Listeners 1   Canceled 1   Pending 7");
            }
            yield return null;
            Stats("A L1   Orders ABCD");
            Tap(4,11,8,12,11,12,9,12,10,12); Status("Delivered! Tap Next   Pending 0");
            Tap(15); Stats("A L2   Orders ACBDABCD   Moves 3");
            Tap(0,11,4,7,8,12,3,12,7,12,11,12,5,12,6,8);
            Stats("Orders BCD   Moves 0");
            Tap(10,12,8,12,9,12); Status("All eight delivered!   Pending 0");
            Tap(15); Click(view.MergeButton);
            yield return null;
            Assert.IsTrue(session.IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator SessionLab_DelayedResults_Scopes_AndOwnerFences()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var session = services.Resolve<IPlayerSession>();
            var owner = session.Current;
            void Tap(int index) => Click(view.CellButton(index));
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.ToggleLangButton);
            Stats("A   Epoch 1");
            Tap(12); Status("All live");
            Tap(4); Tap(6); yield return null;
            Tap(1); Tap(13); Status("Stopped: Player Game Run");
            Tap(5); Status("owner_changed");
            Tap(7); Status("Stale callback blocked"); Stats("Points 0");
            Tap(0); Stats("Points 0");
            Tap(6); Tap(0); Tap(7); Status("Stale callback blocked");
            Tap(4); Tap(5); Status("Saved 10");
            Tap(6); Tap(7); Status("Callback saved 1"); Stats("Saved 2   Points 11");
            Tap(12); Tap(8); Status("Stopped: Run");
            Tap(9); Tap(10); Tap(11); Status("Stopped: Game Run Scene UI");
            Click(view.ToggleLangButton); Status("Nested sign-in blocked"); Stats("B   Epoch");
            Tap(0); Stats("Points 11");
            Tap(6); Tap(2); Tap(7); Status("Stale callback blocked");
            Tap(0); Tap(12); Tap(4); Tap(6); Tap(3);
            Tap(5); Status("owner_changed");
            Tap(7); Status("Stale callback blocked");
            Tap(13); Status("Stopped: Player Game Run");
            Tap(14); Status("Stopped: Player Game Run Scene UI Tx App");
            Tap(15); Stats("A   Epoch 1   Saved 0   Points 0");
            Tap(4); Tap(6); Click(view.MergeButton);
            yield return null;
            Assert.IsTrue(session.IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator SaveLab_Migration_Crc_Rollback_Retry_Reset_AndOwnerIsolation()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var owner = services.Resolve<IPlayerSession>().Current;
            var save = services.Resolve<ISaveService>();
            long sequence = save.GetSequence(SaveBucket.HotProgress);
            yield return null;
            var baseline = view.RenderedStatsText;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            yield return null;
            void Tap(int cell) => Click(view.CellButton(cell));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            Click(view.RewardedAdButton); Message("Host 0 -> 1 verified");
            Click(view.RewardedAdButton); Message("Host 1 -> 2 verified");
            Click(view.RewardedAdButton); Message("Host 2 -> 3 verified");
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Debug.Log("[OrbitMerge] Host slots reloaded 0 -> 1 -> 2 -> 3 without changing player");
            Tap(0); Stats("A v1   Seq 1   Score 10   Stars 0");
            Tap(1); Stats("A v2   Seq 1   Score 10   Stars 1");
            Tap(2); Tap(3); Stats("Seq 2   Score 20   Stars 1");
            Tap(4); Message("Older slot restored"); Stats("Seq 1   Score 10   Stars 1");
            Tap(5); Message("storage_capacity_exceeded"); Stats("Seq 1   Score 10");
            Tap(6); Message("NotCommitted"); Stats("Seq 1   Score 10");
            Tap(7); Stats("LOCK"); Message("Indeterminate");
            Tap(2); Message("Write uncertain");
            Tap(8); Message("Replay Committed"); Stats("Seq 2   Score 20");
            Tap(8); Message("Nothing pending");
            Tap(3); Message("Reloaded"); Stats("Seq 2   Score 20");
            Tap(9); Tap(10); Tap(11); Message("Device 1   Archive 1   Ledger 1");
            Tap(13); Stats("B v2   Seq 0   Score 0"); Message("Device 1   Archive 0   Ledger 0");
            Tap(2); Tap(12); Stats("A v2   Seq 2   Score 20");
            Tap(14); Tap(3); Tap(15); Stats("Score 0"); Message("Device 1   Archive 0   Ledger 1");
            Tap(13); Stats("B v2   Seq 1   Score 10");
            Tap(4); Message("No valid slot"); Stats("Seq 0   Score 0");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.IsTrue(services.Resolve<IPlayerSession>().IsCurrent(owner));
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

        // Match Unity Test Framework's AllocatingGCMemoryConstraint. Mono byte counters can
        // silently return zero. Count allocation events only inside the measured operation.
        private static int Allocations(System.Action operation)
        {
            var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
            try { operation(); }
            finally
            {
                recorder.enabled = false;
                recorder.CollectFromAllThreads();
            }
            return recorder.sampleBlockCount;
        }

        // Registration only. No container resolution, SDK initialization or application startup.
        [Test]
        public void Performance_ModuleRegistration()
        {
            var ctx = new HCGF.Runtime.Settings.RuntimeModuleInstallContext(HcgfPlatforms.Editor, true);
            void Minimal(IServiceRegistrar r) =>
                Manifests._HCGF_Runtime.__HcgfAssemblyManifest.InstallModule_hcgf_runtime_core(r, ctx);
            void Iaa(IServiceRegistrar r)
            {
                Minimal(r);
                Manifests._HCGF_Monetization_Core.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_core(r, ctx);
                Manifests._HCGF_Monetization_Ads.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_ads(r, ctx);
            }
            void Hybrid(IServiceRegistrar r)
            {
                Iaa(r);
                Manifests._HCGF_Network.__HcgfAssemblyManifest.InstallProvider_hcgf_network_unity(r, ctx);
                Manifests._HCGF_Economy.__HcgfAssemblyManifest.InstallModule_hcgf_economy(r, ctx);
                Manifests._HCGF_Online.__HcgfAssemblyManifest.InstallModule_hcgf_online_cloud(r, ctx);
                Manifests._HCGF_Monetization_Purchases.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_iap(r, ctx);
                Manifests._HCGF_Monetization_Opportunities.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_opportunities(r, ctx);
            }
            void Measure(string profile, System.Action<IServiceRegistrar> install)
            {
                var times = new double[100];
                int allocations = 0;
                for (int i = -5; i < times.Length; i++)
                {
                    var registrar = new HCGF.Runtime.DI.VContainerRegistrar(new ContainerBuilder());
                    double start = 0, end = 0;
                    int count = Allocations(() =>
                    {
                        start = Time.realtimeSinceStartupAsDouble;
                        install(registrar);
                        end = Time.realtimeSinceStartupAsDouble;
                    });
                    if (i < 0) continue;
                    times[i] = (end - start) * 1000;
                    allocations += count;
                }
                System.Array.Sort(times);
                Assert.Greater(allocations, 0);
                Debug.Log($"[PERF] {profile} registrationAllocations={allocations/100.0:F2} registrationP95ms={times[94]:F4}");
            }
            Measure("Minimal", Minimal);
            Measure("IAA", Iaa);
            Measure("Hybrid", Hybrid);
        }

        [UnityTest]
        public IEnumerator Performance_HudIdleAndInbox()
        {
            var start = Time.realtimeSinceStartupAsDouble;
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.FirstInteractiveReached; i++) yield return null;
            Assert.IsTrue(boot.FirstInteractiveReached);
            double elapsed = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var timings = root.Container.Resolve<BootTimings>();
            var idle = new HCGF.Runtime.Time.TimerService();
            idle.Tick(0, 0);
            int control = Allocations(() => System.GC.KeepAlive(new byte[65536]));
            Assert.Greater(control, 0, "GC.Alloc calibration failed");
            int idleCount = Allocations(() =>
            {
                for (int i = 0; i < 1000; i++) idle.Tick(.016f, .016f);
            });
            Assert.AreEqual(0, idleCount);
            for (int i = 0; i < 10; i++) yield return null;
            long editorCount = 0;
            // Stop within the same frame. In headless Editor the previous-frame aggregate
            // may be unavailable. Include an allocation in the first interval as a control.
            yield return UniTask.ToCoroutine(async () =>
            {
                var frames = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
                frames.enabled = false;
                frames.FilterToCurrentThread();
                try
                {
                    for (int i = -1; i < 60; i++)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Initialization);
                        frames.enabled = true;
                        if (i < 0) System.GC.KeepAlive(new byte[65536]);
                        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                        frames.enabled = false;
                        if (i < 0) Assert.Greater(frames.sampleBlockCount, 0, "Frame calibration failed");
                        else editorCount += frames.sampleBlockCount;
                    }
                }
                finally
                {
                    frames.enabled = false;
                    frames.CollectFromAllThreads();
                }
            });

            var game = root.Container.Resolve<OrbitMergeUseCase>();
            var save = root.Container.Resolve<ISaveService>();
            Assert.AreEqual(0, game.CreatedLabCount);
            var sequence = save.GetSequence(SaveBucket.HotProgress);
            var board = view.RenderedCells;
            var renders = view.BoardRenderCount;
            Click(view.InboxButton);
            var times = new double[100];
            int allocations = 0;
            double t = 0, end = 0;
            void Inbox()
            {
                t = Time.realtimeSinceStartupAsDouble;
                view.InboxButton.onClick.Invoke();
                end = Time.realtimeSinceStartupAsDouble;
            }
            for (int i = 0; i < times.Length; i++)
            {
                yield return null;
                var previous = view.RenderedStatusText;
                allocations += Allocations(Inbox);
                times[i] = (end - t) * 1000;
                Assert.AreNotEqual(previous, view.RenderedStatusText);
                Assert.AreSame(board, view.RenderedCells);
            }
            Assert.LessOrEqual(allocations, 2000, "Inbox averaged over 20 main-thread GC.Alloc events");
            Assert.AreEqual(renders, view.BoardRenderCount);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.AreEqual(0, game.CreatedLabCount);
            var original = new int[board.Count];
            for (int i = 0; i < board.Count; ++i) original[i] = board[i];
            var modes = new[] { Game.Core.BoardMode.Duel, Game.Core.BoardMode.Memory,
                Game.Core.BoardMode.Cargo, Game.Core.BoardMode.Snake, Game.Core.BoardMode.Pulse };
            for (int i = 0; i < 500; i++)
            {
                game.SelectMode(modes[i % modes.Length]);
                Assert.AreEqual(modes[i % modes.Length], game.CurrentMode);
                game.SelectMode(Game.Core.BoardMode.Merge);
                Assert.AreEqual(Game.Core.BoardMode.Merge, game.CurrentMode);
                if (i % 10 == 0) yield return null;
            }
            CollectionAssert.AreEqual(original, board);
            CollectionAssert.AreEqual(original, view.RenderedCells);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.AreEqual(0, game.CreatedLabCount);
            for (int i = 0; i < 20; ++i)
            {
                game.SelectMode(Game.Core.BoardMode.Rail);
                Assert.AreEqual(1, game.CreatedLabCount);
                game.SelectMode(Game.Core.BoardMode.Merge);
            }
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Debug.Log("[Samples] idleLabs=0 switches=1000 railVisits=20 extraHotCommits=0 inboxBoardRedraws=0");
            System.Array.Sort(times);
            Debug.Log($"[PERF] sceneToHudMs={elapsed:F2} bootHudMs={timings.HudMs} idleTickAllocations={idleCount} calibration={control} editorAllocationsPerFrame={editorCount/60.0:F2} inboxAllocations={allocations/100.0:F2} inboxP95ms={times[94]:F3} inboxP99ms={times[98]:F3}");
        }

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
        public IEnumerator Vault_SwitchPlayers_RestoresLedgerKeysAndRegenAnchor()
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
            Click(view.QueueButton);
            yield return null;
            void Tap(params int[] cells)
            {
                foreach (var cell in cells) Click(view.CellButton(cell));
            }
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);

            Tap(10, 14, 5); // A spends free fuel, holds a key, advances 30s.
            Stats("A   330s   Free 1   Paid 2   Keys 1   Seq 3");
            Click(view.FlushButton);
            Stats("B   330s   Free 3   Paid 2   Keys 0   Seq 1");
            Tap(11, 5, 3); // B spends paid fuel 30s later.
            Status("Recovered 0");
            Tap(2);
            Status("spend   Free 0   Paid -2");
            Click(view.QueueButton);
            Tap(1, 3);
            Status("Recovered 1");
            Stats("A   360s   Free 2   Paid 2   Keys 1");
            Tap(15);
            Status("Expired keys 1");
            Click(view.FlushButton);
            Stats("B   360s   Free 3   Paid 0   Keys 0");
            Tap(5, 3);
            Status("Recovered 1");
            var saved = view.RenderedStatsText;
            Click(view.FlushButton);
            Assert.AreEqual(saved, view.RenderedStatsText);
            Click(view.QueueButton);
            Stats("A   390s   Free 2   Paid 2   Keys 0");
            Tap(0);
            Stats("A   300s   Free 3   Paid 2   Keys 0   Seq 1");
            Click(view.FlushButton);
            Stats("B   300s   Free 3   Paid 2   Keys 0   Seq 1");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Vault_Rollback_Recall_DualSpend_AndExpiry()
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
            Click(view.QueueButton);
            yield return null;
            void Tap(params int[] cells)
            {
                foreach (var cell in cells) Click(view.CellButton(cell));
            }
            void Stats(string text) => StringAssert.Contains(text, view.RenderedStatsText);
            void Status(string text) => StringAssert.Contains(text, view.RenderedStatusText);

            Stats("300s   Free 3   Paid 2   Keys 0   Seq 1");
            Tap(4, 10, 1, 6, 5, 3);
            Stats("300s   Free 1   Paid 2");
            Status("Recovered 0");
            Tap(6, 3, 1, 2);
            Stats("360s   Free 2   Paid 2");
            Status("offline_regen   Free 1   Paid 0");
            // Spending first leaves room for two ticks before the refund, not four.
            Tap(0, 10, 7, 13, 1, 3);
            Stats("600s   Free 3   Paid 0");
            Status("Recovered 0");
            Tap(0, 10, 7, 3, 13, 1, 3);
            Stats("600s   Free 3   Paid 0");
            Status("Recovered 0");
            Tap(0, 7, 13, 1, 3);
            Stats("600s   Free 3   Paid 0");
            Status("Recovered 0");
            Tap(5, 3);
            Status("Recovered 0");
            Tap(5, 3);
            Status("Recovered 1");
            Tap(12);
            Status("Overflow 3");
            Stats("Free 5   Paid 0");
            Tap(0, 8);
            Stats("Free 1   Paid 2");
            string before = view.RenderedStatsText;
            Tap(10);
            Status("Insufficient");
            Assert.AreEqual(before, view.RenderedStatsText);
            Tap(8);
            Stats("Free 0   Paid 1");
            Tap(0, 11, 1);
            Stats("Free 3   Paid 0");
            Tap(0, 9, 2);
            Status("spend   Free 0   Paid -2");
            Tap(14, 14);
            Status("Duplicate key");
            Tap(5, 15);
            Stats("Keys 1");
            Tap(5, 1, 15);
            Status("Expired keys 1");
            Stats("Keys 0");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Forge_Rollback_Stop_Defeat_ThreeWins_AndExit()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.ConsentButton);
            yield return null;

            const int charge = 8, cut = 9, shield = 10, fire = 11;
            void Tap(int i) => Click(view.CellButton(i));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void StartTurn(int a, int b, int c)
            {
                Tap(a); Tap(b); Tap(c); Tap(14);
                StringAssert.StartsWith("Casting", view.RenderedStatusText);
            }
            IEnumerator FinishTurn()
            {
                float until = Time.realtimeSinceStartup + 6;
                while (view.RenderedStatusText.StartsWith("Casting") && Time.realtimeSinceStartup < until)
                    yield return null;
                StringAssert.DoesNotContain("Casting", view.RenderedStatusText);
            }

            const string initial = "Boss 1/3   HP 18   You 8   Energy 1";
            string Label(int index) => view.CellButton(index).GetComponentInChildren<TMPro.TMP_Text>().text;
            void CheckRollback(string message, string first, string second, string third)
            {
                StringAssert.Contains(message, view.RenderedStatusText);
                Stats(initial + "   Block 0");
                Assert.AreEqual("Hit 4", Label(7));
                CollectionAssert.AreEqual(new[] { first, second, third }, new[] { Label(4), Label(5), Label(6) });
            }

            // Fail in each slot. No partial attack, shield or queued counter may survive.
            Stats(initial);
            StartTurn(fire, charge, shield);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Fire", "Charge", "Shield");
            Tap(13);
            StartTurn(shield, fire, charge);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Shield", "Fire", "Charge");
            Tap(13);
            StartTurn(charge, fire, fire);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Charge", "Fire", "Fire");
            Tap(12); Tap(shield);

            // Replay the retained plan. Busy inputs must not enqueue a second turn.
            foreach (var move in new[] { "Charge", "Fire", "Shield" })
            {
                Tap(14);
                float deadline = Time.realtimeSinceStartup + 4;
                string casting = "Casting " + move;
                while (!view.RenderedStatusText.StartsWith(casting) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                StringAssert.StartsWith(casting, view.RenderedStatusText);
                if (move == "Fire") Stats("Energy 3");
                if (move == "Shield") Stats("HP 8   You 8   Energy 0");
                Tap(13); Tap(14); Tap(15);
                yield return FinishTurn();
                CheckRollback("cancelled", "Charge", "Fire", "Shield");
            }
            Tap(13);
            for (int i = 0; i < 2; i++)
            {
                StartTurn(charge, charge, charge);
                yield return FinishTurn();
            }
            StringAssert.Contains("Defeat", view.RenderedStatusText);
            Click(view.MergeButton);
            Stats(initial);
            for (int stage = 1; stage <= 3; stage++)
            {
                StartTurn(charge, fire, shield);
                yield return FinishTurn();
                Stats($"Boss {stage}/3   HP {2 + stage * 6}   You {(stage == 3 ? 7 : 8)}   Energy 0");
                if (stage == 1) StartTurn(charge, charge, fire);
                else
                {
                    if (stage == 2) StartTurn(charge, shield, cut);
                    else StartTurn(charge, charge, shield);
                    yield return FinishTurn();
                    Stats(stage == 2 ? "HP 10   You 5   Energy 1" : "HP 20   You 3   Energy 4");
                    if (stage == 2) StartTurn(charge, fire, shield);
                    else StartTurn(fire, charge, fire);
                }
                yield return FinishTurn();
                StringAssert.Contains("Win! Quest +1", view.RenderedStatusText);
                Assert.IsFalse(view.CellButton(14).IsInteractable());
                Click(view.MergeButton);
            }
            Stats(initial);
            StartTurn(charge, fire, shield);
            Click(view.LiveButton);
            yield return new WaitForSecondsRealtime(1.3f);
            Stats("Quest 3/2   XP 150   Event 3");
        }

        [UnityTest]
        public IEnumerator Beacon_RealFrameTimeout_Pause_Restart_Win_AndExit()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var bridge = root.GetComponent<HCGF.Runtime.Lifecycle.ApplicationLifecycleBridge>();
            var clock = root.Container.Resolve<HCGF.Contracts.Time.ITimerService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            int baseline = clock.ActiveCount;
            Click(view.LiveButton);
            Click(view.InterstitialButton);
            yield return null;
            StringAssert.Contains("Lives 3", view.RenderedStatsText);
            Assert.AreEqual(baseline + 1, clock.ActiveCount);
            var events = root.Container.Resolve<IEventBus>();
            bridge.TreatFocusLossAsPause = true;
            events.Publish(new PlatformVisibilityEvent(true));
            bridge.TriggerPause(true);
            bridge.SendMessage("OnApplicationFocus", false);
            bridge.TriggerPause(false);
            events.Publish(new PlatformVisibilityEvent(false));
            Assert.IsTrue(bridge.IsPaused, "Focus has not returned");
            bridge.SendMessage("OnApplicationFocus", true);
            Assert.IsFalse(bridge.IsPaused);
            events.Publish(new PlatformVisibilityEvent(true));
            bridge.SendMessage("OnApplicationFocus", false);
            bridge.SendMessage("OnApplicationFocus", true);
            Assert.IsTrue(bridge.IsPaused, "SDK still reports hidden");
            events.Publish(new PlatformVisibilityEvent(false));
            Assert.IsFalse(bridge.IsPaused);
            bridge.TreatFocusLossAsPause = false;
            clock.Tick(5, 5);
            StringAssert.Contains("Paused", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(0).IsInteractable());
            Click(view.UndoButton);
            yield return new WaitForSeconds(4.1f);
            StringAssert.Contains("Lives 2", view.RenderedStatsText);
            StringAssert.Contains("Timeout", view.RenderedStatusText);
            Click(view.CellButton(15));
            Click(view.CellButton(15));
            StringAssert.Contains("Signal lost", view.RenderedStatusText);
            Assert.AreEqual(baseline, clock.ActiveCount);
            Click(view.MergeButton);
            Click(view.UndoButton);
            Click(view.MergeButton);
            Assert.AreEqual(baseline + 1, clock.ActiveCount);
            foreach (int cell in new[] {0, 1, 2, 3, 7, 11, 15, 14}) Click(view.CellButton(cell));
            StringAssert.Contains("Signal locked", view.RenderedStatusText);
            StringAssert.Contains("Hits 8/8", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(14).IsInteractable());
            Assert.AreEqual(baseline, clock.ActiveCount);
            Click(view.MergeButton);
            Click(view.LiveButton);
            Assert.AreEqual(baseline, clock.ActiveCount);
            clock.Tick(10, 10);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator PopupProbe_Back_Close_DelayedCompletion_AndReuse()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            var baseline = view.RenderedStatsText;
            GameObject cached = null;
            for (int i = 0; i < 4; i++)
            {
                Click(view.NewsButton);
                yield return null;
                var pendingMask = GameObject.Find("GuideMask");
                Assert.IsNotNull(pendingMask);
                if (i > 0) Assert.AreSame(cached, pendingMask);
                StringAssert.Contains("Opening...", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual(2, ui.OpenCount);
                Click(GameObject.Find(i % 2 == 0 ? "GuideNext" : "GuideSkip").GetComponent<Button>());
                yield return null;
                yield return null;
                yield return null;
                if (i == 0) Assert.IsTrue(pendingMask == null, "First incomplete view was not destroyed");
                else Assert.AreSame(cached, GameObject.Find("GuideMask"));
                cached = GameObject.Find("GuideMask");
                StringAssert.Contains("Duplicate blocked. Open canceled.", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual(2, ui.OpenCount);
                Click(GameObject.Find("GuideNext").GetComponent<Button>());
                yield return null;
                yield return null;
                Assert.AreEqual(1, ui.OpenCount);
                Assert.IsNull(GameObject.Find("GuideMask"));
                Assert.AreEqual(baseline, view.RenderedStatsText);
            }
            Click(view.LiveButton);
            Click(view.RewardedAdButton);
            yield return null;
            Assert.AreSame(cached, GameObject.Find("GuideMask"));
            StringAssert.Contains("01   /   Live Ops", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
            Click(GameObject.Find("GuideSkip").GetComponent<Button>());
            yield return null;
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
        }

        [UnityTest]
        public IEnumerator PopupTour_Priority_Mask_Back_Skip_AndReopen()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.RewardedAdButton);
            yield return null;
            string Text() => GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text;
            var next = GameObject.Find("GuideNext").GetComponent<Button>();
            StringAssert.Contains("01   /   Live Ops", Text());
            Assert.AreEqual(2, ui.OpenCount);
            var hits = new System.Collections.Generic.List<RaycastResult>();
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, view.LiveButton.transform.position)
            };
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.AreEqual("GuideMask", hits[0].gameObject.name);
            Click(next);
            yield return null;
            yield return null;
            StringAssert.Contains("02   /   Config Lab", Text());
            Assert.IsTrue(ui.HandleBackPressed());
            yield return null;
            yield return null;
            StringAssert.Contains("03   /   Sound Lab", Text());
            Click(next);
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
            Assert.IsFalse(ui.HandleBackPressed());
            Click(view.RewardedAdButton);
            yield return null;
            Assert.AreSame(next, GameObject.Find("GuideNext").GetComponent<Button>());
            Click(GameObject.Find("GuideSkip").GetComponent<Button>());
            yield return null;
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
            Assert.IsNull(GameObject.Find("GuideMask"));
            Click(view.LiveButton);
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
        public IEnumerator Network_StalledLoopback_Timeout_And_Cancel_While_Paused()
        {
            if (!Application.isEditor) Assert.Ignore("Editor-only loopback listener");
            // The local server queues connections without responding. All client traffic uses the framework.
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            var scale = Time.timeScale;
            try
            {
                listener.Start();
                var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                var http = new UnityHttpService(DevelopmentBff.EditorOrigin(port), timeoutSeconds: 1, maxGetRetries: 0);
                Time.timeScale = 0;
                var start = Time.realtimeSinceStartupAsDouble;
                var fetch = http.GetAsync("/stall", allowRetry: false);
                while (fetch.Status == UniTaskStatus.Pending && Time.realtimeSinceStartupAsDouble - start < 4)
                    yield return null;
                Assert.IsTrue(listener.Pending(), "Request never reached the loopback listener");
                Assert.AreEqual(UniTaskStatus.Succeeded, fetch.Status);
                var failure = fetch.GetAwaiter().GetResult();
                Assert.AreEqual(0, failure.StatusCode);
                Assert.IsFalse(failure.IsSuccess);
                Assert.IsNotEmpty(failure.Error);
                Assert.That(Time.realtimeSinceStartupAsDouble - start, Is.InRange(0.75, 3.0));

                using (var cancel = new System.Threading.CancellationTokenSource())
                {
                    var pending = http.GetAsync("/cancel", allowRetry: false, ct: cancel.Token);
                    Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
                    cancel.Cancel();
                    for (var i = 0; i < 10 && pending.Status == UniTaskStatus.Pending; i++) yield return null;
                    Assert.AreEqual(UniTaskStatus.Canceled, pending.Status);
                    Assert.Catch<System.OperationCanceledException>(() => pending.GetAwaiter().GetResult());
                }
            }
            finally
            {
                Time.timeScale = scale;
                listener.Stop();
            }
        }

        [UnityTest]
        public IEnumerator LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.UndoButton);
            void Tap(int i) => Click(view.CellButton(i));
            IEnumerator Fetch(bool fail)
            {
                Click(fail ? view.FlushButton : view.QueueButton);
                var limit = Time.realtimeSinceStartup + 12;
                while (view.RenderedStatusText.StartsWith("Fetching") && Time.realtimeSinceStartup < limit)
                    yield return null;
                StringAssert.Contains(fail ? "HTTP 503. Kept previous values." : "BFF applied", view.RenderedStatusText);
            }
            Tap(1);
            yield return Fetch(true);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            Tap(10);
            yield return Fetch(false);
            StringAssert.Contains("Drop 3   go-4", view.RenderedStatsText);
            Tap(11);
            StringAssert.Contains("Drop 4   go-4", view.RenderedStatsText);
            // Polling an unchanged deployment must not erase the previous rollback target.
            yield return Fetch(false);
            yield return Fetch(true);
            Tap(3);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            Tap(3);
            StringAssert.Contains("No previous version", view.RenderedStatusText);
            Click(view.QueueButton);
            Tap(1);
            yield return new WaitForSeconds(.2f);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            yield return Fetch(false);
            Tap(15);
            StringAssert.Contains("Drop in 4", view.RenderedStatsText);
            Tap(12);
            StringAssert.Contains("Drop in 3", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator LocalGoBff_MigrationPreservesConflictingOrders()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var client = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(client);
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(client);
                var run = System.Guid.NewGuid().ToString("N");
                var guest = "com.studio.savelab__memory__guest_" + run;
                var member = "com.studio.savelab__memory__member_" + run;
                const string sku = "gems_500";
                const string store = "wechat_midas";
                var first = await gateway.PrecreateOrderAsync(guest, sku, store, run, default);
                var second = await gateway.PrecreateOrderAsync(member, sku, store, run, default);
                Assert.IsTrue(first.Succeeded && second.Succeeded);
                Assert.AreNotEqual(first.Value, second.Value);
                var result = await cloud.MigrateGuestAsync(guest, member, run, default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, result.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.VerificationFailed, result.Reason);
                var original = await gateway.PollOrderStatusAsync(guest, first.Value, sku, store, default);
                var target = await gateway.PollOrderStatusAsync(member, second.Value, sku, store, default);
                Assert.IsTrue(original.Succeeded && original.Value.IsPendingServerPush);
                Assert.IsTrue(target.Succeeded && target.Value.IsPendingServerPush);
                // A separate, empty test account proves that the failed attempt rolled back the migration ID.
                var clean = member + "_clean";
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, clean, run, default)).Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, clean, run, default)).Succeeded);
                var moved = await gateway.PollOrderStatusAsync(clean, first.Value, sku, store, default);
                Assert.IsTrue(moved.Succeeded && moved.Value.IsPendingServerPush);
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_RetiredGuest_CannotResumeCommerce()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var client = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(client);
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(client);
                var run = System.Guid.NewGuid().ToString("N");
                var guest = new PlatformScope("com.studio.savelab", "memory", PlayerId.Parse("guest_" + run));
                var member = new PlatformScope("com.studio.savelab", "memory", PlayerId.Parse("member_" + run));
                using var staleDevice = new HCGF.Runtime.Lifecycle.PlayerSessionService();
                staleDevice.SignIn(guest, true);
                var rewards = new HCGF.Monetization.Core.Fulfillment.HttpRemoteRewardFulfillmentPort(client, staleDevice);
                const string store = "wechat_midas";
                const string sku = "gems_500";
                var order = await gateway.PrecreateOrderAsync(guest.StorageId, sku, store, "before", default);
                Assert.IsTrue(order.Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest.StorageId, member.StorageId, run, default)).Succeeded);

                // Old device still holds its original session. Never acknowledge or cancel a paid receipt here.
                var reserve = await gateway.PrecreateOrderAsync(guest.StorageId, sku, store, "after", default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, reserve.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.OwnerChanged, reserve.Reason);
                var poll = await gateway.PollOrderStatusAsync(guest.StorageId, order.Value, sku, store, default);
                Assert.IsTrue(poll.IsPendingRecovery && poll.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var receipt = await gateway.VerifyReceiptAsync(guest.StorageId, run, sku, "apple", "mock_" + run, default);
                Assert.IsTrue(receipt.IsPendingRecovery && receipt.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var reward = await rewards.FulfillAuthoritativeAsync(
                    new RewardSpec(new ItemAmount("bonus", 7, AssetAuthority.Authoritative)), "lab", OperationId.Compose("bonus", run));
                Assert.IsTrue(reward.IsPendingRecovery && reward.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var moved = await gateway.PollOrderStatusAsync(member.StorageId, order.Value, sku, store, default);
                Assert.IsTrue(moved.Succeeded && moved.Value.IsPendingServerPush);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest.StorageId, member.StorageId, run, default)).Succeeded);
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_SessionStorageOutage_RetainsTokenAndSave()
        {
            var marker = System.Environment.GetEnvironmentVariable("HCGF_TEST_SESSION_MARKER");
            if (string.IsNullOrEmpty(marker)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"), out var port) && port > 0);
            return UniTask.ToCoroutine(async () =>
            {
                async UniTask Signal(string suffix)
                {
                    var path = marker + suffix;
                    System.IO.File.WriteAllText(path, "ready");
                    var deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + 20;
                    while (!System.IO.File.Exists(path + ".done"))
                    {
                        if (UnityEngine.Time.realtimeSinceStartupAsDouble >= deadline)
                            Assert.Fail("Session fixture timed out " + suffix);
                        await UniTask.Yield();
                    }
                }

                var session = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(port)));
                var cloud = new HttpCloudSaveTransport(session);
                var scope = "session-outage-" + System.Guid.NewGuid().ToString("N");
                var original = await session.EnsureScopeTokenAsync(scope);
                Assert.IsFalse(string.IsNullOrEmpty(original));
                const string payload = "b3JiaXQ=";
                var first = await cloud.PutCasAsync(scope, 0, payload, default);
                Assert.IsTrue(first.Succeeded && first.Value.Succeeded);
                try
                {
                    await Signal(".offline");
                    var read = await session.GetAuthenticatedAsync(scope, "/v1/save", allowRetry: false);
                    var write = await session.PostAuthenticatedAsync(scope, "/v1/save",
                        "{\"expectedVersion\":1,\"payloadBase64\":\"Ag==\"}");
                    Assert.AreEqual(503, read.StatusCode);
                    Assert.AreEqual(503, write.StatusCode);
                }
                finally
                {
                    await Signal(".restore");
                }
                var restored = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(restored.Succeeded);
                Assert.AreEqual(1, restored.Value.Version);
                Assert.AreEqual(payload, restored.Value.PayloadBase64);
                var current = await session.EnsureScopeTokenAsync(scope);
                Assert.IsTrue(original == current, "Storage outage replaced a valid session");
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var session = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(session);
                var scope = "orbit-" + System.Guid.NewGuid().ToString("N");
                Assert.IsTrue((await session.AuthenticateScopeAsync(scope)).Succeeded, "session");
                Assert.IsTrue((await session.FetchServerTimeUtcMsAsync()) > 0, "server time");
                var first = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(first.Succeeded);
                Assert.AreEqual(0, first.Value.Version);
                const string payload = "b3JiaXQ=";
                // A reused header map must never change the account selected by the session.
                var otherToken = await session.EnsureScopeTokenAsync(scope + "-other");
                Assert.IsFalse(string.IsNullOrEmpty(otherToken));
                var staleHeaders = new System.Collections.Generic.Dictionary<string, string>
                    { ["aUtHoRiZaTiOn"] = "Bearer " + otherToken };
                var blocked = await session.PostAuthenticatedAsync(scope, "/v1/save",
                    "{\"expectedVersion\":0,\"payloadBase64\":\"b3JiaXQ=\"}", extraHeaders: staleHeaders);
                Assert.AreEqual(0, blocked.StatusCode);
                Assert.AreEqual("reserved_authorization_header", blocked.Error);
                // An expected version from another device can outlive a cleared bucket.
                // The 409 must still identify the current account and the empty ColdArchive.
                var missing = await cloud.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 2, payload, null, default);
                Assert.IsTrue(missing.Succeeded && missing.Value.Conflict, "Missing bucket conflict");
                Assert.AreEqual(0L, missing.Value.RemoteDocument.Version);
                Assert.IsEmpty(missing.Value.RemoteDocument.PayloadBase64);
                var retried = await cloud.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 0, payload, null, default);
                Assert.IsTrue(retried.Succeeded && retried.Value.Succeeded);
                var archive = await cloud.GetLatestBucketAsync(scope, SaveBucket.ColdArchive, default);
                Assert.IsTrue(archive.Succeeded && archive.Value.Version == 1);
                Assert.AreEqual(payload, archive.Value.PayloadBase64);
                var write = await cloud.PutCasAsync(scope, 0, payload, default);
                Assert.IsTrue(write.Succeeded && write.Value.Succeeded, "CAS");
                Assert.AreEqual(1, write.Value.NewVersion);
                var stale = await cloud.PutCasAsync(scope, 0, "c3RhbGU=", default);
                Assert.IsTrue(stale.Succeeded && stale.Value.Conflict, "expected HTTP 409");
                Assert.AreEqual(payload, stale.Value.RemoteDocument.PayloadBase64);
                var other = await cloud.GetLatestAsync(scope + "-other", default);
                Assert.IsTrue(other.Succeeded);
                Assert.AreEqual(0, other.Value.Version);
                Assert.IsEmpty(other.Value.PayloadBase64);
                var restored = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(restored.Succeeded);
                Assert.AreEqual(payload, restored.Value.PayloadBase64);
                Assert.AreEqual(1, restored.Value.Version);

                var prefix = "com.studio.savelab__memory__";
                var guest = prefix + "guest_" + scope;
                var member = prefix + "member_" + scope;
                var moveId = "move-" + scope;
                Assert.IsTrue((await cloud.PutCasAsync(guest, 0, payload, default)).Value.Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, member, moveId, default)).Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, member, moveId, default)).Succeeded);
                Assert.IsFalse((await cloud.MigrateGuestAsync(guest, member + "_other", moveId, default)).Succeeded);
                var memberData = await cloud.GetLatestAsync(member, default);
                var guestData = await cloud.GetLatestAsync(guest, default);
                Assert.IsTrue(memberData.Succeeded);
                Assert.AreEqual(1L, memberData.Value.Version);
                Assert.AreEqual(payload, memberData.Value.PayloadBase64);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, guestData.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.OwnerChanged, guestData.Reason);

                // Development BFF only. No store SDK, money or webhook is involved.
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(session);
                foreach (var store in new[] { "wechat_midas", "douyin_pay" })
                {
                    var key = scope + "-" + store;
                    var order = await gateway.PrecreateOrderAsync(scope, "gems_500", store, key, default);
                    Assert.IsTrue(order.Succeeded, store);
                    var replay = await gateway.PrecreateOrderAsync(scope, "gems_500", store, key, default);
                    Assert.IsTrue(replay.Succeeded);
                    Assert.AreEqual(order.Value, replay.Value);
                    var mismatch = await gateway.PrecreateOrderAsync(scope, "no_ads_pack", store, key, default);
                    Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, mismatch.Status);
                    var wrongProduct = await gateway.PollOrderStatusAsync(scope, order.Value, "no_ads_pack", store, default);
                    Assert.IsTrue(wrongProduct.IsPendingRecovery && wrongProduct.Value == null);
                    var otherStore = store == "wechat_midas" ? "douyin_pay" : "wechat_midas";
                    var wrongChannel = await gateway.PollOrderStatusAsync(scope, order.Value, "gems_500", otherStore, default);
                    Assert.IsTrue(wrongChannel.IsPendingRecovery && wrongChannel.Value == null);
                    var pending = await gateway.PollOrderStatusAsync(scope, order.Value, "gems_500", store, default);
                    Assert.IsTrue(pending.Succeeded && pending.Value.IsPendingServerPush);
                    Assert.IsNull(pending.Value.Rewards);
                    var foreign = await gateway.PollOrderStatusAsync(scope + "-other", order.Value, default);
                    Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, foreign.Status);
                }
                var empty = await gateway.VerifyReceiptAsync(scope, "empty", "gems_500", "apple", "", default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, empty.Status);
            });
        }

        [Test]
        public void CloudBoard_RejectsLegacyTruncatedTamperedAndOversizedPayloads()
        {
            var board = new Game.Core.OrbitMergeBoard();
            for (int i = 0; i < 100; i++)
            {
                board.TryMergeFirstMatchingPair(out _, out _);
                var frame = OrbitBoardCheckpoint.Encode(board);
                Assert.IsTrue(OrbitBoardCheckpoint.TryRead(frame, out var copy), "tap " + (i + 1));
                Assert.AreEqual(frame, OrbitBoardCheckpoint.Encode(copy));
            }
            var payload = OrbitBoardCheckpoint.Encode(board);
            Assert.IsTrue(OrbitBoardCheckpoint.TryRead(payload, out var restored));
            for (int i = 0; i < 16; i++) Assert.AreEqual(board.GetCell(i), restored.GetCell(i));
            foreach (var invalid in new[] { null, "", payload.Substring(4), payload + "AAAA", new string('!', payload.Length),
                System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("score=30;merges=1")) })
                Assert.IsFalse(OrbitBoardCheckpoint.TryRead(invalid, out _));
            foreach (int offset in new[] { 0, 2, 4, 11, 12, 75 })
            {
                var bytes = System.Convert.FromBase64String(payload);
                bytes[offset] ^= 127;
                Assert.IsFalse(OrbitBoardCheckpoint.TryRead(System.Convert.ToBase64String(bytes), out _));
            }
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

        [UnityTest]
        public IEnumerator StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence()
        {
            var loadOp = SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;

            var scope = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            Assert.IsNotNull(scope, "OrbitMergeLifetimeScope missing from OrbitMergeFlagship.unity");
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Assert.IsNotNull(view, "OrbitMergeHudViewBehaviour missing from OrbitMergeFlagship.unity");

            var boot = scope.Container.Resolve<OrbitMergeBootEntry>();
            var frames = 0;
            while ((!boot.FirstInteractiveReached || !boot.CommercialReadyReached) && frames++ < 120) yield return null;
            Assert.IsTrue(boot.FirstInteractiveReached, "Boot did not reach FirstInteractive");
            Assert.IsTrue(boot.CommercialReadyReached, "Boot did not reach CommercialReady");
            yield return null; // The newly attached HUD needs a rendered frame for GraphicRaycaster.

            var inv = scope.Container.Resolve<IEconomyQueryPort>();
            var ents = scope.Container.Resolve<IEntitlementQuery>();
            var consent = scope.Container.Resolve<IConsentService>();
            var loc = scope.Container.Resolve<ILocalizationService>();
            var catalog = scope.Container.Resolve<IProductCatalog>();
            var purchases = scope.Container.Resolve<IPurchaseService>();

            // 0. ProductCatalog auto-synced from ProductConfig.json + hydrated via DevSimPurchaseChannel
            Assert.IsTrue(catalog.RequireRegisteredProducts, "Strict product validation should be enabled");
            Assert.IsTrue(catalog.TryGetProduct("no_ads_pack", out _), "ProductConfig.json did not populate no_ads_pack");
            var display = catalog.GetDisplayInfo("no_ads_pack");
            Assert.IsTrue(display.IsStoreHydrated && display.DisplayPrice == "$2.99",
                $"Expected hydrated display price $2.99, got hydrated={display.IsStoreHydrated}, price={display.DisplayPrice}");
            var unknownBuy = purchases.PurchaseAsync("unregistered_typo_sku").GetAwaiter().GetResult();
            Assert.AreEqual("unknown_product", unknownBuy.Reason.ToString(), "Strict catalog must reject unknown product");

            Click(view.LiveButton);
            Click(view.CellButton(1));
            StringAssert.Contains("quest_incomplete", view.RenderedStatusText);
            Click(view.CellButton(2));
            StringAssert.Contains("tier_locked", view.RenderedStatusText);
            Click(view.CellButton(13));
            StringAssert.Contains("insufficient_balance", view.RenderedStatusText);
            Click(view.CellButton(8));
            Click(view.CellButton(4));
            StringAssert.Contains("event_not_active", view.RenderedStatusText);
            Click(view.CellButton(9));
            Click(view.LiveButton);

            var dots = scope.Container.Resolve<IRedDotService>();
            Assert.AreEqual(3, dots.GetCount("home"));
            Click(view.InboxButton);
            Click(view.NewsButton);
            Assert.AreEqual(1, dots.GetCount("home"));
            Click(view.InboxButton);
            Assert.AreEqual(0, dots.GetCount("home"));
            Click(view.NewsButton);
            Assert.AreEqual(1, dots.GetCount("home"));
            var haptics = scope.Container.Resolve<IHapticsService>();
            Click(view.StrengthButton);
            Assert.AreEqual(HapticStrength.Strong, haptics.Strength);
            Click(view.VibrationButton);
            Assert.IsFalse(haptics.Enabled);
            Click(view.VibrationButton);
            Assert.IsTrue(haptics.Enabled);

            // 1. Fail-Closed Consent: before explicitly allowing ads, Rewarded Ad is blocked!
            Assert.IsFalse(consent.AllowsThirdPartySdks, "Consent must default Fail-Closed (Unknown)");
            var registry = scope.Container.Resolve<IModuleReadinessRegistry>();
            Assert.AreEqual("runtime_gate_closed", registry.QueryCapability<IRewardedAdService>().Reason);
            Click(view.QueueButton);
            StringAssert.Contains("Event rejected", view.RenderedStatusText);
            Click(view.FlushButton);
            StringAssert.Contains("Local batch: 0", view.RenderedStatusText);
            var coinsBeforeBlockedAd = inv.GetTotal("coins");
            Click(view.RewardedAdButton);
            for (var i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(coinsBeforeBlockedAd, inv.GetTotal("coins"), "Rewarded Ad must be blocked before consent!");

            // 2. Click Merge & Undo via real uGUI buttons (R3 Passive MVP updates TMP_Text!)
            var coinsBeforeMerge = inv.GetTotal("coins");
            Click(view.MergeButton);
            yield return null;
            Assert.Greater(inv.GetTotal("coins"), coinsBeforeMerge, "Merge button did not grant coins");
            StringAssert.Contains("Score:", view.RenderedStatsText);

            Click(view.UndoButton);
            yield return null;
            StringAssert.Contains("Undid", view.RenderedStatusText);

            var alreadyEarned = inv.GetTotal("coins");
            Click(view.MergeButton);
            yield return null;
            Assert.AreEqual(alreadyEarned, inv.GetTotal("coins"), "Undo replay must not mint coins");
            StringAssert.Contains("already rewarded", view.RenderedStatusText);

            var mergeStats = view.RenderedStatsText;
            Click(view.ModeButton);
            yield return null;
            Click(view.CellButton(0));
            Assert.IsFalse(view.CellButton(5).interactable);
            Click(view.CellButton(1));
            Assert.IsFalse(view.CellButton(2).interactable);
            Click(view.CellButton(3));
            StringAssert.Contains("AI wins", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(9).interactable);
            Click(view.MergeButton);
            Assert.IsTrue(view.CellButton(5).interactable, "New round");
            Click(view.ModeButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);
            Assert.AreEqual(alreadyEarned, inv.GetTotal("coins"));

            Click(view.LightsButton);
            Click(view.CellButton(0));
            Click(view.CellButton(10));
            StringAssert.Contains("All lights off", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(0).interactable);
            // Leaving a win without pressing Next Level must not advance the level.
            Click(view.LightsButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);
            Click(view.LightsButton);
            StringAssert.Contains("Level 1", view.RenderedStatsText);
            Click(view.CellButton(0));
            Click(view.CellButton(10));
            Click(view.MergeButton);
            StringAssert.Contains("Level 2", view.RenderedStatsText);
            Click(view.CellButton(1));
            Click(view.MergeButton);
            StringAssert.Contains("Moves: 0", view.RenderedStatsText);

            // Discover the deck through the visible labels, then replay matching pairs.
            Click(view.MemoryButton);
            var positions = new System.Collections.Generic.Dictionary<string, int>();
            var letters = new string[16];
            string Card(int index) => view.CellButton(index).GetComponent<TMPro.TMP_Text>().text;
            for (int i = 0; i < 16; i++)
            {
                Click(view.CellButton(i));
                letters[i] = Card(i);
                Assert.AreNotEqual("?", letters[i]);
                if (!positions.ContainsKey(letters[i])) positions.Add(letters[i], i);
            }
            Assert.AreEqual(8, positions.Count);
            for (int i = 0; i < 16; i++)
            {
                var mate = positions[letters[i]];
                if (mate == i || mate / 2 == i / 2) continue;
                Click(view.CellButton(mate));
                Click(view.CellButton(i));
            }
            StringAssert.Contains("All pairs found", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(0).interactable);
            Click(view.LightsButton);
            StringAssert.Contains("Level 2", view.RenderedStatsText);
            StringAssert.Contains("Moves: 0", view.RenderedStatsText);
            Click(view.MemoryButton);
            StringAssert.Contains("Pairs: 0/8", view.RenderedStatsText);
            for (int i = 0; i < 16; i++) Assert.AreEqual("?", Card(i));
            var changed = false;
            for (int i = 0; i < 16; i++)
            {
                Click(view.CellButton(i));
                changed |= letters[i] != Card(i);
            }
            Assert.IsTrue(changed, "Reopening Memory must use the next deal");
            Click(view.MemoryButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);
            Assert.AreEqual(alreadyEarned, inv.GetTotal("coins"));

            Click(view.LiveButton);
            Click(view.CellButton(15));
            Click(view.CellButton(2));
            Click(view.CellButton(1));
            StringAssert.Contains("Collision!", view.RenderedStatusText);
            Click(view.MergeButton);
            StringAssert.Contains("Reused 2", view.RenderedStatsText);
            foreach (int cell in new[] { 2, 3, 4 }) Click(view.CellButton(cell));
            StringAssert.Contains("Fruit 1/5", view.RenderedStatsText);
            StringAssert.Contains("Reused 3", view.RenderedStatsText);
            foreach (int cell in new[] { 7, 6, 5, 9, 8, 12, 13, 14 }) Click(view.CellButton(cell));
            StringAssert.Contains("Feast complete!", view.RenderedStatusText);
            StringAssert.Contains("Length 7", view.RenderedStatsText);
            Click(view.LiveButton);
            Click(view.LiveButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);

            Click(view.CargoButton);
            yield return null; // Redo replaces Rewarded on the next canvas render.
            Click(view.CellButton(3)); // No row wrap from 4.
            StringAssert.Contains("Steps: 0", view.RenderedStatsText);
            Click(view.CellButton(5));
            Click(view.UndoButton);
            StringAssert.Contains("Redo: yes", view.RenderedStatsText);
            Click(view.CellButton(0));
            StringAssert.Contains("Redo: no", view.RenderedStatsText);
            Click(view.RedoButton);
            StringAssert.Contains("Steps: 1", view.RenderedStatsText);
            Click(view.UndoButton);
            Click(view.CellButton(5));
            Click(view.CellButton(6));
            StringAssert.Contains("Delivered!", view.RenderedStatusText);
            Click(view.UndoButton);
            var afterWin = scope.Container.Resolve<ILiveOps>().Progress;
            Click(view.CellButton(6));
            Assert.AreEqual(afterWin, scope.Container.Resolve<ILiveOps>().Progress);
            Click(view.UndoButton);
            Click(view.RedoButton);
            StringAssert.Contains("Delivered!", view.RenderedStatusText);
            Click(view.MergeButton);
            StringAssert.Contains("Dock 2/2", view.RenderedStatsText);
            Assert.IsFalse(view.UndoButton.interactable);
            foreach (int cell in new[] { 9, 13, 14, 10, 6 }) Click(view.CellButton(cell));
            StringAssert.Contains("Delivered!", view.RenderedStatusText);
            Click(view.CargoButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);

            Click(view.MeteorButton);
            for (var i = 0; i < 6; i++) Click(view.CellButton(15));
            StringAssert.Contains("Impact!", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(12).interactable);
            Click(view.MergeButton);
            foreach (var lane in new[] { 0,0,1, 1,1,2, 2,2,3, 3,3,0 }) Click(view.CellButton(12 + lane));
            StringAssert.Contains("Sector clear!", view.RenderedStatusText);
            Click(view.MergeButton);
            StringAssert.Contains("Sector 2/4", view.RenderedStatsText);
            Click(view.MeteorButton);
            Assert.AreEqual(mergeStats, view.RenderedStatsText);

            yield return null; // Rewarded has been reactivated after Cargo.
            // 3. A stray tap must not authorize SDKs. Back and decline both leave the gate closed.
            var ui = scope.Container.Resolve<IUIService>();
            Click(view.ConsentButton);
            yield return null;
            Assert.IsFalse(consent.AllowsThirdPartySdks, "Opening privacy choices must not grant consent");
            Assert.AreEqual("runtime_gate_closed", registry.QueryCapability<IRewardedAdService>().Reason);
            var staleAllow = GameObject.Find("PrivacyAllow").GetComponent<Button>();
            Assert.IsTrue(ui.HandleBackPressed());
            staleAllow.onClick.Invoke();
            Assert.IsFalse(consent.AllowsThirdPartySdks);
            Assert.IsNull(GameObject.Find("PrivacyMask"));
            Click(view.ConsentButton);
            yield return null;
            Click(GameObject.Find("PrivacyDecline").GetComponent<Button>());
            Assert.AreEqual(ConsentState.Denied, consent.CurrentState);
            Assert.IsFalse(consent.AllowsThirdPartySdks);
            Assert.IsNull(GameObject.Find("PrivacyMask"));
            Click(view.ConsentButton);
            yield return null;
            Assert.IsFalse(consent.AllowsThirdPartySdks);
            Click(GameObject.Find("PrivacyAllow").GetComponent<Button>());
            Assert.AreEqual(ConsentState.GrantedNonPersonalized, consent.CurrentState);
            Assert.IsNull(GameObject.Find("PrivacyMask"));
            Assert.IsTrue(registry.QueryCapability<IRewardedAdService>().IsOperational);

            // A busy save must not keep SDKs enabled or report a durable withdrawal.
            using (scope.Container.Resolve<ISaveService>().BeginBatch(SaveBucket.HotProgress))
                Click(view.ConsentButton);
            StringAssert.Contains("retry Decline", view.RenderedStatusText);
            Assert.IsFalse(consent.AllowsThirdPartySdks);
            Click(view.ConsentButton);
            yield return null;
            Click(GameObject.Find("PrivacyDecline").GetComponent<Button>());
            Assert.IsFalse(((IConsentPersistenceStatus)consent).HasUnsavedDecision);
            Assert.AreEqual(ConsentState.Denied, consent.CurrentState);
            Assert.AreEqual("runtime_gate_closed", registry.QueryCapability<IRewardedAdService>().Reason);
            var revokedBalance = inv.GetTotal("coins");
            Click(view.RewardedAdButton);
            yield return null;
            Assert.AreEqual(revokedBalance, inv.GetTotal("coins"));
            Click(view.ConsentButton);
            yield return null;
            Click(GameObject.Find("PrivacyAllow").GetComponent<Button>());
            Assert.IsTrue(consent.AllowsThirdPartySdks);

            // Simulate a synchronous withdrawal after readiness, just before the provider call.
            var interruptions = new System.Collections.Generic.List<bool>();
            using (scope.Container.Resolve<IEventBus>().Subscribe<AudioInterruptEvent>(evt =>
            {
                interruptions.Add(evt.IsInterrupted);
                if (evt.IsInterrupted) consent.ApplyDecision(ConsentState.Denied);
            }))
            {
                Click(view.RewardedAdButton);
                yield return null;
                CollectionAssert.AreEqual(new[] { true, false }, interruptions);
                StringAssert.Contains("consent_required", view.RenderedStatusText);
                Assert.AreEqual(revokedBalance, inv.GetTotal("coins"));
                Assert.AreEqual("runtime_gate_closed", registry.QueryCapability<IRewardedAdService>().Reason);
            }
            Click(view.ConsentButton);
            yield return null;
            Click(GameObject.Find("PrivacyAllow").GetComponent<Button>());
            Assert.IsTrue(consent.AllowsThirdPartySdks);
            Click(view.QueueButton);
            Click(view.QueueButton);
            StringAssert.Contains("Queued offline", view.RenderedStatusText);
            Click(view.FlushButton);
            StringAssert.Contains("Local batch: 2   Redacted: 2", view.RenderedStatusText);
            Click(view.FlushButton);
            StringAssert.Contains("Local batch: 0   Redacted: 0", view.RenderedStatusText);
            var coinsBeforeRv = inv.GetTotal("coins");
            Click(view.RewardedAdButton);
            for (var i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(coinsBeforeRv + 200, inv.GetTotal("coins"), "Rewarded Ad after consent did not grant +200 coins");

            // 4. Click Buy No-Ads Pack -> grants no_ads entitlement + 100 paid gems!
            var paidBefore = inv.GetBalance("gems").Paid;
            Click(view.BuyNoAdsButton);
            for (var i = 0; i < 10; i++) yield return null;
            Assert.IsTrue(ents.HasEntitlement("no_ads"), "No-Ads entitlement missing after IAP");
            Assert.AreEqual(paidBefore + 100, inv.GetBalance("gems").Paid, "Paid gems missing after IAP");

            var shop = scope.Container.Resolve<OrbitMergeUseCase>();
            yield return UniTask.ToCoroutine(async () =>
            {
                var duplicate = await shop.BuyNoAdsPackAsync();
                Assert.AreEqual("already_owned", duplicate.Reason.ToString());
            });
            Assert.AreEqual(paidBefore + 100, inv.GetBalance("gems").Paid);
            Assert.IsFalse(view.BuyNoAdsButton.interactable);
            Assert.IsTrue(view.RewardedAdButton.interactable);

            // 5. Click Cloud Sync & Language Toggle
            Click(view.CloudSyncButton);
            var deadline = Time.realtimeSinceStartup + 15f;
            while (!view.RenderedStatusText.StartsWith("Cloud sync") && Time.realtimeSinceStartup < deadline)
                yield return null;
            StringAssert.Contains("Cloud synced", view.RenderedStatusText);
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
            {
                var transport = scope.Container.Resolve<ICloudSaveTransport>();
                Assert.IsInstanceOf<HttpCloudSaveTransport>(transport);
                var id = scope.Container.Resolve<IPlayerSession>().Current.Scope.StorageId;
                yield return UniTask.ToCoroutine(async () =>
                {
                    var result = await transport.GetLatestAsync(id, default);
                    Assert.IsTrue(result.Succeeded);
                    Assert.IsTrue(OrbitBoardCheckpoint.TryRead(result.Value.PayloadBase64, out var remote));
                    Assert.AreEqual(30, remote.Score);
                    Assert.AreEqual(1, remote.TotalMerges);
                });
            }

            var langBefore = loc.CurrentLanguage;
            Click(view.ToggleLangButton);
            yield return null;
            Assert.AreNotEqual(langBefore, loc.CurrentLanguage, "Language toggle failed");
            var header = view.transform.Find("HeaderLabel").GetComponent<TMPro.TMP_Text>();
            StringAssert.Contains("金币", header.text);
            foreach (var glyph in "中文金币") Assert.IsTrue(header.font.HasCharacter(glyph), glyph.ToString());

            Assert.IsTrue(Directory.Exists(_saveDir), "Save override was not used");
            // Hit the offline persistence threshold, then replace the entire composition root.
            for (var queued = 0; queued < 16; queued++) Click(view.QueueButton);
            StringAssert.Contains("Queued offline", view.RenderedStatusText);
            var reload = SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            while (!reload.isDone) yield return null;
            var next = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var restarted = next.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !restarted.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(restarted.CommercialReadyReached);
            Assert.AreEqual(HapticStrength.Strong, next.Resolve<IHapticsService>().Strength);
            Assert.AreEqual("zh-CN", next.Resolve<ILocalizationService>().CurrentLanguage);
            var restoredView = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            StringAssert.Contains("金币", restoredView.transform.Find("HeaderLabel").GetComponent<TMPro.TMP_Text>().text);
            // Wait for the reloaded canvas to render before asking its GraphicRaycaster for hits.
            yield return null;
            Click(restoredView.FlushButton);
            StringAssert.Contains("Local batch: 16   Redacted: 16", restoredView.RenderedStatusText);
            Click(restoredView.FlushButton);
            StringAssert.Contains("Local batch: 0   Redacted: 0", restoredView.RenderedStatusText);
            Click(restoredView.ToggleLangButton);
            Assert.AreEqual("en", next.Resolve<ILocalizationService>().CurrentLanguage);
            Assert.IsTrue(next.Resolve<IConsentService>().AllowsThirdPartySdks);
            Assert.IsTrue(next.Resolve<IEntitlementQuery>().HasEntitlement("no_ads"));
            var wallet = next.Resolve<IEconomyQueryPort>();
            Assert.AreEqual(paidBefore + 100, wallet.GetBalance("gems").Paid);
            Assert.AreEqual(coinsBeforeRv + 200, wallet.GetTotal("coins"));

            Assert.IsFalse(restoredView.BuyNoAdsButton.interactable);
            Click(restoredView.LiveButton);
            Assert.IsTrue(restoredView.BuyNoAdsButton.interactable, "Save Lab must remain accessible");
            var live = next.Resolve<ILiveOps>();
            Assert.GreaterOrEqual(live.Score, 2, "Puzzle wins must advance the event");
            Assert.AreEqual(live.Score + 1, live.Progress, "Upcoming run should only count for the quest and pass");
            Assert.AreEqual(50 * live.Progress, live.Points);
            Click(restoredView.CellButton(6));
            StringAssert.Contains("premium_required", restoredView.RenderedStatusText);
            Click(restoredView.CellButton(11));
            Click(restoredView.CellButton(5));
            StringAssert.Contains("event_closed", restoredView.RenderedStatusText);
            Click(restoredView.CellButton(10));
            var start = wallet.GetTotal("coins");
            var energy = wallet.GetTotal("energy");
            var claimsToTest = new[] { 0, 1, 2, 3, 5, 12, 13 };
            foreach (var index in claimsToTest)
            {
                Click(restoredView.CellButton(index));
                StringAssert.Contains(" claimed", restoredView.RenderedStatusText);
            }
            Assert.AreEqual(start + 95, wallet.GetTotal("coins"), "10+20+30+5+40-10");
            Assert.AreEqual(energy + 3, wallet.GetTotal("energy"));
            Assert.AreEqual(1, live.Gifts);
            Assert.AreEqual(1, live.Days);
            Click(restoredView.CloudSyncButton); // Live Ops reuses this slot for Sound Lab.
            void Sound(int cell) => Click(restoredView.CellButton(cell));
            void Counts(int cached, int refs) => StringAssert.Contains($"Cache {cached}   Refs {refs}", restoredView.RenderedStatsText);
            IEnumerator WaitForStatus(OrbitMergeHudViewBehaviour hud, string expected)
            {
                var soundDeadline = Time.realtimeSinceStartupAsDouble + 12;
                while (!hud.RenderedStatusText.Contains(expected) && Time.realtimeSinceStartupAsDouble < soundDeadline)
                {
                    Assert.IsFalse(hud.RenderedStatusText.StartsWith("Sound error"), hud.RenderedStatusText);
                    yield return null;
                }
                StringAssert.Contains(expected, hud.RenderedStatusText);
            }
            Sound(0);
            yield return WaitForStatus(restoredView, "cached without leases");
            Counts(2, 0);
            Sound(8);
            Click(restoredView.ToggleLangButton);
            StringAssert.Contains("Low memory simulated", restoredView.RenderedStatusText);
            Counts(1, 1);
            var consoleGame = next.Resolve<OrbitMergeUseCase>();
            consoleGame.SelectMode(Game.Core.BoardMode.Merge);
            consoleGame.SelectMode(Game.Core.BoardMode.Sound);
            Sound(15);
            StringAssert.Contains("No manual lease", restoredView.RenderedStatusText);
            Counts(1, 0);
            Sound(8);
            yield return WaitForStatus(restoredView, "Holding Pop");
            Counts(1, 1);
            Sound(9);
            Sound(10);
            Counts(0, 0);
            Sound(12);
            StringAssert.Contains("Injected load failure", restoredView.RenderedStatusText);
            Sound(13);
            StringAssert.Contains("Probe ready", restoredView.RenderedStatusText);
            Sound(14);
            StringAssert.Contains("Cancelled before load", restoredView.RenderedStatusText);
            Sound(10);
            Counts(0, 0);
            Sound(1);
            yield return WaitForStatus(restoredView, "Loop requested");
            Sound(2);
            yield return WaitForStatus(restoredView, "Pop requested");
            Counts(2, 2);
            var audioHost = GameObject.Find("[HCGF.AudioHost]");
            Assert.IsNotNull(audioHost);
            var loop = System.Array.Find(audioHost.GetComponents<AudioSource>(), source => source.loop && source.clip != null);
            Assert.IsNotNull(loop);
            Assert.AreEqual("OrbitLoop", loop.clip.name);
            Assert.AreEqual(AudioDataLoadState.Loaded, loop.clip.loadState);
            var bus = next.Resolve<IEventBus>();
            bus.Publish(new AudioInterruptEvent(true));
            Assert.IsTrue(loop.mute);
            Click(restoredView.ToggleLangButton);
            Counts(2, 2);
            bus.Publish(new PlatformVisibilityEvent(true));
            bus.Publish(new AudioInterruptEvent(false));
            Assert.IsTrue(loop.mute, "App is still hidden after the interruption ends");
            bus.Publish(new PlatformVisibilityEvent(false));
            Assert.IsFalse(loop.mute);
            Sound(6);
            Sound(7);
            Assert.AreEqual(.5f, loop.volume);
            Sound(4);
            Sound(5);
            Assert.IsTrue(loop.mute);
            // End the transient sound deterministically before testing idle SFX eviction.
            foreach (var source in audioHost.GetComponents<AudioSource>()) if (!source.loop) source.Stop();
            Click(restoredView.ToggleLangButton);
            Counts(1, 1);
            Assert.AreEqual("OrbitLoop", loop.clip.name);
            Sound(3);
            Counts(1, 0);
            Sound(11);
            Counts(0, 0);
            Assert.IsNull(loop.clip);
            var thirdLoad = SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            while (!thirdLoad.isDone) yield return null;
            var third = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot3 = third.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot3.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot3.CommercialReadyReached);
            yield return null;
            var view3 = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view3.LiveButton);
            foreach (var index in claimsToTest)
            {
                Click(view3.CellButton(index));
                StringAssert.Contains("already claimed", view3.RenderedStatusText);
            }
            Assert.AreEqual(start + 95, third.Resolve<IEconomyQueryPort>().GetTotal("coins"));
            Assert.AreEqual(energy + 3, third.Resolve<IEconomyQueryPort>().GetTotal("energy"));
            Assert.AreEqual(1, third.Resolve<ILiveOps>().Days);
            Assert.AreEqual(1, third.Resolve<ILiveOps>().Gifts);
            Click(view3.CloudSyncButton);
            StringAssert.Contains("Music off   SFX off", view3.RenderedStatsText);
            Click(view3.CellButton(4));
            Click(view3.CellButton(5));
            StringAssert.Contains("Music 50%   SFX 50%", view3.RenderedStatsText);
            Click(view3.CellButton(2));
            yield return WaitForStatus(view3, "Pop requested");
            StringAssert.Contains("Cache 1   Refs 1", view3.RenderedStatsText);
            Click(view3.CellButton(11));
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"))) yield break;
            // A second device has its own disk and session client, but the same BFF player identity.
            _override.Dispose();
            _override = null;
            InstallDevice(Path.Combine(_saveDir, "device-b"));
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var fresh = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot4 = fresh.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot4.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot4.CommercialReadyReached);
            yield return null;
            var device = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var game = fresh.Resolve<OrbitMergeUseCase>();
            var emptyWallet = fresh.Resolve<IEconomyQueryPort>();
            var initialCoins = emptyWallet.GetTotal("coins");
            Assert.AreEqual(0, game.Board.Score);
            void Restore()
            {
                Click(device.LiveButton);
                Click(device.BuyNoAdsButton);
                Click(device.BuyNoAdsButton);
            }
            Restore();
            yield return WaitForStatus(device, "Restored board v1. Score 30.");
            Assert.IsFalse(game.Board.CanUndo);
            Assert.AreEqual(1, game.Board.TotalMerges);
            var expectedBoard = new Game.Core.OrbitMergeBoard();
            expectedBoard.TryMergeFirstMatchingPair(out _, out _);
            for (int i = 0; i < 16; i++) Assert.AreEqual(expectedBoard.GetCell(i), game.Board.GetCell(i));
            Assert.AreEqual(initialCoins, emptyWallet.GetTotal("coins"));
            Assert.AreEqual(0, emptyWallet.GetBalance("gems").Paid);
            Assert.IsFalse(fresh.Resolve<IEntitlementQuery>().HasEntitlement("no_ads"));
            Assert.IsFalse(fresh.Resolve<IConsentService>().AllowsThirdPartySdks);
            Click(device.BuyNoAdsButton);
            yield return WaitForStatus(device, "Board matches v1.");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var reloaded = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot5 = reloaded.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot5.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot5.CommercialReadyReached);
            yield return null;
            device = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            game = reloaded.Resolve<OrbitMergeUseCase>();
            Assert.AreEqual(OrbitBoardCheckpoint.Encode(expectedBoard), OrbitBoardCheckpoint.Encode(game.Board));
            Click(device.MergeButton);
            Assert.AreEqual(60, game.Board.Score);
            Restore();
            yield return WaitForStatus(device, "Local board differs");
            Assert.AreEqual(60, game.Board.Score);
            Click(device.MergeButton);
            Click(device.CloudSyncButton);
            StringAssert.Contains("restore_required", device.RenderedStatusText);
            var readback = reloaded.Resolve<ICloudSaveTransport>();
            var owner = reloaded.Resolve<IPlayerSession>().Current.Scope.StorageId;
            yield return UniTask.ToCoroutine(async () =>
            {
                var current = await readback.GetLatestAsync(owner, default);
                Assert.IsTrue(current.Succeeded);
                Assert.AreEqual(1, current.Value.Version);
                Assert.AreEqual(OrbitBoardCheckpoint.Encode(expectedBoard), current.Value.PayloadBase64);
            });
            // A matching server version may be adopted, but malformed future data must not be.
            yield return UniTask.ToCoroutine(async () =>
            {
                var writer = new CloudSaveSyncService(readback, reloaded.Resolve<IPlayerSession>());
                Assert.IsTrue((await writer.PullAsync()).Succeeded);
                var bad = await writer.PushWithCasAsync("AQID");
                Assert.IsTrue(bad.Succeeded);
                Assert.AreEqual(2, bad.Value);
            });
            Restore();
            yield return WaitForStatus(device, "Invalid or legacy board");
            Assert.AreEqual(60, game.Board.Score);
            Click(device.MergeButton);
            Click(device.CloudSyncButton);
            StringAssert.Contains("restore_required", device.RenderedStatusText);
            yield return UniTask.ToCoroutine(async () =>
            {
                var current = await readback.GetLatestAsync(owner, default);
                Assert.IsTrue(current.Succeeded);
                Assert.AreEqual(2, current.Value.Version);
                Assert.AreEqual("AQID", current.Value.PayloadBase64);
            });
            Debug.Log("[OrbitMerge] BFF board restored on fresh disk, reloaded and protected");
        }
    }
}
