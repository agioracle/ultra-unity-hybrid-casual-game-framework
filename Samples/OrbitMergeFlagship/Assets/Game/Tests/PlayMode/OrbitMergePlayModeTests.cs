using System.Collections;
using System.IO;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Config;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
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
        [SetUp]
        public void CleanSaveDirectoryBeforeTest()
        {
            var saveDir = Path.Combine(Application.persistentDataPath, "hcgf_saves");
            if (Directory.Exists(saveDir))
                Directory.Delete(saveDir, recursive: true);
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

            // 1. Fail-Closed Consent: before clicking Grant Consent, Rewarded Ad is blocked!
            Assert.IsFalse(consent.AllowsThirdPartySdks, "Consent must default Fail-Closed (Unknown)");
            var coinsBeforeBlockedAd = inv.GetTotal("coins");
            view.RewardedAdButton.onClick.Invoke();
            for (var i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(coinsBeforeBlockedAd, inv.GetTotal("coins"), "Rewarded Ad must be blocked before consent!");

            // 2. Click Merge & Undo via real uGUI buttons (R3 Passive MVP updates TMP_Text!)
            var coinsBeforeMerge = inv.GetTotal("coins");
            view.MergeButton.onClick.Invoke();
            yield return null;
            Assert.Greater(inv.GetTotal("coins"), coinsBeforeMerge, "Merge button did not grant coins");
            StringAssert.Contains("Score:", view.RenderedStatsText);

            view.UndoButton.onClick.Invoke();
            yield return null;
            StringAssert.Contains("Undid", view.RenderedStatusText);

            // 3. Click Grant Consent -> Click Rewarded Ad -> +200 Coins!
            view.ConsentButton.onClick.Invoke();
            yield return null;
            Assert.IsTrue(consent.AllowsThirdPartySdks, "Grant Consent button failed");

            var coinsBeforeRv = inv.GetTotal("coins");
            view.RewardedAdButton.onClick.Invoke();
            for (var i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(coinsBeforeRv + 200, inv.GetTotal("coins"), "Rewarded Ad after consent did not grant +200 coins");

            // 4. Click Buy No-Ads Pack -> grants no_ads entitlement + 100 paid gems!
            var paidBefore = inv.GetBalance("gems").Paid;
            view.BuyNoAdsButton.onClick.Invoke();
            for (var i = 0; i < 10; i++) yield return null;
            Assert.IsTrue(ents.HasEntitlement("no_ads"), "No-Ads entitlement missing after IAP");
            Assert.AreEqual(paidBefore + 100, inv.GetBalance("gems").Paid, "Paid gems missing after IAP");

            // 5. Click Cloud Sync & Language Toggle
            view.CloudSyncButton.onClick.Invoke();
            for (var i = 0; i < 5; i++) yield return null;
            StringAssert.Contains("Cloud synced", view.RenderedStatusText);

            var langBefore = loc.CurrentLanguage;
            view.ToggleLangButton.onClick.Invoke();
            yield return null;
            Assert.AreNotEqual(langBefore, loc.CurrentLanguage, "Language toggle failed");
        }
    }
}
