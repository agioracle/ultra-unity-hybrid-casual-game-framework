using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Analytics;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Consent;
using HCGF.Commerce.Network;
using HCGF.Commerce.Opportunities;
using HCGF.Commerce.Purchases;
using HCGF.Commerce.Simulation;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using Game.Features.BattlePass;
using Game.Features.CheckIn;
using Game.Features.LimitedEvent;
using Game.Features.Offer;
using Game.Features.Quest;
using HCGF.Commerce.Economy;
using HCGF.Contracts.Network;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Debug;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Network;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Runtime.Time;

namespace HCGF.Commerce.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(Opportunities_ReviveMultiOptionEvaluation), Opportunities_ReviveMultiOptionEvaluation);
            Run(nameof(Ads_ExplainableTrace_Cooldown_Cap_NoAds_Banner_And_AudioInterrupt), Ads_ExplainableTrace_Cooldown_Cap_NoAds_Banner_And_AudioInterrupt);
            Run(nameof(Ads_FrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed), Ads_FrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed);
            Run(nameof(IAP_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation), IAP_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation);
            Run(nameof(CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration), CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration);
            Run(nameof(Analytics_Schema_Consent_PiiRedaction_OfflineBuffer_And_FaultIsolation), Analytics_Schema_Consent_PiiRedaction_OfflineBuffer_And_FaultIsolation);
            Run(nameof(Economy_DualLedger_AtomicBundle_CapOverflow_UniqueExpiring_And_OfflineRegen), Economy_DualLedger_AtomicBundle_CapOverflow_UniqueExpiring_And_OfflineRegen);
            Run(nameof(LiveOps_FiveDecoupledKits_StandaloneAndWithOptionalEconomy), LiveOps_FiveDecoupledKits_StandaloneAndWithOptionalEconomy);
            Run(nameof(TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset), TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset);
            Run(nameof(LifecycleScopes_WindowCloseNeverCancelsTransaction_And_RunReset), LifecycleScopes_WindowCloseNeverCancelsTransaction_And_RunReset);
            Run(nameof(Ads_NoviceProtection_PostRewardedCooldown_AttributionFanout_And_LiveFaults), Ads_NoviceProtection_PostRewardedCooldown_AttributionFanout_And_LiveFaults);
            Run(nameof(Ch18FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce), Ch18FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce);
            Run(nameof(HttpBffClient_OverUnityHttpService_Auth_Cas409_FamilyA_FamilyB), HttpBffClient_OverUnityHttpService_Auth_Cas409_FamilyA_FamilyB);
            Run(nameof(Wave2_FailClosedConsent_LocalConsentPersistence_And_AnalyticsAutoFlush), Wave2_FailClosedConsent_LocalConsentPersistence_And_AnalyticsAutoFlush);
            Run(nameof(Wave2_HttpBffClient_StatusSemantics_PerScopeTokens_And_Unescape), Wave2_HttpBffClient_StatusSemantics_PerScopeTokens_And_Unescape);
            Run(nameof(Wave2_PurchaseConcurrencyMutex_AccountSwitchFence_QuoteRetry_And_EconomyIdempotency), Wave2_PurchaseConcurrencyMutex_AccountSwitchFence_QuoteRetry_And_EconomyIdempotency);
            Run(nameof(Wave2_RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration), Wave2_RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration);

            Console.WriteLine($"HCGF Commerce, Economy, LiveOps & Analytics Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Opportunities_ReviveMultiOptionEvaluation()
        {
            var eval = new MonetizationOpportunityEvaluator();
            var opts = new[]
            {
                new OpportunityOption("revive_ad", OfferOptionKind.RewardedAd, "placement_revive"),
                new OpportunityOption("revive_gems", OfferOptionKind.HardCurrency, "gems", costItemId: "gems", costAmount: 20)
            };
            var ctx = new OpportunityContext { OpportunityId = "revive", AdReady = true, GetBalance = _ => 10 };
            var res = eval.EvaluateOptions(ctx, opts);
            Assert(res[0].Eligible && !res[1].Eligible && res[1].Reason == "insufficient_balance", "Revive multi-option evaluation failed");
        }

        private static void Ads_ExplainableTrace_Cooldown_Cap_NoAds_Banner_And_AudioInterrupt()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 1000 };
            var bus = new StructEventBus();
            var interruptLog = new List<bool>();
            using var sub = bus.Subscribe<AudioInterruptEvent>(e => interruptLog.Add(e.IsInterrupted));

            var store = new InMemoryBucketStore();
            var session = SignIn("ad_user");
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var ents = new EntitlementLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, quotes, ents });
            save.LoadForCurrentSession();

            var prov = new FakeAdProvider();
            var policy = new AdPolicyConfig { InterstitialCooldownSeconds = 30, InterstitialMaxPerSession = 2, MinLevelForInterstitial = 3 };
            var ad = new CommercialAdService(prov, save, claims, quotes, ents, consent: new FakeConsent { Allows = true }, clock: clock, eventBus: bus, policy: policy);
            ad.TutorialCompleted = true;

            // Below min level -> rejected with explainable trace
            ad.CurrentPlayerLevel = 1;
            var t1 = ad.EvaluateInterstitial("level_end", "inter_end");
            Assert(!t1.Allowed && t1.Steps.Any(s => s.RuleName == "MinLevel" && !s.Passed), "MinLevel trace rule failed");

            // Valid interstitial succeeds & brackets AudioInterruptEvent true -> false
            ad.CurrentPlayerLevel = 5;
            Assert(ad.TryShowInterstitialAsync("level_end", "inter_end").GetAwaiter().GetResult().Succeeded, "First interstitial failed");
            Assert(interruptLog.Count == 2 && interruptLog[0] && !interruptLog[1], "AudioInterruptEvent bracketing failed");

            // Immediate retry blocked by Cooldown
            var t2 = ad.EvaluateInterstitial("level_end", "inter_end");
            Assert(!t2.Allowed && t2.Steps.Any(s => s.RuleName == "Cooldown" && !s.Passed), "Cooldown rule failed");

            // Advance 31s -> 2nd succeeds -> 3rd blocked by SessionCap
            clock.MonoMs += 31_000;
            Assert(ad.TryShowInterstitialAsync("level_end", "inter_end").GetAwaiter().GetResult().Succeeded, "Second interstitial failed");
            clock.MonoMs += 31_000;
            var t3 = ad.EvaluateInterstitial("level_end", "inter_end");
            Assert(!t3.Allowed && t3.Steps.Any(s => s.RuleName == "SessionCap" && !s.Passed), "SessionCap rule failed");

            // Banner visible before NoAds, suppressed after NoAds entitlement granted
            Assert(ad.TryShowBanner() && ad.IsBannerVisible, "Banner should show before NoAds");
            using (var b = save.BeginBatch(SaveBucket.CommercialLedger))
            {
                ents.Grant(b, "no_ads");
                save.Commit(b);
            }
            Assert(!ad.TryShowBanner() && !ad.IsBannerVisible, "NoAds must suppress banner");
            var tNoAds = ad.EvaluateInterstitial("level_end", "inter_end");
            Assert(!tNoAds.Allowed && tNoAds.Steps.Any(s => s.RuleName == "NoAdsEntitlement" && !s.Passed), "NoAds rule failed");
        }

        private static void Ads_FrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 1000 };
            var store = new InMemoryBucketStore();
            var session = SignIn("quote_user");
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, quotes, inv });
            save.LoadForCurrentSession();

            var tracer = new OperationTracer(clock);
            var prov = new FakeAdProvider();
            var ad = new CommercialAdService(prov, save, claims, quotes, consent: new FakeConsent { Allows = true }, clock: clock, tracer: tracer, fulfillment: new EconomyFulfillmentPort(inv, clock));

            // 1. Quoted rewarded ad: 100 base * 200% + 25 extra = 225 coins frozen BEFORE dispatch
            var op1 = OperationId.Compose("rv", "q1");
            var r1 = ad.ShowQuotedRewardedAsync("rv_double", op1, "coins", 100, multiplierPercent: 200, extraAmount: 25).GetAwaiter().GetResult();
            Assert(r1.Succeeded && inv.GetTotal("coins") == 225, $"Expected 225 coins, got {inv.GetTotal("coins")}");
            Assert(quotes.Find(op1.Value).State == FrozenQuoteState.Fulfilled, "Quote should be Fulfilled");
            Assert(tracer.GetEntries(op1).Count >= 4, "OperationTracer should capture quote_frozen->ad_dispatched->ad_callback->quote_fulfilled");

            // 2. Unconfirmed interruption: provider returns PendingRecovery -> quote honestly marked Unconfirmed, 0 coins granted!
            prov.NextRewardedResult = OperationResult.PendingRecovery(new ErrorCode("sdk_no_receipt"));
            var op2 = OperationId.Compose("rv", "q2");
            var r2 = ad.ShowQuotedRewardedAsync("rv_double", op2, "coins", 500).GetAwaiter().GetResult();
            Assert(r2.IsPendingRecovery && inv.GetTotal("coins") == 225, "Unconfirmed ad must NOT grant coins");
            Assert(quotes.Find(op2.Value).State == FrozenQuoteState.Unconfirmed, "Quote must be honestly marked Unconfirmed");
        }

        private static void IAP_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation()
        {
            var store = new InMemoryBucketStore();
            var session = SignIn("buyer_alice");
            var claims = new LocalClaimLedgerModel();
            var pendingGrants = new CommercialPendingGrantsModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pendingGrants, orders, ents, inv });
            save.LoadForCurrentSession();

            var reconciler = new TwoPhaseCommercialReconciler(save, pendingGrants, claims, new EconomyFulfillmentPort(inv));
            var bff = new FakeBffClient();

            // 1. Protocol Family A (ReceiptPull): grants no_ads + 100 paid gems
            var chanA = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
            var revocations = new List<string>();
            var iapA = new CommercialPurchaseService(chanA, bff, session, save, orders, ents, reconciler,
                new IEntitlementRevocationHandler[] { new RecordingRevocationHandler(revocations) });
            var resA = iapA.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(resA.Succeeded && ents.HasEntitlement("no_ads") && inv.GetBalance("gems").Paid == 100, "Family A purchase failed");

            // 2. Protocol Family B (OrderPrecreatePushPoll): precreates order -> server push pending -> recover succeeds!
            var chanB = new FakePurchaseChannel("wechat_midas", PurchaseProtocolFamily.OrderPrecreatePushPoll);
            bff.FamilyBPendingOnce = true;
            var iapB = new CommercialPurchaseService(chanB, bff, session, save, orders, ents, reconciler);
            var resB1 = iapB.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            Assert(resB1.IsPendingRecovery && inv.GetBalance("gems").Paid == 100, "Family B pending push must wait cleanly");
            var recB = iapB.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(recB.Succeeded && inv.GetBalance("gems").Paid == 600, "Family B recover failed");

            // 3. Owner fencing: switching player mid-checkout returns OwnerChanged & does NOT credit new player!
            chanA.OnCheckoutHook = () => session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("buyer_bob")), true);
            var fenced = iapA.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            Assert(fenced.IsPendingRecovery && fenced.Reason == ErrorCode.OwnerChanged, "Owner fencing failed");

            // 4. Switch back to buyer_alice -> refund revocation revokes entitlement & invokes handler idempotently
            chanA.OnCheckoutHook = null;
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("buyer_alice")), true);
            save.LoadForCurrentSession();
            var revOp = OperationId.Compose("refund", "r1");
            Assert(iapA.ProcessRefundRevocationAsync("no_ads", revOp).GetAwaiter().GetResult().Succeeded, "Refund failed");
            Assert(!ents.HasEntitlement("no_ads") && revocations.Count == 1, "Entitlement revocation failed");
            Assert(iapA.ProcessRefundRevocationAsync("no_ads", revOp).GetAwaiter().GetResult().Succeeded && revocations.Count == 1, "Refund must be idempotent");
        }

        private static void CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration()
        {
            var session = SignIn("cloud_u1");
            var transport = new FakeCloudTransport();
            var cloud = new CloudSyncService(transport, session);

            // Mode A: Pure offline is a clean no-op
            cloud.Mode = DataAuthorityMode.ModeA_PureOffline;
            Assert(cloud.PushWithCasAsync("AQID").GetAwaiter().GetResult().Succeeded && transport.PutCount == 0, "Mode A must not hit network");

            // Mode B: CAS push succeeds v0 -> v1; simulated remote advance to v2 triggers 409; PreferLocalOverwrite resolves to v3
            cloud.Mode = DataAuthorityMode.ModeB_LocalFirstCloudProgress;
            Assert(cloud.PushWithCasAsync("AQID").GetAwaiter().GetResult().Value == 1, "Initial CAS push failed");
            transport.ForceServerVersion(session.Current.Scope.StorageId, 2, "REMOTE");

            var conflict = cloud.PushWithCasAsync("LOCAL", CloudConflictStrategy.KeepRemote).GetAwaiter().GetResult();
            Assert(!conflict.Succeeded && cloud.LastKnownServerVersion == 2, "Expected 409 conflict updating server version");
            var resolved = cloud.PushWithCasAsync("LOCAL", CloudConflictStrategy.PreferLocalOverwrite).GetAwaiter().GetResult();
            Assert(resolved.Succeeded && resolved.Value == 3, "PreferLocalOverwrite CAS retry failed");

            // Cross-platform guest migration forbidden; same-platform allowed
            var wxGuest = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("g1"));
            var appAuth = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("a1"));
            var wxAuth = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("a1"));
            Assert(!cloud.MigrateGuestAccountAsync(wxGuest, appAuth, OperationId.Compose("mig", "1")).GetAwaiter().GetResult().Succeeded,
                "Cross-platform migration must be rejected");
            Assert(cloud.MigrateGuestAccountAsync(wxGuest, wxAuth, OperationId.Compose("mig", "2")).GetAwaiter().GetResult().Succeeded,
                "Same-platform migration must succeed");
        }

        private static void Analytics_Schema_Consent_PiiRedaction_OfflineBuffer_And_FaultIsolation()
        {
            var received = new List<AnalyticsEvent>();
            var sinkErrors = 0;
            var consent = new FakeConsent { Allows = false };
            var pipe = new AnalyticsPipelineService(
                new IAnalyticsSink[] { new ThrowingSink(), new RecordingSink(received) },
                consent,
                offlineBufferCapacity: 8,
                sinkErrorHandler: (_, __) => sinkErrors++);

            // Invalid schema rejected
            Assert(!pipe.Track("Invalid Space Event!") && pipe.RejectedSchemaEvents == 1, "Invalid schema must be rejected");
            // Denied consent drops event
            Assert(!pipe.Track("level_start") && received.Count == 0, "Denied consent must block tracking");

            // Grant consent, go offline -> buffers with PII redacted -> come online & flush -> fault-isolated sink receives it!
            consent.Allows = true;
            pipe.IsOnline = false;
            Assert(pipe.Track("purchase_ok", new AnalyticsProperty("email", "a@b.com"), new AnalyticsProperty("sku", "gems_500")), "Offline buffer failed");
            Assert(pipe.BufferedCount == 1 && received.Count == 0, "Expected 1 buffered event");

            pipe.IsOnline = true;
            Assert(pipe.FlushBuffered() == 1 && received.Count == 1 && sinkErrors == 1, "Flush + fault-isolated fanout failed");
            Assert(received[0].Properties.First(p => p.Key == "email").Value == "[REDACTED]", "PII email must be redacted");
        }

        private static void Economy_DualLedger_AtomicBundle_CapOverflow_UniqueExpiring_And_OfflineRegen()
        {
            var store = new InMemoryBucketStore();
            var session = SignIn("econ_u1");
            var inv = new DualLedgerInventoryModel();
            inv.SetDynamicCap("energy", 10);
            inv.ConfigureOfflineRegen(new RegenResourceConfig("energy", maxCap: 10, intervalMs: 60_000));
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { inv });
            save.LoadForCurrentSession();

            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                // Dual ledger free + paid
                inv.Grant(b, "gems", 30, isPaid: false, "quest", OperationId.Compose("q", "1"), 1000);
                inv.Grant(b, "gems", 50, isPaid: true, "iap:gems", OperationId.Compose("iap", "1"), 1001);
                inv.Grant(b, "coins", 100, isPaid: false, "level", OperationId.Compose("lv", "1"), 1002);

                // SpendOrder.FreeFirst deducts 30 free + 10 paid = 40 total
                var spent = inv.TrySpendBundle(b, new[] { new ItemAmount("gems", 40), new ItemAmount("coins", 60) }, SpendOrder.FreeFirst, "shop", OperationId.Compose("sh", "1"), 1003);
                Assert(spent && inv.GetBalance("gems").Free == 0 && inv.GetBalance("gems").Paid == 40 && inv.GetTotal("coins") == 40, "Dual-ledger bundle spend mismatch");

                // Unaffordable atomic bundle MUST NOT partially deduct coins!
                var failBundle = inv.TrySpendBundle(b, new[] { new ItemAmount("coins", 10), new ItemAmount("gems", 999) }, SpendOrder.FreeFirst, "shop", OperationId.Compose("sh", "2"), 1004);
                Assert(!failBundle && inv.GetTotal("coins") == 40, "Atomic bundle spend leaked partial deduction!");

                // Dynamic cap overflow
                var overflow = inv.Grant(b, "energy", 15, isPaid: false, "gift", OperationId.Compose("g", "1"), 1005, allowOverflow: false);
                Assert(inv.GetTotal("energy") == 10 && overflow == 5, $"Expected energy=10 overflow=5, got {inv.GetTotal("energy")}/{overflow}");

                // Unique & expiring items
                inv.AddUniqueItem(b, "u1", "boost_2x", expiresAtUtcMs: 2000);
                inv.AddUniqueItem(b, "u2", "permanent_skin", expiresAtUtcMs: 0);
                Assert(inv.PruneExpiredUniqueItems(b, 2500) == 1 && inv.UniqueItems.Count == 1, "Expired unique item prune failed");

                // Offline regen: spend 4 energy -> 6 remaining; advance 3 min -> +3 energy = 9
                inv.TrySpendBundle(b, new[] { new ItemAmount("energy", 4) }, SpendOrder.FreeFirst, "play", OperationId.Compose("p", "1"), 10_000);
                inv.SyncOfflineRegen(b, "energy", 10_000);
                var gained = inv.SyncOfflineRegen(b, "energy", 190_000);
                Assert(gained == 3 && inv.GetTotal("energy") == 9, $"Offline regen failed: gained={gained}, total={inv.GetTotal("energy")}");

                Assert(save.Commit(b).Succeeded, "Economy commit failed");
            }

            Assert(inv.LedgerCount >= 5, "Economy ledger trail missing entries");
        }

        private static void LiveOps_FiveDecoupledKits_StandaloneAndWithOptionalEconomy()
        {
            var clock = new FakeClock { UtcMs = 86_400_000L * 10 };
            var store = new InMemoryBucketStore();
            var session = SignIn("liveops_u1");
            var claims = new LocalClaimLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var checkInModel = new CheckInSaveModel();
            var questModel = new QuestSaveModel();
            var offerModel = new OfferSaveModel();
            var eventModel = new LimitedEventSaveModel();
            var bpModel = new OfficialBattlePassModel();

            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, inv, checkInModel, questModel, offerModel, eventModel, bpModel });
            save.LoadForCurrentSession();

            // 1. Standalone (NO Economy fulfillment port): CheckIn & Quest work cleanly with null fulfillment!
            var checkInStandalone = new CheckInService(checkInModel, save, claims, clock, optionalFulfillment: null);
            Assert(checkInStandalone.ClaimToday(RewardSpec.Local("coins", 100), OperationId.Compose("ci", "d1")).Succeeded && checkInStandalone.ClaimedDays == 1, "Standalone CheckIn failed");
            Assert(!checkInStandalone.CanClaimToday(), "Second check-in same day must be blocked");

            // 2. With optional Economy fulfillment port: Quest, Offer, LimitedEvent, BattlePass all grant atomically!
            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var quest = new QuestService(questModel, save, claims, fulfill);
            quest.AddProgress("q_merge_10", 10);
            Assert(quest.Claim("q_merge_10", 10, RewardSpec.Local("coins", 50), OperationId.Compose("q", "c1")).Succeeded, "Quest claim failed");

            var window = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 10_000);
            var offer = new OfferService(offerModel, save, claims, clock, fulfill);
            Assert(offer.RedeemOffer("offer_starter", window, 1, RewardSpec.Local("coins", 200), OperationId.Compose("of", "1")).Succeeded, "Offer redeem failed");
            Assert(!offer.IsOfferAvailable("offer_starter", window, 1), "Offer purchase cap failed");

            var ev = new LimitedEventService(eventModel, save, claims, clock, fulfill);
            Assert(ev.RecordScore("ev_summer", window, 300).Succeeded, "Event score failed");
            Assert(ev.ClaimMilestone("ev_summer", window, 5000, 250, RewardSpec.Local("coins", 150), OperationId.Compose("ev", "m1")).Succeeded, "Event claim failed");

            var bp = new OfficialBattlePassService(bpModel, save, claims, fulfill);
            bp.AddPoints(150);
            bp.UnlockPremium();
            Assert(bp.ClaimTier(1, premiumTrack: true, RewardSpec.Local("coins", 300), OperationId.Compose("bp", "p1")).Succeeded, "BattlePass premium claim failed");

            Assert(inv.GetTotal("coins") == 700, $"Expected 50+200+150+300=700 coins, got {inv.GetTotal("coins")}");
        }

        private static void TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset()
        {
            var rawClock = new FakeClock { UtcMs = 1_700_000_500_000L, MonoMs = 10_000L };
            var faults = new RuntimeSimulationFaultSource();
            var trusted = new TrustedClockService(rawClock, _ => UniTask.FromResult<long?>(1_700_001_000_000L), faults);

            Assert(trusted.TrustState == ClockTrustState.LocalUnverified, "Initial state should be LocalUnverified");
            // Tamper local wall-clock backwards by 10 minutes -> must flag RollbackDetected and refuse to move backwards!
            rawClock.UtcMs -= 600_000L;
            var clamped = trusted.UtcNowMilliseconds;
            Assert(trusted.TrustState == ClockTrustState.RollbackDetected && clamped == 1_700_000_500_000L,
                "Wall-clock rollback must be detected and clamped");

            // Anchor to server UTC -> computes serverUtc + monotonic elapsed, immune to further wall-clock tampering!
            Assert(trusted.RefreshServerAnchorAsync().GetAwaiter().GetResult(), "Server anchor refresh failed");
            Assert(trusted.TrustState == ClockTrustState.ServerAnchored, "Should be ServerAnchored");
            rawClock.MonoMs += 5_000L;
            rawClock.UtcMs = 1_000L; // extreme local clock tamper
            Assert(trusted.UtcNowMilliseconds == 1_700_001_005_000L, "ServerAnchored clock must advance purely by monotonic delta");

            // Dev fault ClockOffsetMs shifts trusted time for time-travel testing
            faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 86_400_000L));
            Assert(trusted.UtcNowMilliseconds == 1_700_087_405_000L, "ClockOffsetMs did not shift trusted UTC");
        }

        private static void LifecycleScopes_WindowCloseNeverCancelsTransaction_And_RunReset()
        {
            using var reg = new LifecycleScopeRegistry();
            var runDisposed = 0;
            var txDisposed = 0;
            var runTok1 = reg.RunScope.Token;
            reg.RunScope.Track(new ActionDisposable(() => runDisposed++));

            using var windowScope = new ManagedLifetimeScope(LifetimeScopeKind.Window, "shop_window");
            using var txScope = new ManagedLifetimeScope(LifetimeScopeKind.Transaction, "iap_tx_1");
            txScope.Track(new ActionDisposable(() => txDisposed++));

            // Closing Window cancels WindowScope ONLY; TransactionScope stays alive!
            windowScope.Dispose();
            Assert(windowScope.Token.IsCancellationRequested && !txScope.Token.IsCancellationRequested && txDisposed == 0,
                "Closing a Window must NEVER cancel an active commercial Transaction!");

            // Starting a new Run cancels & disposes previous RunScope deterministically
            reg.BeginNewRun();
            Assert(runTok1.IsCancellationRequested && runDisposed == 1 && !reg.RunScope.Token.IsCancellationRequested,
                "BeginNewRun must cancel & dispose prior RunScope");
        }

        private static void Ads_NoviceProtection_PostRewardedCooldown_AttributionFanout_And_LiveFaults()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 10_000L };
            var faults = new RuntimeSimulationFaultSource();
            var store = new InMemoryBucketStore();
            var session = SignIn("ads_batch_a");
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, quotes, inv });
            save.LoadForCurrentSession();

            var simProv = new DevSimAdMediationProvider(faults);
            var attr = new RecordingAttribution();
            var policy = new AdPolicyConfig
            {
                MinLevelForInterstitial = 1,
                RequireTutorialCompleted = true,
                InterstitialCooldownSeconds = 10,
                PostRewardedCooldownSeconds = 60
            };
            using var ads = new CommercialAdService(
                simProv, save, claims, quotes,
                consent: new FakeConsent { Allows = true },
                clock: clock, policy: policy,
                fulfillment: new EconomyFulfillmentPort(inv, clock),
                attributions: new IAttributionProvider[] { attr }, faults: faults);

            // 1. Novice protection blocks interstitial until TutorialCompleted = true
            ads.TutorialCompleted = false;
            var nov = ads.EvaluateInterstitial("lvl_end", "inter_1");
            Assert(!nov.Allowed && nov.Steps.Any(s => s.RuleName == "TutorialCompleted" && !s.Passed), "TutorialCompleted novice protection failed");

            // 2. Complete tutorial, watch a Rewarded Ad -> forwards revenue to IAttributionProvider AND starts PostRewardedCooldown!
            ads.TutorialCompleted = true;
            var rv = ads.ShowQuotedRewardedAsync("rv_bonus", OperationId.Compose("rv", "a1"), "coins", 50).GetAwaiter().GetResult();
            Assert(rv.Succeeded && inv.GetTotal("coins") == 50 && attr.AdRevenues.Count == 1,
                "DevSim rewarded ad or Attribution revenue fanout failed");

            var postRv = ads.EvaluateInterstitial("lvl_end", "inter_1");
            Assert(!postRv.Allowed && postRv.Steps.Any(s => s.RuleName == "PostRewardedCooldown" && !s.Passed),
                "PostRewardedCooldown failed to suppress interstitial after rewarded ad");

            // 3. Advance past PostRewardedCooldown, enable SimulateOffline -> blocked by live ISimulationFaultSource!
            clock.MonoMs += 65_000L;
            faults.SetSnapshot(new SimulationFaultSnapshot(true, 0, false, false, false, 0));
            var off = ads.EvaluateInterstitial("lvl_end", "inter_1");
            Assert(!off.Allowed && off.Steps.Any(s => s.RuleName == "ProviderReadiness" && !s.Passed),
                "Live ISimulationFaultSource.SimulateOffline did not block interstitial");
        }

        private static void Ch18FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce()
        {
            // Original Ch 18 Fault Playbook:
            // Purchase -> Server fulfills -> Client response lost -> Crash/Reload -> Switch to Player B -> Switch back to Player A -> RecoverPendingAsync
            // Assertions: Dispatched ONCE, Granted ONCE to Player A, Player B balance == 0, order acknowledged!
            var store = new InMemoryBucketStore();
            var faults = new RuntimeSimulationFaultSource();
            var bff = new FakeBffClient();
            var chan = new DevSimPurchaseChannel(faults);

            PlayerSessionService MakeSession(string playerId)
            {
                var s = new PlayerSessionService();
                s.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse(playerId)), true);
                return s;
            }

            (CommercialPurchaseService iap, DualLedgerInventoryModel inv, ShardedSaveService save) BootProcess(PlayerSessionService sess)
            {
                var claims = new LocalClaimLedgerModel();
                var pending = new CommercialPendingGrantsModel();
                var orders = new PendingOrderLedgerModel();
                var ents = new EntitlementLedgerModel();
                var inv = new DualLedgerInventoryModel();
                var save = new ShardedSaveService(store, sess, new ISaveableModel[] { claims, pending, orders, ents, inv });
                save.LoadForCurrentSession();
                var rec = new TwoPhaseCommercialReconciler(save, pending, claims, new EconomyFulfillmentPort(inv));
                var iap = new CommercialPurchaseService(chan, bff, sess, save, orders, ents, rec, faults: faults);
                return (iap, inv, save);
            }

            var report = SimulationScenarioRunner.Run("Ch18_PurchaseResponseLost_AccountSwitch_Recovery", faults, new[]
            {
                new SimulationStep(
                    "1. Player A purchases while response/ack drops (ForceBff503 during ack)",
                    f => chan.SimulateResponseLostAfterStoreSuccess = true,
                    () =>
                    {
                        var sessA = MakeSession("playbook_A");
                        var (iapA, invA, _) = BootProcess(sessA);
                        var res = iapA.PurchaseAsync("gems_500").GetAwaiter().GetResult();
                        // Checkout dispatched once; grant fulfilled locally & queued, ack returned PendingRecovery!
                        return chan.DispatchCount == 1 && res.IsPendingRecovery && invA.GetBalance("gems").Paid == 100;
                    }),
                new SimulationStep(
                    "2. Crash/Reload as Player B -> RecoverPendingAsync MUST NOT leak A's grant to B",
                    f => chan.SimulateResponseLostAfterStoreSuccess = false,
                    () =>
                    {
                        var sessB = MakeSession("playbook_B");
                        var (iapB, invB, _) = BootProcess(sessB);
                        iapB.RecoverPendingAsync().GetAwaiter().GetResult();
                        return invB.GetBalance("gems").Paid == 0;
                    }),
                new SimulationStep(
                    "3. Switch back to Player A -> RecoverPendingAsync completes ack idempotently with ZERO double grant",
                    null,
                    () =>
                    {
                        var sessA2 = MakeSession("playbook_A");
                        var (iapA2, invA2, _) = BootProcess(sessA2);
                        var rec = iapA2.RecoverPendingAsync().GetAwaiter().GetResult();
                        // Replay RecoverPendingAsync a second time -> STILL 100 paid gems, ZERO extra dispatches!
                        iapA2.RecoverPendingAsync().GetAwaiter().GetResult();
                        return rec.Succeeded && chan.DispatchCount == 1 && invA2.GetBalance("gems").Paid == 100;
                    })
            });
            Assert(report.Succeeded, "Ch 18 Fault Playbook failed: " + string.Join("; ", report.FailureMessages));
        }

        private static void HttpBffClient_OverUnityHttpService_Auth_Cas409_FamilyA_FamilyB()
        {
            var transport = new GoBffProtocolTransport();
            var http = new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 1,
                backoffDelay: (_, __) => UniTask.CompletedTask);
            var client = new HttpBffClient(http);
            var scope = "com.studio.ultra|app|http_u1";

            // 1. Auth + Cloud CAS Put v0->v1 + 409 conflict on stale v0 + GetLatest
            var put1 = client.PutCasAsync(scope, 0, "UEFZMQ==", CancellationToken.None).GetAwaiter().GetResult();
            Assert(put1.Succeeded && put1.Value.Succeeded && put1.Value.NewVersion == 1, "HttpBffClient PutCas v0->v1 failed");

            var conflict = client.PutCasAsync(scope, 0, "U1RBTEU=", CancellationToken.None).GetAwaiter().GetResult();
            Assert(conflict.Succeeded && conflict.Value.Conflict && conflict.Value.RemoteDocument.Version == 1, "HttpBffClient 409 conflict parse failed");

            var latest = client.GetLatestAsync(scope, CancellationToken.None).GetAwaiter().GetResult();
            Assert(latest.Succeeded && latest.Value.Version == 1 && latest.Value.PayloadBase64 == "UEFZMQ==", "HttpBffClient GetLatest failed");

            // 2. Family A verify receipt -> PAID + no_ads + 100 gems
            var fa = client.VerifyReceiptAsync(scope, "local_1", "no_ads_pack", "rcpt_http_1", CancellationToken.None).GetAwaiter().GetResult();
            Assert(fa.Succeeded && fa.Value.EntitlementId == "no_ads" && fa.Value.LocalRewards.Items[0].Amount == 100, "HttpBffClient Family A failed");

            // 3. Family B precreate -> PENDING poll -> server push -> PAID poll
            var pre = client.PrecreateOrderAsync(scope, "gems_500", "wechat_midas", CancellationToken.None).GetAwaiter().GetResult();
            Assert(pre.Succeeded && !string.IsNullOrEmpty(pre.Value), "HttpBffClient Family B precreate failed");
            var pollPending = client.PollOrderStatusAsync(scope, pre.Value, CancellationToken.None).GetAwaiter().GetResult();
            Assert(pollPending.Succeeded && pollPending.Value.IsPendingServerPush, "Expected PENDING before webhook push");
            transport.ConfirmOrder(pre.Value);
            var pollPaid = client.PollOrderStatusAsync(scope, pre.Value, CancellationToken.None).GetAwaiter().GetResult();
            Assert(pollPaid.Succeeded && !pollPaid.Value.IsPendingServerPush && pollPaid.Value.LocalRewards.Items[0].Amount == 500, "Expected PAID 500 gems after push");
        }

        private static void Wave2_FailClosedConsent_LocalConsentPersistence_And_AnalyticsAutoFlush()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 5_000L };
            var store = new InMemoryBucketStore();
            var session = SignIn("consent_u1");
            var bus = new StructEventBus();
            var consentPrefs = new ConsentPrefsModel();
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefs, claims, quotes, inv });
            save.LoadForCurrentSession();

            // 1. Null consent is STRICT Fail-Closed on BOTH CommercialAdService and AnalyticsPipelineService
            var adNullConsent = new CommercialAdService(new FakeAdProvider(), save, claims, quotes, consent: null, clock: clock);
            adNullConsent.TutorialCompleted = true;
            adNullConsent.CurrentPlayerLevel = 10;
            Assert(!adNullConsent.EvaluateInterstitial("end", "inter").Allowed, "Null consent must block interstitial");
            Assert(!adNullConsent.TryShowBanner(), "Null consent must block banner");
            Assert(!adNullConsent.ShowQuotedRewardedAsync("rv", OperationId.Compose("rv", "nullc"), "coins", 10).GetAwaiter().GetResult().Succeeded,
                "Null consent must block rewarded ad");

            var recEvents = new List<AnalyticsEvent>();
            var pipeNull = new AnalyticsPipelineService(new IAnalyticsSink[] { new RecordingSink(recEvents) }, consent: null);
            Assert(!pipeNull.Track("level_start") && recEvents.Count == 0, "Null consent must block analytics");

            // 2. LocalConsentService defaults Unknown (Fail-Closed), persists GrantedNonPersonalized in Prefs across reload!
            var localConsent = new LocalConsentService(consentPrefs, save);
            Assert(localConsent.CurrentState == ConsentState.Unknown && !localConsent.AllowsThirdPartySdks, "LocalConsentService must default to Unknown/false");
            localConsent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            Assert(localConsent.AllowsThirdPartySdks, "GrantedNonPersonalized must allow third-party SDKs");

            var consentPrefsReload = new ConsentPrefsModel();
            var saveReload = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefsReload });
            saveReload.LoadForCurrentSession();
            var localConsentReload = new LocalConsentService(consentPrefsReload, saveReload);
            Assert(localConsentReload.CurrentState == ConsentState.GrantedNonPersonalized && localConsentReload.AllowsThirdPartySdks,
                "Consent decision did not persist in SaveBucket.Prefs");

            // 3. Analytics: online all-sink failure falls back to offline buffer; AppPauseEvent auto-flushes!
            var failOnce = true;
            var flakySink = new ConditionalSink(() => failOnce, recEvents);
            using var pipe = new AnalyticsPipelineService(new IAnalyticsSink[] { flakySink }, localConsentReload, eventBus: bus);
            Assert(pipe.Track("level_end", new AnalyticsProperty("msg", "line1\r\nline2")), "Track failed");
            Assert(pipe.BufferedCount == 1 && recEvents.Count == 0, "All-sink online failure must buffer event for retry");
            failOnce = false;
            bus.Publish(new AppPauseEvent(true));
            Assert(pipe.BufferedCount == 0 && recEvents.Count == 1, "AppPauseEvent must auto-flush buffered analytics");
        }

        private static void Wave2_HttpBffClient_StatusSemantics_PerScopeTokens_And_Unescape()
        {
            var statusToReturn = 401;
            var seenAuthByScope = new Dictionary<string, string>(StringComparer.Ordinal);
            var transport = new StubHttpTransport(req =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(req.JsonBody ?? "", "\"scopeId\":\"([^\"]+)\"");
                    var sc = m.Groups[1].Value;
                    return new HttpResponse(200, "{\"token\":\"tok_" + sc + "\",\"scopeId\":\"" + sc + "\"}");
                }
                if (req.Url.EndsWith("/v1/iap/verify-receipt", StringComparison.Ordinal))
                {
                    return new HttpResponse(statusToReturn, "{\"error\":\"transient\"}", statusToReturn.ToString());
                }
                if (req.Url.EndsWith("/v1/save", StringComparison.Ordinal) && req.Method == "GET")
                {
                    req.Headers.TryGetValue("Authorization", out var auth);
                    var sc = auth?.Replace("Bearer tok_", "") ?? "";
                    seenAuthByScope[sc] = auth ?? "";
                    return new HttpResponse(200, "{\"scopeId\":\"" + sc + "\",\"version\":1,\"payloadBase64\":\"a\\\"b\\\\c\"}");
                }
                return new HttpResponse(404, "{}", "404");
            });

            var http = new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 0);
            var client = new HttpBffClient(http);

            // 401 / 408 / 429 must map to PendingRecovery (NEVER permanent Failure!)
            foreach (var code in new[] { 401, 408, 429, 503 })
            {
                statusToReturn = code;
                var vr = client.VerifyReceiptAsync("sA", "ord1", "gems_500", "rcpt1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(vr.IsPendingRecovery, $"HTTP {code} must return PendingRecovery, got {vr.Status}");
            }

            // Per-scope tokens must NOT clobber each other across interleaved scopes, and ExtractStr must unescape \" and \\
            var gA = client.GetLatestAsync("scope_A", CancellationToken.None).GetAwaiter().GetResult();
            var gB = client.GetLatestAsync("scope_B", CancellationToken.None).GetAwaiter().GetResult();
            var gA2 = client.GetLatestAsync("scope_A", CancellationToken.None).GetAwaiter().GetResult();
            Assert(gA.Succeeded && gB.Succeeded && gA2.Succeeded, "Per-scope GET failed");
            Assert(seenAuthByScope["scope_A"] == "Bearer tok_scope_A" && seenAuthByScope["scope_B"] == "Bearer tok_scope_B",
                "Per-scope Bearer tokens leaked or collided!");
            Assert(gA.Value.PayloadBase64 == "a\"b\\c", "ExtractStr JSON unescape failed: " + gA.Value.PayloadBase64);
        }

        private static void Wave2_PurchaseConcurrencyMutex_AccountSwitchFence_QuoteRetry_And_EconomyIdempotency()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 10_000L };
            var store = new InMemoryBucketStore();
            var session = SignIn("w2_u1");
            var claims = new LocalClaimLedgerModel();
            var pending = new CommercialPendingGrantsModel();
            var quotes = new FrozenQuoteLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, orders, ents, inv });
            save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var reconciler = new TwoPhaseCommercialReconciler(save, pending, claims, fulfill);

            // 1. FrozenQuote: Cancelled can be retried cleanly with same opId; Unconfirmed never pruned past 32
            var adProv = new FakeAdProvider { NextRewardedResult = OperationResult.Cancelled("user_closed") };
            var ads = new CommercialAdService(adProv, save, claims, quotes, ents, consent: new FakeConsent { Allows = true }, clock: clock, fulfillment: fulfill);
            var retryOp = OperationId.Compose("rv", "retry_same_op");
            var firstAttempt = ads.ShowQuotedRewardedAsync("rv_slot", retryOp, "coins", 75).GetAwaiter().GetResult();
            Assert(firstAttempt.IsCancelled && inv.GetTotal("coins") == 0, "Cancelled ad should not grant");
            adProv.NextRewardedResult = OperationResult.Completed("ok");
            var retryAttempt = ads.ShowQuotedRewardedAsync("rv_slot", retryOp, "coins", 75).GetAwaiter().GetResult();
            Assert(retryAttempt.Succeeded && inv.GetTotal("coins") == 75, "Retry of cancelled FrozenQuote failed");

            // 2. Concurrent PurchaseAsync / RecoverPendingAsync mutex blocks double entry
            var gate = new UniTaskCompletionSource<OperationResult<string>>();
            var gatedChan = new GatedPurchaseChannel(gate);
            var iap = new CommercialPurchaseService(gatedChan, new FakeBffClient(), session, save, orders, ents, reconciler);
            var task1 = iap.PurchaseAsync("no_ads_pack");
            var concurrentPurchase = iap.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            var concurrentRecover = iap.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(!concurrentPurchase.Succeeded && concurrentPurchase.Reason == ErrorCode.Busy &&
                   !concurrentRecover.Succeeded && concurrentRecover.Reason == ErrorCode.Busy,
                "Concurrent PurchaseAsync/RecoverPendingAsync must be serialized by mutex");
            gate.TrySetResult(OperationResult<string>.Completed("tok_gated"));
            Assert(task1.GetAwaiter().GetResult().Succeeded, "First gated purchase should complete");

            // 3. EconomyService TrySpend & ClawbackPaid idempotency via LocalClaimLedger + DualLedgerInventoryModel no-dirty on unaffordable regen
            var basePaid = inv.GetBalance("gems").Paid; // 100 from no_ads_pack above
            using var econ = new EconomyService(save, inv, claims, clock);
            Assert(econ.GrantIdempotent("gems", 50, isPaid: true, "iap", OperationId.Compose("ec", "g1")).Succeeded, "Grant failed");
            var spendOp = OperationId.Compose("ec", "sp1");
            Assert(econ.TrySpend(new[] { new ItemAmount("gems", 20) }, SpendOrder.PaidOnly, "shop", spendOp).Succeeded, "First spend failed");
            Assert(econ.TrySpend(new[] { new ItemAmount("gems", 20) }, SpendOrder.PaidOnly, "shop", spendOp).Succeeded, "Duplicate spend must be idempotent");
            Assert(inv.GetBalance("gems").Paid == basePaid + 30, $"Expected {basePaid + 30} paid gems after idempotent spend, got {inv.GetBalance("gems").Paid}");

            var clawOp = OperationId.Compose("ec", "claw1");
            var claw1 = econ.ClawbackPaid("gems", 10, "refund", clawOp);
            Assert(claw1.Succeeded && claw1.Value == 10, "First clawback failed");
            var claw2 = econ.ClawbackPaid("gems", 10, "refund", clawOp);
            Assert(claw2.Succeeded && claw2.Value == 0 && inv.GetBalance("gems").Paid == basePaid + 20, "Duplicate clawback must be idempotent");

            // DualLedgerInventoryModel TrySpendBundle must NOT mark dirty on unaffordable spend even with regen config
            inv.ConfigureOfflineRegen(new RegenResourceConfig("energy", 10, 60_000));
            var spyBatch = new SpySaveBatch(SaveBucket.HotProgress);
            var ok = inv.TrySpendBundle(spyBatch, new[] { new ItemAmount("energy", 5) }, SpendOrder.FreeFirst, "play", OperationId.Compose("e", "fail"), 10_000);
            Assert(!ok && spyBatch.DirtyCalls == 0, "Unaffordable TrySpendBundle must NOT mark inventory dirty!");
        }

        private static void Wave2_RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration()
        {
            // Locate Server/hcgf-bff relative to repo root
            var dir = AppContext.BaseDirectory;
            string bffDir = null;
            while (!string.IsNullOrEmpty(dir))
            {
                var cand = Path.Combine(dir, "Server", "hcgf-bff");
                if (Directory.Exists(cand) && File.Exists(Path.Combine(cand, "go.mod")))
                {
                    bffDir = cand;
                    break;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            Assert(bffDir != null, "Could not locate Server/hcgf-bff directory for real HTTP loopback test");

            int port;
            using (var l = new TcpListener(IPAddress.Loopback, 0))
            {
                l.Start();
                port = ((IPEndPoint)l.LocalEndpoint).Port;
            }

            var tmpDb = Path.Combine(Path.GetTempPath(), "hcgf-loopback-" + Guid.NewGuid().ToString("N") + ".db");
            var baseUrl = $"http://127.0.0.1:{port}";
            Process proc = null;
            try
            {
                var psi = new ProcessStartInfo("go", "run ./cmd/hcgf-bff")
                {
                    WorkingDirectory = bffDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                };
                psi.Environment["PORT"] = port.ToString();
                psi.Environment["HCGF_BIND_HOST"] = "127.0.0.1";
                psi.Environment["HCGF_SQLITE_PATH"] = tmpDb;
                psi.Environment["HCGF_ALLOW_INSECURE_DEV_AUTH"] = "true";
                psi.Environment["HCGF_WEBHOOK_SECRET"] = "loopback_secret";
                psi.Environment["GIN_MODE"] = "release";

                proc = Process.Start(psi);
                Assert(proc != null, "Failed to start go run ./cmd/hcgf-bff");

                var stderrBuf = new StringBuilder();
                proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (stderrBuf) stderrBuf.AppendLine(e.Data); };
                proc.BeginErrorReadLine();

                using var httpHandler = new HttpClientHandler { UseProxy = false };
                using var httpClient = new HttpClient(httpHandler) { Timeout = TimeSpan.FromSeconds(5) };
                var ready = false;
                string lastHealthErr = null;
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 25_000 && !proc.HasExited)
                {
                    try
                    {
                        var resp = httpClient.GetAsync(baseUrl + "/healthz").GetAwaiter().GetResult();
                        if (resp.IsSuccessStatusCode) { ready = true; break; }
                        lastHealthErr = $"HTTP {(int)resp.StatusCode}";
                    }
                    catch (Exception ex) { lastHealthErr = ex.Message; }
                    Thread.Sleep(150);
                }
                Assert(ready, $"Real Go BFF subprocess failed to become healthy within 25s (lastErr={lastHealthErr}). stderr: {stderrBuf}");

                var realTransport = new DotNetHttpTransport(httpClient);
                var unityHttp = new UnityHttpService(baseUrl, realTransport, maxGetRetries: 1, backoffDelay: (_, __) => UniTask.CompletedTask);
                var bffClient = new HttpBffClient(unityHttp);

                // 1. /v1/time anchors TrustedClockService!
                var rawClock = new FakeClock { UtcMs = 1_000_000L, MonoMs = 500L };
                var trusted = new TrustedClockService(rawClock, bffClient.FetchServerTimeUtcMsAsync);
                Assert(trusted.RefreshServerAnchorAsync().GetAwaiter().GetResult() && trusted.TrustState == ClockTrustState.ServerAnchored,
                    "TrustedClockService failed to anchor against real Go BFF /v1/time");
                Assert(trusted.UtcNowMilliseconds > 1_700_000_000_000L, "Real BFF server time looks invalid: " + trusted.UtcNowMilliseconds);

                // 2. Bucket-scoped Cloud CAS (HotProgress vs ColdArchive independent, CommercialLedger 403!)
                var scope = "com.studio.ultra|wx|loop_u1";
                var putHot = bffClient.PutBucketCasAsync(scope, SaveBucket.HotProgress, 0, "SE9UMQ==", null, CancellationToken.None).GetAwaiter().GetResult();
                var putCold = bffClient.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 0, "Q09MRDE=", null, CancellationToken.None).GetAwaiter().GetResult();
                Assert(putHot.Succeeded && putHot.Value.Succeeded && putHot.Value.NewVersion == 1, "Real BFF HotProgress PUT failed");
                Assert(putCold.Succeeded && putCold.Value.Succeeded && putCold.Value.NewVersion == 1, "Real BFF ColdArchive PUT failed");
                var getHot = bffClient.GetLatestBucketAsync(scope, SaveBucket.HotProgress, CancellationToken.None).GetAwaiter().GetResult();
                var getCold = bffClient.GetLatestBucketAsync(scope, SaveBucket.ColdArchive, CancellationToken.None).GetAwaiter().GetResult();
                Assert(getHot.Value.PayloadBase64 == "SE9UMQ==" && getCold.Value.PayloadBase64 == "Q09MRDE=", "Real BFF bucket isolation failed");

                var putComm = bffClient.PutBucketCasAsync(scope, SaveBucket.CommercialLedger, 0, "Q09NTQ==", null, CancellationToken.None).GetAwaiter().GetResult();
                Assert(!putComm.Succeeded, "Real BFF MUST reject client overwrite of CommercialLedger (403)");

                // 3. Family A IAP verify over real HTTP
                var fa = bffClient.VerifyReceiptAsync(scope, "loc_loop_1", "no_ads_pack", "rcpt_loop_1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(fa.Succeeded && fa.Value.EntitlementId == "no_ads" && fa.Value.LocalRewards.Items[0].Amount == 100,
                    "Real BFF Family A verify failed");

                // 4. Authenticated guest migration (with fromGuestToken proof!)
                var guestScope = "com.studio.ultra|wx|loop_guest";
                var authScope = "com.studio.ultra|wx|loop_auth";
                Assert(bffClient.PutBucketCasAsync(guestScope, SaveBucket.HotProgress, 0, "R1VFU1Q=", null, CancellationToken.None).GetAwaiter().GetResult().Succeeded,
                    "Real BFF guest PUT failed");
                var mig = bffClient.MigrateGuestAsync(guestScope, authScope, "mig_loop_1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(mig.Succeeded, "Real BFF authenticated guest migration failed: " + mig.Reason);
            }
            finally
            {
                if (proc != null && !proc.HasExited)
                {
                    try { proc.Kill(entireProcessTree: true); proc.WaitForExit(3000); } catch { }
                }
                if (File.Exists(tmpDb)) { try { File.Delete(tmpDb); } catch { } }
            }
        }

        private sealed class SpySaveBatch : ISaveBatch
        {
            public SaveBucket Bucket { get; }
            public int DirtyCalls { get; private set; }
            public SpySaveBatch(SaveBucket bucket) => Bucket = bucket;
            public void MarkDirty(ISaveableModel model) => DirtyCalls++;
            public void Dispose() { }
        }

        private sealed class ConditionalSink : IAnalyticsSink
        {
            private readonly Func<bool> _shouldThrow;
            private readonly List<AnalyticsEvent> _rec;
            public ConditionalSink(Func<bool> shouldThrow, List<AnalyticsEvent> rec) { _shouldThrow = shouldThrow; _rec = rec; }
            public void Track(in AnalyticsEvent evt)
            {
                if (_shouldThrow()) throw new InvalidOperationException("transient_sink_fail");
                _rec.Add(evt);
            }
        }

        private sealed class StubHttpTransport : IHttpTransport
        {
            private readonly Func<HttpTransportRequest, HttpResponse> _handler;
            public StubHttpTransport(Func<HttpTransportRequest, HttpResponse> handler) => _handler = handler;
            public UniTask<HttpResponse> SendAsync(HttpTransportRequest req, CancellationToken ct) => UniTask.FromResult(_handler(req));
        }

        private sealed class GatedPurchaseChannel : IPurchaseChannel
        {
            private readonly UniTaskCompletionSource<OperationResult<string>> _gate;
            public GatedPurchaseChannel(UniTaskCompletionSource<OperationResult<string>> gate) => _gate = gate;
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string orderId, CancellationToken ct = default) => _gate.Task;
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string token, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
        }

        private sealed class DotNetHttpTransport : IHttpTransport
        {
            private readonly HttpClient _http;
            public DotNetHttpTransport(HttpClient http) => _http = http;
            public UniTask<HttpResponse> SendAsync(HttpTransportRequest request, CancellationToken ct)
            {
                using var msg = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
                if (request.Headers != null)
                {
                    foreach (var kv in request.Headers)
                        msg.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                }
                if (request.JsonBody != null && !string.Equals(request.Method, "GET", StringComparison.OrdinalIgnoreCase))
                    msg.Content = new StringContent(request.JsonBody, Encoding.UTF8, "application/json");
                var resp = _http.SendAsync(msg, ct).GetAwaiter().GetResult();
                var body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                var code = (int)resp.StatusCode;
                return UniTask.FromResult(new HttpResponse(code, body, code >= 400 ? $"HTTP {code}" : null));
            }
        }

        private sealed class ActionDisposable : IDisposable
        {
            private Action _act;
            public ActionDisposable(Action act) => _act = act;
            public void Dispose() { _act?.Invoke(); _act = null; }
        }

        private sealed class RecordingAttribution : IAttributionProvider
        {
            public List<AdRevenueInfo> AdRevenues { get; } = new List<AdRevenueInfo>();
            public List<string> Purchases { get; } = new List<string>();
            public void ReportAdRevenue(in AdRevenueInfo info) => AdRevenues.Add(info);
            public void ReportPurchaseRevenue(string productId, double amount, string currency, string transactionId) => Purchases.Add(productId);
        }

        private sealed class GoBffProtocolTransport : IHttpTransport
        {
            private readonly Dictionary<string, (long Ver, string Payload)> _saves = new Dictionary<string, (long, string)>();
            private readonly Dictionary<string, string> _orderStatus = new Dictionary<string, string>();
            private string _activeScope;

            public void ConfirmOrder(string orderId) => _orderStatus[orderId] = "PAID";

            public UniTask<HttpResponse> SendAsync(HttpTransportRequest req, CancellationToken ct)
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(req.JsonBody ?? "", "\"scopeId\":\"([^\"]+)\"");
                    _activeScope = m.Groups[1].Value;
                    return UniTask.FromResult(new HttpResponse(200, "{\"token\":\"tok_http_test\",\"scopeId\":\"" + _activeScope + "\"}"));
                }
                if (!req.Headers.TryGetValue("Authorization", out var auth) || !auth.StartsWith("Bearer tok_http_test", StringComparison.Ordinal))
                    return UniTask.FromResult(new HttpResponse(401, "{\"error\":\"unauthorized\"}", "401"));

                if (req.Url.EndsWith("/v1/save", StringComparison.Ordinal) && req.Method == "GET")
                {
                    _saves.TryGetValue(_activeScope, out var cur);
                    return UniTask.FromResult(new HttpResponse(200, $"{{\"scopeId\":\"{_activeScope}\",\"version\":{cur.Ver},\"payloadBase64\":\"{cur.Payload ?? ""}\"}}"));
                }
                if (req.Url.EndsWith("/v1/save", StringComparison.Ordinal) && req.Method == "POST")
                {
                    var ev = long.Parse(System.Text.RegularExpressions.Regex.Match(req.JsonBody, "\"expectedVersion\":(\\d+)").Groups[1].Value);
                    var pay = System.Text.RegularExpressions.Regex.Match(req.JsonBody, "\"payloadBase64\":\"([^\"]*)\"").Groups[1].Value;
                    _saves.TryGetValue(_activeScope, out var cur);
                    if (cur.Ver != ev)
                        return UniTask.FromResult(new HttpResponse(409, $"{{\"error\":\"version_conflict\",\"remote\":{{\"version\":{cur.Ver},\"payloadBase64\":\"{cur.Payload ?? ""}\"}}}}", "409"));
                    var next = (cur.Ver + 1, pay);
                    _saves[_activeScope] = next;
                    return UniTask.FromResult(new HttpResponse(200, $"{{\"scopeId\":\"{_activeScope}\",\"version\":{next.Item1},\"payloadBase64\":\"{next.pay}\"}}"));
                }
                if (req.Url.EndsWith("/v1/iap/verify-receipt", StringComparison.Ordinal))
                    return UniTask.FromResult(new HttpResponse(200, "{\"orderId\":\"ordA_http1\",\"status\":\"PAID\",\"entitlementId\":\"no_ads\",\"grantItemId\":\"gems\",\"grantAmount\":100}"));
                if (req.Url.EndsWith("/v1/iap/precreate", StringComparison.Ordinal))
                {
                    _orderStatus["ordB_http1"] = "PENDING";
                    return UniTask.FromResult(new HttpResponse(200, "{\"orderId\":\"ordB_http1\",\"status\":\"PENDING\",\"grantItemId\":\"gems\",\"grantAmount\":500}"));
                }
                if (req.Url.Contains("/v1/iap/orders/"))
                {
                    var oid = req.Url.Substring(req.Url.LastIndexOf('/') + 1);
                    var st = _orderStatus.TryGetValue(oid, out var s) ? s : "PENDING";
                    return UniTask.FromResult(new HttpResponse(200, $"{{\"orderId\":\"{oid}\",\"status\":\"{st}\",\"grantItemId\":\"gems\",\"grantAmount\":500}}"));
                }
                return UniTask.FromResult(new HttpResponse(404, "{\"error\":\"not_found\"}", "404"));
            }
        }

        private static PlayerSessionService SignIn(string id)
        {
            var s = new PlayerSessionService();
            s.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse(id)), true);
            return s;
        }

        private sealed class FakeClock : IClock { public long UtcMs; public long MonoMs; public long UtcNowMilliseconds => UtcMs; public long MonotonicMilliseconds => MonoMs; }

        private sealed class FakeAdProvider : IAdMediationProvider
        {
            public event Action<AdRevenueInfo> RevenueObserved { add { } remove { } }
            public OperationResult NextRewardedResult { get; set; } = OperationResult.Completed("ad_ok");
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
            public UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default) => UniTask.FromResult(NextRewardedResult);
        }

        private sealed class FakePurchaseChannel : IPurchaseChannel
        {
            public string StoreId { get; }
            public PurchaseProtocolFamily ProtocolFamily { get; }
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public Action OnCheckoutHook { get; set; }
            public FakePurchaseChannel(string storeId, PurchaseProtocolFamily fam) { StoreId = storeId; ProtocolFamily = fam; }
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string orderId, CancellationToken ct = default)
            {
                OnCheckoutHook?.Invoke();
                return UniTask.FromResult(OperationResult<string>.Completed("tok_" + orderId));
            }
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string token, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
        }

        private sealed class FakeBffClient : IBffPurchaseClient
        {
            public bool FamilyBPendingOnce;
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string owner, string productId, string storeId, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("srv_ord_" + productId));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string owner, string orderId, string productId, string token, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = orderId,
                    EntitlementId = productId == "no_ads_pack" ? "no_ads" : null,
                    LocalRewards = RewardSpec.Local("gems", 100)
                }));
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string owner, string orderId, CancellationToken ct)
            {
                if (FamilyBPendingOnce)
                {
                    FamilyBPendingOnce = false;
                    return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = orderId, IsPendingServerPush = true }));
                }
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = orderId,
                    LocalRewards = RewardSpec.Local("gems", 500)
                }));
            }
        }

        private sealed class RecordingRevocationHandler : IEntitlementRevocationHandler
        {
            private readonly List<string> _log;
            public RecordingRevocationHandler(List<string> log) => _log = log;
            public UniTask HandleRevocationAsync(string entitlementId, OperationId revocationId, CancellationToken ct = default)
            {
                _log.Add(entitlementId);
                return UniTask.CompletedTask;
            }
        }

        private sealed class FakeCloudTransport : ICloudSaveTransport
        {
            private readonly Dictionary<string, CloudSaveDocument> _docs = new Dictionary<string, CloudSaveDocument>(StringComparer.Ordinal);
            public int PutCount;
            public void ForceServerVersion(string scope, long ver, string payload) => _docs[scope] = new CloudSaveDocument(ver, payload);
            public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string scope, CancellationToken ct)
                => UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(_docs.TryGetValue(scope, out var d) ? d : default));
            public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string scope, long expectedVersion, string payload, CancellationToken ct)
            {
                PutCount++;
                _docs.TryGetValue(scope, out var cur);
                if (cur.Version != expectedVersion)
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, cur.Version, cur)));
                var next = new CloudSaveDocument(cur.Version + 1, payload);
                _docs[scope] = next;
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, next.Version, next)));
            }
            public UniTask<OperationResult> MigrateGuestAsync(string from, string to, string migId, CancellationToken ct)
                => UniTask.FromResult(OperationResult.Completed(migId));
        }

        private sealed class FakeConsent : IConsentService
        {
            public bool Allows;
            public ConsentState CurrentState => Allows ? ConsentState.GrantedPersonalized : ConsentState.Denied;
            public bool AllowsThirdPartySdks => Allows;
            public UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default) => UniTask.FromResult(CurrentState);
        }

        private sealed class ThrowingSink : IAnalyticsSink { public void Track(in AnalyticsEvent evt) => throw new InvalidOperationException("sink_boom"); }
        private sealed class RecordingSink : IAnalyticsSink
        {
            private readonly List<AnalyticsEvent> _list;
            public RecordingSink(List<AnalyticsEvent> list) => _list = list;
            public void Track(in AnalyticsEvent evt) => _list.Add(evt);
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"  [PASS] {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"  [FAIL] {name}: {ex.Message}"); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }
    }
}
