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
                var runner = go.AddComponent<OrbitMergeFlagshipRunner>();
                await UniTask.Yield();
                Assert.IsTrue(runner.IsInitialized, "Flagship runner failed to initialize.");

                // 1. Merge Board + Quest
                Assert.IsTrue(runner.TryMergeCells(0, 1), "Initial merge failed.");
                Assert.AreEqual(20, runner.BoardScore);
                Assert.IsTrue(runner.TriggerClaimQuest().Succeeded, "Quest claim failed.");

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

                Assert.IsNotNull(HcgfLiveDiagnosticsBridge.QueryOperationTraces);
                Assert.GreaterOrEqual(HcgfLiveDiagnosticsBridge.QueryOperationTraces("").Count, 3);
                Assert.GreaterOrEqual(HcgfLiveDiagnosticsBridge.QueryEconomyLedger().Count, 3);
                Assert.IsTrue(runner.GmCommands.TryInvoke("GrantDebugCoins"));
            }
            finally
            {
                Object.Destroy(go);
            }
        });
    }
}
