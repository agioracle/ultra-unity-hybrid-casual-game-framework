using Game.Features.Expedition;
using HCGF.Kernel.Identity;
using HCGF.Economy;
using System.Collections;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Runtime.Save;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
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
    }
}
