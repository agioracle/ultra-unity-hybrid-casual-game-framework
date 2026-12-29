using System.Collections;
using System.IO;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Contracts.Modules;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Lifecycle;
using HCGF.Online.CloudSave;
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
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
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
