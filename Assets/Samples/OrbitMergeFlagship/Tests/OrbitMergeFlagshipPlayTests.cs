using System.Collections;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HCGF.Samples.OrbitMergeFlagship.Tests
{
    public sealed class OrbitMergeFlagshipPlayTests
    {
        [UnityTest]
        public IEnumerator FlagshipSample_PlayableUguiRunner_ExercisesAll13CapabilitiesWithZeroErrors() => UniTask.ToCoroutine(async () =>
        {
            var go = new GameObject("FlagshipPlayTestHost");
            try
            {
                // Boot strictly through VContainer OrbitMergeFlagshipLifetimeScope!
                var runner = go.AddComponent<OrbitMergeFlagshipRunner>();
                go.AddComponent<OrbitMergeFlagshipLifetimeScope>();
                await UniTask.Yield();
                await UniTask.Yield();
                Assert.IsTrue(runner.IsInitialized, "Flagship runner failed to initialize via VContainer LifetimeScope.");
                Assert.IsTrue(runner.HudPresenter != null && runner.HudPresenter.IsOpen && runner.Ui.OpenCount >= 1, "Passive MVP HUD presenter not opened via UIService.");
                Assert.IsTrue(runner.Config.IsLoaded, "ConfigService table not loaded.");

                // 1. Merge Board (Grid2D) + Level Clear + Quest + Hero Upgrade
                Assert.IsTrue(runner.TryMergeCells(0, 1), "Initial merge failed.");
                Assert.AreEqual(20, runner.BoardScore);
                Assert.AreEqual(2, runner.CurrentLevel, "Config-driven Level 1 clear should advance to Level 2.");
                Assert.IsTrue(runner.TriggerClaimQuest().Succeeded, "Quest claim failed.");
                Assert.IsTrue(runner.TryUpgradeHero().Succeeded, "Hero upgrade spend failed.");
                Assert.AreEqual(2, runner.HeroUpgradeLevel);

                // 2. Daily Check-In + RedDot clear
                Assert.AreEqual(1, runner.RedDots.GetCount("home"));
                Assert.IsTrue(runner.TriggerDailyCheckIn().Succeeded, "Daily CheckIn failed.");
                Assert.AreEqual(0, runner.RedDots.GetCount("home"));

                // 3. Rewarded Ad (FrozenQuote) + PostRewardedCooldown suppression + Interstitial after cooldown
                var rv = await runner.TriggerRewardedAdAsync();
                Assert.IsTrue(rv.Succeeded, "Rewarded ad failed.");
                var blockedInter = await runner.TriggerInterstitialAsync(advanceCooldown: false);
                Assert.IsFalse(blockedInter.Succeeded, "PostRewardedCooldown should suppress immediate interstitial.");
                var okInter = await runner.TriggerInterstitialAsync(advanceCooldown: true);
                Assert.IsTrue(okInter.Succeeded, "Interstitial after cooldown failed.");

                // 4. IAP no_ads_pack grants entitlement + 100 paid gems and suppresses interstitial
                var iap = await runner.TriggerNoAdsIapAsync();
                Assert.IsTrue(iap.Succeeded);
                Assert.IsTrue(runner.Entitlements.HasEntitlement("no_ads"));
                Assert.AreEqual(100, runner.Inventory.GetBalance("gems").Paid);
                var noAdsInter = await runner.TriggerInterstitialAsync(advanceCooldown: true);
                Assert.IsFalse(noAdsInter.Succeeded, "NoAds entitlement must suppress interstitial.");

                // 5. Offline Energy Regen + Cloud CAS + Localization + Live Studio Diagnostics Bridge + GM command
                Assert.AreEqual(3, runner.TriggerOfflineRegen3Min());
                var cloud = await runner.TriggerCloudSaveCasAsync();
                Assert.IsTrue(cloud.Succeeded && cloud.Value == 1);

                runner.ToggleLanguage();
                Assert.AreEqual("zh-CN", runner.Localization.CurrentLanguage);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Assert.IsNotNull(HcgfLiveDiagnosticsBridge.QueryOperationTraces);
                Assert.GreaterOrEqual(HcgfLiveDiagnosticsBridge.QueryOperationTraces("").Count, 3);
                Assert.GreaterOrEqual(HcgfLiveDiagnosticsBridge.QueryEconomyLedger().Count, 3);
                Assert.IsNotNull(HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace?.Invoke());
#endif
                Assert.IsTrue(runner.GmCommands.TryInvoke("GrantDebugCoins"));
            }
            finally
            {
                Object.Destroy(go);
            }
        });
    }
}
