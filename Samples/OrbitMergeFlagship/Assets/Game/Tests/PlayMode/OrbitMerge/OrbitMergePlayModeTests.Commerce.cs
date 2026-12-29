using System.Collections;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Privacy;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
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
            Assert.IsFalse(boot.OrderRunActive);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.CloudSyncButton);
            Assert.IsTrue(boot.OrderRunActive);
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
            Assert.IsFalse(boot.OrderRunActive);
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
    }
}
