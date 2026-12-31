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
using Game.Features.BattlePass;
using Game.Features.CheckIn;
using Game.Features.LimitedEvent;
using Game.Features.Offer;
using Game.Features.Quest;
using HCGF.Analytics;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Debug;
using HCGF.Economy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Core.Revenue;
using HCGF.Monetization.Opportunities;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Monetization.Purchases.Gateways;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Monetization.Purchases.Services;
using HCGF.Monetization.Simulation;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Online.CloudSave;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;
using HCGF.Runtime.Time;

namespace HCGF.Monetization.Tests
{
    internal static partial class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(Checkout_RejectedSimulationCannotSettle), Checkout_RejectedSimulationCannotSettle);
            Run(nameof(Checkout_StaleRefund), Checkout_StaleRefund);
            Run(nameof(Checkout_AbandonedIntent), Checkout_AbandonedIntent);
            Run(nameof(Checkout_LatePush), Checkout_LatePush);
            Run(nameof(Checkout_EntitlementSwitch), Checkout_EntitlementSwitch);
            Run(nameof(Checkout_WalletOverflow), Checkout_WalletOverflow);
            Run(nameof(V2_L0_Facades_Wallet_Ads_Store_And_GameSave_Integration), V2_L0_Facades_Wallet_Ads_Store_And_GameSave_Integration);
            Run(nameof(Wallet_ReplayWaitsForDurableClaim), Wallet_ReplayWaitsForDurableClaim);
            Run(nameof(V2_NetworkStatus_GatesAdsAndAnalytics_And_TransactionScopeIsolatesUiClose), V2_NetworkStatus_GatesAdsAndAnalytics_And_TransactionScopeIsolatesUiClose);
            Run("RefundSync_FirstAfterRepurchase", () => CheckRefundSync(bundle: true, retained: true));
            Run(nameof(RefundSync_PaidBundle), RefundSync_PaidBundle);
            Run(nameof(RefundSync_PendingGrant), RefundSync_PendingGrant);
            Run(nameof(Order_FinalWriteFailure), Order_FinalWriteFailure);
            Run(nameof(Order_CancelWriteFailure), Order_CancelWriteFailure);
            Run(nameof(RefundSync_Cancelled), RefundSync_Cancelled);
            Run(nameof(RefundSync_MatchesLocalOrder), RefundSync_MatchesLocalOrder);
            Run(nameof(RefundSync_StopsOnSwitch), RefundSync_StopsOnSwitch);
            Run(nameof(RefundSync_RejectsForeignState), RefundSync_RejectsForeignState);
            Run(nameof(Mixed_HttpReceiptMustMatchBeforeLocalCommit), Mixed_HttpReceiptMustMatchBeforeLocalCommit);
            Run(nameof(Mixed_AccountSwitch), Mixed_AccountSwitch);
            Run(nameof(Mixed_MissingPort), Mixed_MissingPort);
            Run(nameof(Mixed_RemoteRetry), Mixed_RemoteRetry);
            Run(nameof(Mixed_IsolateCallbacks), Mixed_IsolateCallbacks);
            Run(nameof(Fulfillment_TwoPhaseCrashBetween1And2_And_2And3_ZeroDuplicate), Fulfillment_TwoPhaseCrashBetween1And2_And_2And3_ZeroDuplicate);
            Run(nameof(Opportunities_StrategyRouting_AutoContext_And_AtomicCurrencyExchange), Opportunities_StrategyRouting_AutoContext_And_AtomicCurrencyExchange);
            Run(nameof(AdDispatch_ConsentAndOwnerAtAudioBoundary), AdDispatch_ConsentAndOwnerAtAudioBoundary);
            Run(nameof(Consent_NestedWithdrawal), Consent_NestedWithdrawal);
            Run(nameof(Consent_ObserverFailure), Consent_ObserverFailure);
            Run(nameof(Banner_RetireOldPlacement), Banner_RetireOldPlacement);
            Run(nameof(Withdrawal_SaveFaults_BlockAndRetry), Withdrawal_SaveFaults_BlockAndRetry);
            Run(nameof(Banner_Unsupported_Withdrawal_And_Disposal), Banner_Unsupported_Withdrawal_And_Disposal);
            Run(nameof(Ads_ExplainableTrace_CustomRule_Cooldown_Cap_NoAds_BannerAutoHide_And_AudioInterrupt), Ads_ExplainableTrace_CustomRule_Cooldown_Cap_NoAds_BannerAutoHide_And_AudioInterrupt);
            Run(nameof(Ads_MultiItemFrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed), Ads_MultiItemFrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed);
            Run(nameof(IAP_CatalogSku_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation), IAP_CatalogSku_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation);
            Run("CloudFence_BusyCancellation", () => CloudFence("BusyCancellation"));
            Run("CloudFence_Repeat", () => CloudFence("Repeat"));
            Run("CloudFence_Owner", () => CloudFence("Owner"));
            Run("CloudFence_PullSwitch", () => CloudFence("PullSwitch"));
            Run(nameof(CloudOffline_ReportsOnlyTheRequestedBucketVersion), CloudOffline_ReportsOnlyTheRequestedBucketVersion);
            Run("CloudFence_LegacyBucket", () => CloudFence("LegacyBucket"));
            Run("CloudFence_Retry409", () => CloudFence("Retry409"));
            Run(nameof(Online_CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration), Online_CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration);
            Run(nameof(Attribution_WithdrawalStopsSiblingProviders), Attribution_WithdrawalStopsSiblingProviders);
            Run(nameof(Trace_HeadersAndReceiptsAreRedacted), Trace_HeadersAndReceiptsAreRedacted);
            Run(nameof(Analytics_LateResolveAfterWithdrawal), Analytics_LateResolveAfterWithdrawal);
            Run(nameof(Analytics_NestedRegrantInvalidatesQueue), Analytics_NestedRegrantInvalidatesQueue);
            Run(nameof(Analytics_NoRecursiveRestore), Analytics_NoRecursiveRestore);
            Run(nameof(Analytics_RevocationDuringDispatchStopsFanout), Analytics_RevocationDuringDispatchStopsFanout);
            Run(nameof(Analytics_RevocationPurgesPersistedQueue), Analytics_RevocationPurgesPersistedQueue);
            Run(nameof(Analytics_RestoreRechecksPrivacyAndFilter), Analytics_RestoreRechecksPrivacyAndFilter);
            Run(nameof(Analytics_RetryStorageFailureOnQuit), Analytics_RetryStorageFailureOnQuit);
            Run(nameof(Analytics_Schema_Consent_PiiRedaction_OfflineBuffer_And_FaultIsolation), Analytics_Schema_Consent_PiiRedaction_OfflineBuffer_And_FaultIsolation);
            Run(nameof(Regen_RollbackSpend), Regen_RollbackSpend);
            Run(nameof(Regen_ClawbackFromFull), Regen_ClawbackFromFull);
            Run(nameof(Regen_ClawbackAfterIdle), Regen_ClawbackAfterIdle);
            Run(nameof(Economy_DualLedger_AtomicBundle_CapOverflow_UniqueExpiring_And_OfflineRegen), Economy_DualLedger_AtomicBundle_CapOverflow_UniqueExpiring_And_OfflineRegen);
            Run(nameof(LiveOps_FiveDecoupledKits_StandaloneAndWithOptionalEconomy), LiveOps_FiveDecoupledKits_StandaloneAndWithOptionalEconomy);
            Run(nameof(TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset), TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset);
            Run(nameof(LifecycleScopes_WindowCloseNeverCancelsTransaction_And_RunReset), LifecycleScopes_WindowCloseNeverCancelsTransaction_And_RunReset);
            Run(nameof(Ads_NoviceProtection_PostRewardedCooldown_AttributionFanout_And_LiveFaults), Ads_NoviceProtection_PostRewardedCooldown_AttributionFanout_And_LiveFaults);
            Run(nameof(FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce), FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce);
            Run(nameof(Iap_PrecreateRequiresBinding), Iap_PrecreateRequiresBinding);
            Run(nameof(Iap_ReceiptRequiresBinding), Iap_ReceiptRequiresBinding);
            Run(nameof(Iap_PollRejectsPartialGrants), Iap_PollRejectsPartialGrants);
            Run(nameof(BffSession_HttpCloud_And_HttpPurchaseGateway_OverUnityHttpService), BffSession_HttpCloud_And_HttpPurchaseGateway_OverUnityHttpService);
            Run(nameof(Bff_UnconfiguredOriginFailsWithoutTransport), Bff_UnconfiguredOriginFailsWithoutTransport);
            Run(nameof(Bff_LateTimeResponseDoesNotRewindClock), Bff_LateTimeResponseDoesNotRewindClock);
            Run(nameof(Bff_MigrationProof), Bff_MigrationProof);
            Run(nameof(Bff_CloudDocumentsRequireMatchingOwnerBucketAndVersion), Bff_CloudDocumentsRequireMatchingOwnerBucketAndVersion);
            Run(nameof(Bff_RejectsUnboundSessionBeforeDataAccess), Bff_RejectsUnboundSessionBeforeDataAccess);
            Run(nameof(Bff_CancelledLoginCannotSeedCache), Bff_CancelledLoginCannotSeedCache);
            Run(nameof(Bff_PostHeadersBoundBeforeAuthentication), Bff_PostHeadersBoundBeforeAuthentication);
            Run(nameof(Bff_RefreshRejectsForeignOwner), Bff_RefreshRejectsForeignOwner);
            Run(nameof(Bff_ParallelSessionMisses_ShareOneReservationPerScope), Bff_ParallelSessionMisses_ShareOneReservationPerScope);
            Run(nameof(Privacy_LatePromptCannotOverrideDecision), Privacy_LatePromptCannotOverrideDecision);
            Run(nameof(Privacy_CancelledPromptCannotGrant), Privacy_CancelledPromptCannotGrant);
            Run(nameof(Privacy_FailClosedConsent_StandalonePersistence_And_AnalyticsAutoFlush), Privacy_FailClosedConsent_StandalonePersistence_And_AnalyticsAutoFlush);
            Run(nameof(BffAndGateway_StatusSemantics_PerScopeTokens_And_JsonUnescape), BffAndGateway_StatusSemantics_PerScopeTokens_And_JsonUnescape);
            Run(nameof(PurchaseMutex_QuoteRetry_And_EconomyClawbackIdempotency), PurchaseMutex_QuoteRetry_And_EconomyClawbackIdempotency);
            Run(nameof(ReviewFixes_P0_P1_P2_Regressions), ReviewFixes_P0_P1_P2_Regressions);
            Run(nameof(ProductCatalog_PluggableSources_StoreMetadataHydration_MiniGameFallback_And_BootStep), ProductCatalog_PluggableSources_StoreMetadataHydration_MiniGameFallback_And_BootStep);
            Run(nameof(Wave2_FamilyA_InterruptedCheckout_RecoveryAndAbandonment), Wave2_FamilyA_InterruptedCheckout_RecoveryAndAbandonment);
            Run(nameof(Wave2_FamilyB_UncreatedReservation_AutoCancelOn404), Wave2_FamilyB_UncreatedReservation_AutoCancelOn404);
            Run(nameof(Wave2_GuestMigration_PreflightRejectsLocalConflictBeforeRemoteCall), Wave2_GuestMigration_PreflightRejectsLocalConflictBeforeRemoteCall);
            Run(nameof(Wave2_BffSession_LeaderCancellationDoesNotPoisonWaiter), Wave2_BffSession_LeaderCancellationDoesNotPoisonWaiter);
            Run(nameof(Wave2_IndeterminateRevocation_WalletOverflow_And_MalformedLedger), Wave2_IndeterminateRevocation_WalletOverflow_And_MalformedLedger);
            Run(nameof(RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration), RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration);

            Console.WriteLine($"HCGF Monetization, Online, Economy, Privacy & Analytics Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Order_FinalWriteFailure() => CheckTerminalWrite(false);
        private static void Order_CancelWriteFailure() => CheckTerminalWrite(true);

        private static void CheckTerminalWrite(bool cancelled)
        {
            using var session = SignIn("terminal");
            var ledger = new EntitlementLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var storage = new InMemoryBucketStore();
            var save = new ShardedSaveService(storage, session, new ISaveableModel[] { ledger, orders });
            save.LoadForCurrentSession();
            var rights = new EntitlementService(save, ledger);
            var channel = new FakePurchaseChannel("tt", PurchaseProtocolFamily.OrderPrecreatePushPoll);
            var gateway = new FakeVerificationGateway { PollCancelled = cancelled };
            var fulfillment = new MonetizationFulfillmentService(save, new PendingFulfillmentLedgerModel(), new LocalClaimLedgerModel(), new EconomyFulfillmentPort(new DualLedgerInventoryModel()));
            var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, rights, fulfillment);
            var prior = cancelled ? PurchaseOrderState.StorePending : PurchaseOrderState.Fulfilled;
            Assert(processor.PersistOrder(new PendingPurchaseOrder {
                OrderId = "terminal", ProductId = "gems", StoreId = "tt", OwnerStorageId = session.Current.Scope.StorageId,
                ProtocolFamily = channel.ProtocolFamily, State = prior, Verified = !cancelled
            }).Succeeded, "seed recoverable order");
            OperationResult Attempt() => processor.ProcessAsync(orders.Find("terminal"), session.Current, default).GetAwaiter().GetResult();
            storage.NextWriteOutcome = BucketWriteOutcome.Failed;
            var result = Attempt();
            Assert(result.IsPendingRecovery && result.Receipt == "terminal" && result.Reason != ErrorCode.VerificationFailed,
                "lost terminal write reported as " + result.Status + " " + result.Reason);
            Assert(orders.Find("terminal").State == prior && orders.GetPendingOrders().Count == 1, "failed write hid pending order");
            save.LoadForCurrentSession();
            Assert(orders.Find("terminal").State == prior, "failed write changed disk");
            storage.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            var retry = Attempt();
            Assert(cancelled ? retry.Status == OperationStatus.Rejected : retry.Succeeded, "retry did not return terminal result");
            save.LoadForCurrentSession();
            Assert(orders.Find("terminal").State == (cancelled ? PurchaseOrderState.Cancelled : PurchaseOrderState.Completed) &&
                orders.GetPendingOrders().Count == 0, "terminal state not durable");
        }

        private static void RefundSync_Cancelled()
        {
            using var session = SignIn("cancel");
            var owner = session.Current.Scope.StorageId;
            var ledger = new EntitlementLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), session, new ISaveableModel[] { ledger, orders });
            save.LoadForCurrentSession();
            var dispatched = new List<string>();
            var rights = new EntitlementService(save, ledger, new[] { new RecordingRevocationHandler(dispatched) });
            rights.Grant("bundle");
            var channel = new FakePurchaseChannel("tt", PurchaseProtocolFamily.OrderPrecreatePushPoll);
            var gateway = new FakeVerificationGateway();
            var fulfillment = new MonetizationFulfillmentService(save, new PendingFulfillmentLedgerModel(), new LocalClaimLedgerModel(), new EconomyFulfillmentPort(new DualLedgerInventoryModel()));
            var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, rights, fulfillment);
            var purchases = new PurchaseService(channel, gateway, session, save, orders, processor, rights, fulfillment);
            foreach (var state in new[] { PurchaseOrderState.StorePending, PurchaseOrderState.Completed, PurchaseOrderState.Refunded })
                Assert(processor.PersistOrder(new PendingPurchaseOrder {
                    OrderId = state.ToString(), ProductId = "bundle", StoreId = "tt", OwnerStorageId = owner,
                    ProtocolFamily = channel.ProtocolFamily, State = state, Verified = state == PurchaseOrderState.Completed
                }).Succeeded, "seed push order");
            var body = "";
            var transport = new StubHttpTransport(req => new HttpResponse(200,
                req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal) ? "{\"token\":\"test\",\"scopeId\":\"" + owner + "\"}" : body));
            var sync = new BffRevocationSyncService(new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport)), session, purchases);
            bool Apply(string id, string status = "CANCELLED", string extra = "")
            {
                body = "{\"scopeId\":\"" + owner + "\",\"entitlements\":[],\"revocations\":[{\"revocationId\":\"cancel\",\"orderId\":\"" +
                    id + "\",\"orderStatus\":\"" + status + "\"" + extra + "}]}";
                return sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded;
            }
            Assert(Apply("StorePending") && Apply("StorePending"), "cancel and replay");
            save.LoadForCurrentSession();
            Assert(orders.Find("StorePending").State == PurchaseOrderState.Cancelled && orders.Find("StorePending").Acknowledged,
                "unpaid cancellation must not become a refund");
            Assert(Apply("Refunded") && orders.Find("Refunded").State == PurchaseOrderState.Cancelled, "correct legacy unverified cancellation");
            Assert(Apply("absent") && orders.Find("absent") == null, "do not invent a missing order");
            Assert(!Apply("Completed") && orders.Find("Completed").State == PurchaseOrderState.Completed, "do not cancel fulfilled orders");
            Assert(!Apply("StorePending", "PENDING") && !Apply("StorePending", extra: ",\"entitlementId\":\"bundle\"") &&
                !Apply("StorePending", extra: ",\"clientOrderId\":\"Completed\""), "reject inconsistent cancellation");
            Assert(ledger.HasEntitlement("bundle") && dispatched.Count == 0, "no entitlement or handler side effects");
        }

        private static void RefundSync_PaidBundle() => CheckRefundSync(bundle: true);
        private static void RefundSync_PendingGrant() => CheckRefundSync(bundle: true, deferred: true);
        private static void RefundSync_MatchesLocalOrder() => CheckRefundSync();
        private static void RefundSync_StopsOnSwitch() => CheckRefundSync(switchOwner: true);
        private static void RefundSync_RejectsForeignState() => CheckRefundSync(foreign: true);

        private static void CheckRefundSync(bool switchOwner = false, bool foreign = false, bool bundle = false, bool deferred = false, bool retained = false)
        {
            using var session = SignIn("refund_a");
            var owner = session.Current.Scope.StorageId;
            var ledger = new EntitlementLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var pending = new PendingFulfillmentLedgerModel();
            var claims = new LocalClaimLedgerModel();
            var store = new InMemoryBucketStore();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { ledger, orders, inv, pending, claims });
            save.LoadForCurrentSession();
            var dispatched = new List<string>();
            var rights = new EntitlementService(save, ledger, new[] { new RecordingRevocationHandler(dispatched) });
            rights.Grant("bundle");
            using (var batch = save.BeginBatch(SaveBucket.CommercialLedger))
            {
                orders.Upsert(batch, new PendingPurchaseOrder { OwnerStorageId = owner, OrderId = "local", ProductId = "bundle",
                    StoreId = "apple", State = PurchaseOrderState.Completed });
                Assert(save.Commit(batch).Succeeded, "Seed order");
            }
            var channel = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
            var gateway = new FakeVerificationGateway();
            var fulfillment = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv));
            var original = OperationId.Compose("iap", "local");
            if (bundle)
            {
                var paid = new RewardSpec(new ItemAmount("coins", 2000, AssetAuthority.Local, CurrencyOrigin.Paid),
                    new ItemAmount("gems", 50, AssetAuthority.Local, CurrencyOrigin.Paid));
                Assert(fulfillment.FulfillRewardAsync(OperationId.Compose("iap", "another"), "test", RewardSpec.PaidLocal("coins", 10)).GetAwaiter().GetResult().Succeeded, "Other paid grant");
                Assert(fulfillment.FulfillRewardAsync(OperationId.Compose("gift", "daily"), "test", RewardSpec.Local("coins", 40)).GetAwaiter().GetResult().Succeeded, "Free grant");
                Assert(fulfillment.StageLocalRewards(original, "iap", paid).Succeeded, "Stage bundle");
                if (!deferred) Assert(fulfillment.ReconcileAllPending().Succeeded, "Receive bundle");
            }
            var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, rights, fulfillment);
            var purchases = new PurchaseService(channel, gateway, session, save, orders, processor, rights, fulfillment);
            var body = "{\"scopeId\":\"" + (foreign ? "another" : owner) + "\",\"entitlements\":[],\"revocations\":[" +
                "{\"orderStatus\":\"REFUNDED\",\"revocationId\":\"first\",\"orderId\":\"server\",\"clientOrderId\":\"local\",\"entitlementId\":\"bundle\"}," +
                "{\"orderStatus\":\"REFUNDED\",\"revocationId\":\"second\",\"orderId\":\"two\",\"entitlementId\":\"other\"}]}";
            if (retained) body = body.Replace("[]", "[\"bundle\"]");
            if (bundle)
                body = body.Replace("\"first\"", "\"first\",\"localPaid\":[" +
                    "{\"itemId\":\"coins\",\"amount\":2000,\"origin\":\"Paid\",\"authority\":\"Local\"}," +
                    "{\"itemId\":\"gems\",\"amount\":50,\"origin\":\"Paid\",\"authority\":\"Local\"}]");
            var transport = new StubHttpTransport(req => new HttpResponse(200,
                req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal) ? "{\"token\":\"test\",\"scopeId\":\"" + owner + "\"}" : body));
            var sync = new BffRevocationSyncService(new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport)), session, purchases);
            int changes = 0;
            ledger.EntitlementChanged += (name, active) =>
            {
                if (active) return;
                changes++;
                if (!switchOwner || name != "bundle") return;
                session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("refund_b")), true);
                save.LoadForCurrentSession();
                rights.Grant("other");
            };
            if (bundle)
            {
                var valid = body;
                foreach (var bad in new[] { valid.Replace("2000", "2.5"), valid.Replace("Paid", "Free").Replace("localFree", "localPaid"),
                    valid.Replace("\"Local\"", "\"Authoritative\""), valid.Replace("\"localPaid\":[", "\"localPaid\":[null,") })
                {
                    body = bad;
                    Assert(!sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded && changes == 0 &&
                        !claims.HasClaimed(OperationId.Compose("refund", "local")), "Invalid refund must not reserve or debit");
                }
                body = valid;
                store.NextWriteOutcome = BucketWriteOutcome.Failed;
                Assert(!sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded, "Write failure must propagate");
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                Assert(inv.GetBalance("coins").Paid == (deferred ? 10 : 2010) && inv.GetBalance("gems").Paid == (deferred ? 0 : 50), "Bundle rollback");
            }
            if (bundle && !deferred && !retained)
            {
                var local = new RewardSpec(new ItemAmount("coins", 2000, AssetAuthority.Local, CurrencyOrigin.Paid),
                    new ItemAmount("gems", 50, AssetAuthority.Local, CurrencyOrigin.Paid));
                Assert(fulfillment.ReversePaidOrder("local", local).Succeeded, "HotProgress reversal");
                save.LoadForCurrentSession();
                store.NextWriteOutcome = BucketWriteOutcome.Failed;
                Assert(!sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded &&
                    rights.HasEntitlement("bundle") && changes == 0 && inv.GetBalance("coins").Paid == 10, "Commercial failure must not repeat debit");
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                save.LoadForCurrentSession();
            }
            var result = sync.SyncServerRevocationsAsync().GetAwaiter().GetResult();
            if (foreign) Assert(!result.Succeeded && changes == 0 && rights.HasEntitlement("bundle"), "Foreign response must not mutate local account");
            else if (switchOwner) Assert(result.IsPendingRecovery && result.Reason == ErrorCode.OwnerChanged &&
                rights.HasEntitlement("other") && changes == 1 && dispatched.Count == 0, "Second revocation followed a different account");
            else
            {
                save.LoadForCurrentSession();
                Assert(result.Succeeded && orders.Find("local").State == PurchaseOrderState.Refunded && rights.HasEntitlement("bundle") == retained &&
                    (!retained || !dispatched.Contains("bundle")),
                    "Refund did not match local receipt order");
                if (bundle)
                {
                    Assert(fulfillment.ReconcileAllPending().Succeeded && inv.GetBalance("coins").Paid == 10 &&
                        inv.GetBalance("coins").Free == 40 && inv.GetBalance("gems").Paid == 0, "Refund must only reverse delivered paid grants");
                    Assert(fulfillment.FulfillRewardAsync(OperationId.Compose("iap", "later"), "test", RewardSpec.PaidLocal("gems", 80)).GetAwaiter().GetResult().Succeeded, "Repurchase");
                }
                rights.Grant("bundle");
                var previous = changes;
                Assert(sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded &&
                    rights.HasEntitlement("bundle") && changes == previous, "Replay revoked a later grant");
                if (bundle) Assert(inv.GetBalance("gems").Paid == 80 && inv.GetBalance("coins").Paid == 10, "Replay double debit");
            }
        }

        private static void Mixed_HttpReceiptMustMatchBeforeLocalCommit()
        {
            var session = SignIn("mixed_http");
            var owner = session.Current.Scope.StorageId;
            var id = OperationId.Compose("mixed", "receipt");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), session, new ISaveableModel[] { claims, pending, inv });
            save.LoadForCurrentSession();
            var code = 200;
            var body = "";
            var transport = new StubHttpTransport(req => req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal)
                ? new HttpResponse(200, "{\"scopeId\":\"" + owner + "\",\"token\":\"test\"}")
                : new HttpResponse(code, body));
            var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
            var service = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv),
                new HttpRemoteRewardFulfillmentPort(client, session), session);
            var spec = new RewardSpec(new ItemAmount("coins", 4), new ItemAmount("vip", 7, AssetAuthority.Authoritative),
                new ItemAmount("ticket", 2, AssetAuthority.Authoritative, CurrencyOrigin.Paid));
            int applied = 0;
            OperationResult Submit() => service.FulfillRewardAsync(id, "rv", spec, default, null, _ => applied++).GetAwaiter().GetResult();
            const string first = "{\"itemId\":\"vip\",\"amount\":7,\"origin\":\"Free\",\"authority\":\"Authoritative\"}";
            const string second = "{\"itemId\":\"ticket\",\"amount\":2,\"origin\":\"Paid\",\"authority\":\"Authoritative\"}";
            var valid = "{\"scopeId\":\"" + owner + "\",\"operationId\":\"" + id.Value +
                "\",\"source\":\"rv\",\"newlyGranted\":false,\"createdAtMs\":123,\"grants\":[" + first + "," + second + "]}";
            foreach (var invalid in new[] { "", "{}", valid + "x", valid.Replace(owner, "other"), valid.Replace(id.Value, "other"),
                valid.Replace("\"rv\"", "\"other\""), valid.Replace("false", "\"false\""), valid.Replace("123,", "null,"),
                valid.Replace(first + "," + second, second + "," + first), valid.Replace("," + second, ""),
                valid.Replace(second, "null"), valid.Replace("ticket", "other"), valid.Replace("Paid", "Free"),
                valid.Replace("Authoritative", "Local"), valid.Replace(":7,", ":8,"), valid.Replace(":7,", ":\"7\",") })
            {
                body = invalid;
                Assert(Submit().IsPendingRecovery && !claims.HasClaimed(id) && pending.Entries.Count == 0 &&
                    inv.GetBalance("coins").Free == 0 && applied == 0, "Unconfirmed HTTP 200 must not grant local coins: " + invalid);
            }
            body = valid;
            code = 202;
            Assert(Submit().IsPendingRecovery && !claims.HasClaimed(id), "Accepted is not confirmation");
            code = 200;
            Assert(Submit().Succeeded && Submit().Succeeded && inv.GetBalance("coins").Free == 4 && applied == 1,
                "Confirmed replay must release local rewards exactly once");
        }

        private enum MixedCase { MissingPort, RemoteRetry, IsolateCallbacks, AccountSwitch }
        private static void Mixed_AccountSwitch() => CheckMixed(MixedCase.AccountSwitch);
        private static void Mixed_MissingPort() => CheckMixed(MixedCase.MissingPort);
        private static void Mixed_RemoteRetry() => CheckMixed(MixedCase.RemoteRetry);
        private static void Mixed_IsolateCallbacks() => CheckMixed(MixedCase.IsolateCallbacks);

        private static void CheckMixed(MixedCase mode)
        {
            var session = SignIn("mixed_grant");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), session, new ISaveableModel[] { claims, pending, inv });
            save.LoadForCurrentSession();
            var remote = new RecordingRemoteFulfillmentPort();
            var service = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv), mode == MixedCase.MissingPort ? null : remote, session);
            var id = OperationId.Compose("mixed", "one");
            var spec = new RewardSpec(new ItemAmount("coins", 4), new ItemAmount("vip", 7, AssetAuthority.Authoritative));
            int hot = 0, applied = 0;
            OperationResult Submit() => service.FulfillRewardAsync(id, "rv", spec, default, _ => hot++, _ => applied++).GetAwaiter().GetResult();
            if (mode == MixedCase.IsolateCallbacks)
                service.StageLocalRewards(OperationId.Compose("iap", "unrelated"), "iap", RewardSpec.Local("other", 1));
            else
            {
                if (mode == MixedCase.AccountSwitch)
                    remote.OnRemote = () => session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("mixed_b")), true);
                else remote.Fail = true;
                var failed = Submit();
                Assert(!failed.Succeeded && !claims.HasClaimed(id) && pending.Entries.Count == 0 &&
                    inv.GetBalance("coins").Free == 0 && hot == 0 && applied == 0, "Missing or pending remote cannot finish local reward");
                if (mode == MixedCase.AccountSwitch)
                {
                    Assert(failed.IsPendingRecovery && remote.CallCount == 1, "Late reply must not follow account switch");
                    return;
                }
                if (mode == MixedCase.MissingPort)
                {
                    var onlyRemote = new RewardSpec(new ItemAmount("vip", 7, AssetAuthority.Authoritative));
                    Assert(!service.FulfillRewardAsync(id, "rv", onlyRemote).GetAwaiter().GetResult().Succeeded, "No port for remote-only grant");
                    var unfenced = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv), remote);
                    Assert(!unfenced.FulfillRewardAsync(id, "rv", spec).GetAwaiter().GetResult().Succeeded &&
                        remote.CallCount == 0, "No mixed dispatch without player session");
                    return;
                }
                Assert(remote.CallCount == 1, "Retry reaches remote");
                remote.Fail = false;
            }
            Assert(Submit().Succeeded && Submit().Succeeded && inv.GetBalance("coins").Free == 4 &&
                remote.LastCount == 1 && hot == 1 && applied == 1, "Exactly one operation owns its callbacks");
            Assert(service.ReconcileAllPending().Succeeded && inv.GetBalance("other").Free == (mode == MixedCase.IsolateCallbacks ? 1 : 0), "Independent recovery");
        }

        private static void Fulfillment_TwoPhaseCrashBetween1And2_And_2And3_ZeroDuplicate()
        {
            var store = new InMemoryBucketStore();
            var session = SignIn("buyer_2pc");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, inv });
            save.LoadForCurrentSession();

            var rec = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv));

            // Crash between Step 1 & Step 2
            var op1 = OperationId.Compose("iap", "order_1");
            Assert(rec.StageLocalRewards(op1, "iap", RewardSpec.PaidLocal("gems", 500)).Succeeded, "Stage 1 failed");
            Assert(rec.ReconcileAllPending().Succeeded && inv.GetBalance("gems").Paid == 500, "Step 1-2 recovery failed");

            // Crash between Step 2 & Step 3
            var op2 = OperationId.Compose("iap", "order_2");
            Assert(rec.StageLocalRewards(op2, "iap", RewardSpec.PaidLocal("gems", 300)).Succeeded, "Stage 2 failed");
            var crashed = false;
            try
            {
                rec.ReconcileAllPending(afterStep2BeforeStep3Hook: () => throw new IOException("simulated_crash"));
            }
            catch (IOException) { crashed = true; }
            Assert(crashed && inv.GetBalance("gems").Paid == 800, "Step 2 should have committed 800 paid gems");

            // Restart cleanly from store: MUST NOT double-grant!
            var claims2 = new LocalClaimLedgerModel();
            var pending2 = new PendingFulfillmentLedgerModel();
            var inv2 = new DualLedgerInventoryModel();
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { claims2, pending2, inv2 });
            save2.LoadForCurrentSession();
            var rec2 = new MonetizationFulfillmentService(save2, pending2, claims2, new EconomyFulfillmentPort(inv2));
            Assert(rec2.ReconcileAllPending().Succeeded && inv2.GetBalance("gems").Paid == 800,
                $"Duplicate grant on crash recovery! paid={inv2.GetBalance("gems").Paid}");
        }

        private static void Opportunities_StrategyRouting_AutoContext_And_AtomicCurrencyExchange()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 1000 };
            var store = new InMemoryBucketStore();
            var session = SignIn("opp_user");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, inv });
            save.LoadForCurrentSession();

            var ecoSvc = new EconomyService(save, inv, claims, clock);
            var fulfillPort = new EconomyFulfillmentPort(inv, clock);
            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, fulfillPort);
            Assert(ecoSvc.GrantIdempotent("gems", 10, false, "seed", OperationId.Compose("seed", "1")).Succeeded, "Seed gems failed");

            var pres = new AdPresentationCoordinator(new FakeAdProvider(), new FakeConsent { Allows = true });
            var rvSvc = new RewardedAdService(pres, save, claims, quotes, monFulfill, new AdFrequencyTracker(save, null, clock, session));

            var costs = new[] { new ItemAmount("token", 1) };
            var spend = OperationId.Compose("shop", "1");
            Assert(!ecoSvc.TrySpend(costs, SpendOrder.FreeFirst, "demo", spend).Succeeded, "overdraft");
            Assert(ecoSvc.GrantIdempotent("token", 2, false, "demo", OperationId.Compose("seed", "2")).Succeeded, "seed");
            Assert(ecoSvc.TrySpend(costs, SpendOrder.FreeFirst, "demo", spend).Succeeded &&
                   ecoSvc.TrySpend(costs, SpendOrder.FreeFirst, "demo", spend).Succeeded && inv.GetTotal("token") == 1, "spend retry");
            var builder = new OpportunityContextBuilder(rewarded: rvSvc, economy: ecoSvc);
            var evaluator = new OpportunityEvaluator();
            var orch = new MonetizationOpportunityOrchestrator(
                evaluator,
                builder,
                new IOpportunityExecutionStrategy[]
                {
                    new FreeOptionStrategy(save, claims, fulfillPort),
                    new RewardedAdOpportunityStrategy(rvSvc)
                });
            orch.RegisterStrategy(new CurrencyExchangeOptionStrategy(OfferOptionKind.HardCurrency, ecoSvc));

            var opts = new[]
            {
                new OpportunityOption("revive_ad", OfferOptionKind.RewardedAd, "placement_revive",
                    reward: new RewardSpec(new ItemAmount("coins", 50), new ItemAmount("hearts", 1))),
                new OpportunityOption("revive_gems_expensive", OfferOptionKind.HardCurrency, "gems",
                    reward: RewardSpec.Local("hearts", 1), costItemId: "gems", costAmount: 20),
                new OpportunityOption("revive_gems_ok", OfferOptionKind.HardCurrency, "gems",
                    reward: RewardSpec.Local("hearts", 2), costItemId: "gems", costAmount: 5)
            };

            // 1. Auto-enriched context evaluation
            var evaluated = orch.Evaluate(new OpportunityRequest("revive", playerLevel: 3), opts);
            Assert(evaluated[0].Eligible && !evaluated[1].Eligible && evaluated[1].Reason == "insufficient_balance" && evaluated[2].Eligible,
                "Auto-context evaluation failed");

            evaluator.AddRule(new BlockLabOption());
            Assert(!orch.Evaluate(new OpportunityRequest("revive", playerLevel: 3), opts)[2].Eligible, "added rule ignored");
            var cancelledToken = new System.Threading.CancellationToken(true);
            foreach (var option in new[] { new OpportunityOption("free", OfferOptionKind.Free, "", RewardSpec.Local("hearts", 1)), opts[2], opts[0] })
            {
                var key = OperationId.Compose("pre_cancel", option.OptionId);
                var cancelled = orch.ExecuteAsync(option, key, cancelledToken).GetAwaiter().GetResult();
                Assert(cancelled.Status == OperationStatus.Cancelled && !claims.HasClaimed(key) &&
                    inv.GetTotal("gems") == 10 && inv.GetTotal("hearts") == 0 && inv.GetTotal("coins") == 0,
                    "Cancelled offer must not spend or grant: " + option.OptionId);
            }

            foreach (var strategy in new IOpportunityExecutionStrategy[] {
                new FreeOptionStrategy(save, claims, fulfillPort),
                new CurrencyExchangeOptionStrategy(OfferOptionKind.HardCurrency, ecoSvc),
                new RewardedAdOpportunityStrategy(rvSvc) })
            {
                var option = strategy.SupportedKind == OfferOptionKind.Free ?
                    new OpportunityOption("free", OfferOptionKind.Free, "", RewardSpec.Local("hearts", 1)) :
                    strategy.SupportedKind == OfferOptionKind.RewardedAd ? opts[0] : opts[2];
                var key = OperationId.Compose("direct_cancel", option.OptionId);
                var cancelled = strategy.ExecuteAsync(option, key, cancelledToken).GetAwaiter().GetResult();
                Assert(cancelled.Status == OperationStatus.Cancelled && !claims.HasClaimed(key) &&
                    inv.GetTotal("gems") == 10 && inv.GetTotal("hearts") == 0 && inv.GetTotal("coins") == 0,
                    "Cancelled direct strategy must not spend or grant: " + option.OptionId);
            }

            // 2. Multi-item rewarded ad via Strategy uses FrozenRewardQuote without nested batch!
            var rvExec = orch.ExecuteAsync(opts[0], OperationId.Compose("opp_rv", "1")).GetAwaiter().GetResult();
            Assert(rvExec.Succeeded && inv.GetTotal("coins") == 50 && inv.GetTotal("hearts") == 1,
                $"Multi-item rewarded opportunity failed: coins={inv.GetTotal("coins")}, hearts={inv.GetTotal("hearts")}");

            var mixed = new RewardSpec(new ItemAmount("hearts", 1), new ItemAmount("remote", 2, AssetAuthority.Authoritative));
            foreach (var kind in new[] { OfferOptionKind.Free, OfferOptionKind.HardCurrency })
            {
                var invalid = new OpportunityOption("mixed", kind, "", mixed, "gems", 5);
                var key = OperationId.Compose("mixed", kind.ToString());
                var res = orch.ExecuteAsync(invalid, key).GetAwaiter().GetResult();
                Assert(res.Status == OperationStatus.Rejected && !claims.HasClaimed(key), "Mixed offer must not reserve a claim");
            }
            var remoteCost = OperationId.Compose("remote", "cost");
            var badCost = ecoSvc.TryAtomicExchange(new[] { new ItemAmount("gems", 1, AssetAuthority.Authoritative) },
                SpendOrder.FreeFirst, RewardSpec.Local("hearts", 2), "bad", remoteCost);
            Assert(!badCost.Succeeded && !claims.HasClaimed(remoteCost) && inv.GetTotal("gems") == 10 &&
                inv.GetTotal("hearts") == 1, "Non-local exchange must not change either balance");

            // 3. Atomic single-batch currency exchange (spends 5 gems AND grants 2 hearts atomically!)
            var curExec = orch.ExecuteAsync(opts[2], OperationId.Compose("opp_cur", "1")).GetAwaiter().GetResult();
            Assert(curExec.Succeeded && inv.GetTotal("gems") == 5 && inv.GetTotal("hearts") == 3,
                $"Atomic currency exchange failed: gems={inv.GetTotal("gems")}, hearts={inv.GetTotal("hearts")}");
        }

        private static void Withdrawal_SaveFaults_BlockAndRetry()
        {
            foreach (var outcome in new[] { BucketWriteOutcome.Failed, BucketWriteOutcome.CapacityExceeded,
                BucketWriteOutcome.Indeterminate, BucketWriteOutcome.Succeeded })
            {
                var store = new InMemoryBucketStore();
                var prefs = new ConsentPrefsModel();
                var save = new ShardedSaveService(store, SignIn("withdraw"), new ISaveableModel[] { prefs });
                save.LoadForCurrentSession();
                var consent = new LocalConsentService(prefs, save);
                consent.ApplyDecision(ConsentState.GrantedPersonalized);
                var provider = new DevSimAdMediationProvider();
                using var pres = new AdPresentationCoordinator(provider, consent);
                using var banner = new BannerAdService(pres);
                Assert(banner.TryShow(), "expected banner before withdrawal");
                var delivered = new List<AnalyticsEvent>();
                using var analytics = new AnalyticsPipelineService(new[] { new RecordingSink(delivered) }, consent);
                Assert(analytics.Track("before_withdrawal"), "analytics enabled before withdrawal");
                int changes = 0;
                consent.ConsentChanged += () => changes++;
                store.NextWriteOutcome = outcome;
                if (outcome == BucketWriteOutcome.Succeeded) store.SimulatedRemainingBytes = 0;
                consent.ApplyDecision(ConsentState.Denied);
                Assert(!consent.AllowsThirdPartySdks && consent.CurrentState == ConsentState.Denied &&
                    consent.HasUnsavedDecision && changes == 1 && !banner.IsVisible && !banner.TryShow(), "withdrawal must survive " + outcome);
                Assert(!analytics.Track("after_withdrawal") && delivered.Count == 1, "events leaked after save failure");
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                store.SimulatedRemainingBytes = null;
                consent.ApplyDecision(ConsentState.Denied);
                Assert(!consent.HasUnsavedDecision && !save.RecoveryRequired && changes == 1, "retry duplicated notification or left pending frame");
                save.LoadForCurrentSession();
                Assert(new LocalConsentService(prefs, save).CurrentState == ConsentState.Denied, "retry not durable");
                store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
                consent.ApplyDecision(ConsentState.GrantedPersonalized);
                Assert(!consent.AllowsThirdPartySdks && consent.HasUnsavedDecision, "unconfirmed grant opened gate");
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
                Assert(consent.AllowsThirdPartySdks && !consent.HasUnsavedDecision && changes == 2, "explicit regrant");
            }
        }

        private static void Banner_Unsupported_Withdrawal_And_Disposal()
        {
            var consent = new LocalConsentService(new ConsentPrefsModel());
            var provider = new DevSimAdMediationProvider();
            using var pres = new AdPresentationCoordinator(provider, consent);
            using var banner = new BannerAdService(pres);
            Assert(!banner.TryShow() && !provider.BannerShowing, "Unknown must block banners");
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            using var unsupported = new AdPresentationCoordinator(new FakeAdProvider(), consent);
            using var absent = new BannerAdService(unsupported);
            Assert(!absent.TryShow() && !absent.IsVisible, "No banner bridge must fail closed");
            Assert(banner.TryShow() && provider.BannerShowing, "Banner should be visible");
            consent.ApplyDecision(ConsentState.Denied);
            Assert(!provider.BannerShowing && !banner.IsVisible, "Withdrawal must close banner");
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            Assert(!provider.BannerShowing && banner.TryShow(), "Regrant requires explicit show");
            banner.Dispose();
            Assert(!provider.BannerShowing && !banner.TryShow(), "Disposed banner cannot reopen");
        }

        private static void AdDispatch_ConsentAndOwnerAtAudioBoundary()
        {
            foreach (bool rewarded in new[] { true, false })
            {
                var provider = new FakeAdProvider();
                var consent = new FakeConsent();
                var bus = new StructEventBus();
                using var session = SignIn("ad_a");
                using var presentation = new AdPresentationCoordinator(provider, consent, eventBus: bus,
                    guard: new MonetizationTransactionGuard(session: session));
                var op = OperationId.Compose("ad", "boundary");
                OperationResult Show() => (rewarded ? presentation.DispatchRewardedAsync("slot", op) :
                    presentation.DispatchInterstitialAsync("slot")).GetAwaiter().GetResult();

                var audio = new List<bool>();
                Action<bool> onChange = null;
                using var subscription = bus.Subscribe<AudioInterruptEvent>(e =>
                {
                    audio.Add(e.IsInterrupted);
                    onChange?.Invoke(e.IsInterrupted);
                });
                Assert(Show().Reason == ErrorCode.ConsentRequired && provider.Shows == 0 && audio.Count == 0,
                    "Direct dispatch must not reach SDK or audio without consent");

                consent.Allows = true;
                onChange = entering => { if (entering) consent.Allows = false; };
                Assert(Show().Reason == ErrorCode.ConsentRequired && provider.Shows == 0,
                    "Revocation during audio interruption must block SDK dispatch");
                Assert(!presentation.IsShowing && audio.Count == 2 && audio[0] && !audio[1], "Unbalanced audio after withdrawal");

                consent.Allows = true;
                void Switch(string id) => session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse(id)), true);
                onChange = entering => { if (entering) Switch("ad_b"); };
                var before = Show();
                Assert(before.IsPendingRecovery && before.Reason == ErrorCode.OwnerChanged && provider.Shows == 0,
                    "Owner switched before dispatch");
                onChange = entering => { if (!entering) Switch("ad_c"); };
                var after = Show();
                Assert(after.IsPendingRecovery && after.Reason == ErrorCode.OwnerChanged && provider.Shows == 1,
                    "Owner switched while resuming audio must fence settlement");
                onChange = null;
                Assert(Show().Succeeded && provider.Shows == 2 && !presentation.IsShowing, "New owner can show");
            }
        }

        private static void Ads_ExplainableTrace_CustomRule_Cooldown_Cap_NoAds_BannerAutoHide_And_AudioInterrupt()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 1000 };
            var bus = new StructEventBus();
            var interruptLog = new List<bool>();
            using var sub = bus.Subscribe<AudioInterruptEvent>(e => interruptLog.Add(e.IsInterrupted));

            var store = new InMemoryBucketStore();
            var session = SignIn("ad_user");
            var daily = new AdPolicyStateModel();
            var dailySave = new ShardedSaveService(new InMemoryBucketStore(), session, new ISaveableModel[] { daily });
            dailySave.LoadForCurrentSession();
            using (var batch = dailySave.BeginBatch(SaveBucket.HotProgress))
            {
                daily.RecordInterstitial(batch, 1, 100);
                daily.EnsureDayBucket(batch, 1);
                Assert(daily.DailyInterstitialCount == 1, "same day reset");
                daily.EnsureDayBucket(batch, 2);
                Assert(daily.DailyInterstitialCount == 0 && dailySave.Commit(batch).Succeeded, "day reset");
            }
            var claims = new LocalClaimLedgerModel();
            var ents = new EntitlementLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, ents });
            save.LoadForCurrentSession();

            var entSvc = new EntitlementService(save, ents);
            var prov = new DevSimAdMediationProvider();
            var settings = new AdPolicySettings { InterstitialCooldownSeconds = 30, InterstitialMaxPerSession = 2, MinLevelForInterstitial = 3 };
            var freq = new AdFrequencyTracker(save, null, clock, session);
            var pres = new AdPresentationCoordinator(prov, new FakeConsent { Allows = true }, eventBus: bus);
            var ctxProvider = new MutableAdContextProvider { PlayerLevel = 1, TutorialCompleted = true };

            var rules = new List<IAdPolicyRule>(
                AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq, prov, ents, new FakeConsent { Allows = true }));
            var blockByCustom = false;
            using var pipe = new AdPolicyPipeline(settings, rules, clock: clock, contextProvider: ctxProvider);
            pipe.AddRule(new CustomPredicateRule("VipSuppress", 45, () => !blockByCustom));
            var inter = new InterstitialAdService(pipe, pres, freq);
            using var banner = new BannerAdService(pres, ents, settings);

            var placement = new AdPlacementContext("level_end", "inter_end");

            // Below min level -> rejected with explainable trace
            var t1 = inter.Evaluate(in placement);
            Assert(!t1.Allowed && t1.Steps.Any(s => s.RuleName == "MinLevel" && !s.Passed), "MinLevel trace rule failed");

            // Custom IAdPolicyRule suppresses cleanly without editing framework code
            ctxProvider.PlayerLevel = 5;
            blockByCustom = true;
            var tCustom = inter.Evaluate(in placement);
            Assert(!tCustom.Allowed && tCustom.Steps.Any(s => s.RuleName == "VipSuppress" && !s.Passed), "Custom IAdPolicyRule failed");
            blockByCustom = false;

            // Valid interstitial succeeds & brackets AudioInterruptEvent true -> false
            Assert(inter.TryShowAsync(placement).GetAwaiter().GetResult().Succeeded, "First interstitial failed");
            Assert(interruptLog.Count == 2 && interruptLog[0] && !interruptLog[1], "AudioInterruptEvent bracketing failed");

            // Immediate retry blocked by Cooldown
            var t2 = inter.Evaluate(in placement);
            Assert(!t2.Allowed && t2.Steps.Any(s => s.RuleName == "Cooldown" && !s.Passed), "Cooldown rule failed");

            // Advance 31s -> 2nd succeeds -> 3rd blocked by SessionCap
            clock.MonoMs += 31_000;
            Assert(inter.TryShowAsync(placement).GetAwaiter().GetResult().Succeeded, "Second interstitial failed");
            clock.MonoMs += 31_000;
            var t3 = inter.Evaluate(in placement);
            Assert(!t3.Allowed && t3.Steps.Any(s => s.RuleName == "SessionCap" && !s.Passed), "SessionCap rule failed");

            // Banner visible before NoAds -> auto-hides the instant NoAds entitlement is granted!
            Assert(banner.TryShow() && banner.IsVisible, "Banner should show before NoAds");
            Assert(entSvc.Grant("no_ads").Succeeded, "Grant no_ads failed");
            Assert(!banner.IsVisible, "BannerAdService must auto-hide when no_ads entitlement is granted!");
            Assert(!banner.TryShow(), "NoAds must suppress subsequent TryShow");
            var tNoAds = inter.Evaluate(in placement);
            Assert(!tNoAds.Allowed && tNoAds.Steps.Any(s => s.RuleName == "NoAdsEntitlement" && !s.Passed), "NoAds rule failed");
        }

        private static void Ads_MultiItemFrozenQuote_PersistedBeforeDispatch_And_HonestUnconfirmed()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 1000 };
            var store = new InMemoryBucketStore();
            var session = SignIn("quote_user");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, inv });
            save.LoadForCurrentSession();

            var tracer = new OperationTracer(clock);
            var prov = new FakeAdProvider();
            var pres = new AdPresentationCoordinator(prov, new FakeConsent { Allows = true });
            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock));
            var rv = new RewardedAdService(pres, save, claims, quotes, monFulfill, new AdFrequencyTracker(save, null, clock, session), tracer: tracer);

            // 1. Multi-item quoted rewarded ad: (100 coins + 2 tickets) * 200% + 25 bonus coins = 225 coins + 4 tickets!
            var op1 = OperationId.Compose("rv", "q1");
            var req1 = new RewardedAdRequest(
                "rv_double",
                op1,
                new RewardSpec(new ItemAmount("coins", 100), new ItemAmount("tickets", 2)),
                multiplierPercent: 200,
                bonusReward: RewardSpec.Local("coins", 25));
            var r1 = rv.ShowQuotedAsync(req1).GetAwaiter().GetResult();
            Assert(r1.Succeeded && inv.GetTotal("coins") == 225 && inv.GetTotal("tickets") == 4,
                $"Expected 225 coins & 4 tickets, got coins={inv.GetTotal("coins")}, tickets={inv.GetTotal("tickets")}");
            Assert(quotes.Find(op1.Value).State == FrozenQuoteState.Fulfilled, "Quote should be Fulfilled");
            Assert(tracer.GetEntries(op1).Count >= 4, "OperationTracer should capture quote_frozen->ad_dispatched->ad_callback->quote_fulfilled");

            // 2. Unconfirmed interruption: provider returns PendingRecovery -> quote honestly marked Unconfirmed, 0 coins granted!
            prov.NextRewardedResult = OperationResult.PendingRecovery(new ErrorCode("sdk_no_receipt"));
            var op2 = OperationId.Compose("rv", "q2");
            var req2 = RewardedAdRequest.Single("rv_double", op2, "coins", 500);
            var r2 = rv.ShowQuotedAsync(req2).GetAwaiter().GetResult();
            Assert(r2.IsPendingRecovery && inv.GetTotal("coins") == 225, "Unconfirmed ad must NOT grant coins");
            Assert(quotes.Find(op2.Value).State == FrozenQuoteState.Unconfirmed, "Quote must be honestly marked Unconfirmed");
        }

        private static void IAP_CatalogSku_DualProtocol_FamilyA_FamilyB_OwnerFence_And_RefundRevocation()
        {
            var store = new InMemoryBucketStore();
            var session = SignIn("buyer_alice");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, orders, ents, inv });
            save.LoadForCurrentSession();

            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv));
            var revocations = new List<string>();
            var entSvc = new EntitlementService(save, ents, new IEntitlementRevocationHandler[] { new RecordingRevocationHandler(revocations) });
            var gw = new FakeVerificationGateway();
            var catalog = new ProductCatalog(new[]
            {
                new ProductDefinition("no_ads_pack", ProductKind.NonConsumable,
                    new Dictionary<string, string> { ["apple"] = "com.studio.no_ads.ios", ["wechat_midas"] = "180" }, 2.99),
                new ProductDefinition("gems_500", ProductKind.Consumable,
                    new Dictionary<string, string> { ["wechat_midas"] = "300" }, 4.99)
            });

            var original = catalog.AllProducts.ToArray();
            catalog.ReplaceAll(original.Take(1));
            Assert(catalog.AllProducts.Count == 1, "catalog replacement");
            catalog.ReplaceAll(original);
            // 1. Protocol Family A (ReceiptPull) resolves per-store SKU via ProductCatalog & grants no_ads + 100 paid gems
            var chanA = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
            var procA = new PurchaseOrderProcessor(chanA, gw, save, orders, entSvc, monFulfill);
            var iapA = new PurchaseService(chanA, gw, session, save, orders, procA, entSvc, monFulfill, catalog: catalog);
            var cancelledDirect = iapA.PurchaseAsync("no_ads_pack", new CancellationToken(true)).GetAwaiter().GetResult();
            Assert(cancelledDirect.Status == OperationStatus.Cancelled && string.IsNullOrEmpty(chanA.LastStoreSku) &&
                orders.Orders.Count == 0 && !ents.HasEntitlement("no_ads") && inv.GetBalance("gems").Paid == 0,
                "Pre-cancelled direct purchase created an order or reached the channel");
            var cancelledPurchase = new IapOpportunityStrategy(iapA).ExecuteAsync(
                new OpportunityOption("pack", OfferOptionKind.IapProduct, "no_ads_pack", RewardSpec.PaidLocal("gems", 100)),
                OperationId.Compose("cancel", "pack"), new CancellationToken(true)).GetAwaiter().GetResult();
            Assert(cancelledPurchase.Status == OperationStatus.Cancelled && string.IsNullOrEmpty(chanA.LastStoreSku) &&
                !ents.HasEntitlement("no_ads") && inv.GetBalance("gems").Paid == 0, "Cancelled store strategy contacted channel");
            var resA = iapA.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(resA.Succeeded && chanA.LastStoreSku == "com.studio.no_ads.ios" && ents.HasEntitlement("no_ads") && inv.GetBalance("gems").Paid == 100,
                $"Family A purchase or catalog SKU failed: sku={chanA.LastStoreSku}");
            Assert(orders.TryGetOrder(resA.Receipt, out var ordSnap) && ordSnap.State == PurchaseOrderState.Completed, "IPurchaseOrderQuery snapshot missing");

            // 2. Protocol Family B (OrderPrecreatePushPoll) resolves WeChat SKU, waits for push, recovers cleanly
            var chanB = new FakePurchaseChannel("wechat_midas", PurchaseProtocolFamily.OrderPrecreatePushPoll);
            gw.FamilyBPendingOnce = true;
            var procB = new PurchaseOrderProcessor(chanB, gw, save, orders, entSvc, monFulfill);
            var iapB = new PurchaseService(chanB, gw, session, save, orders, procB, entSvc, monFulfill, catalog: catalog);
            var countBefore = orders.Orders.Count;
            chanB.BlockCheckout = true;
            var denied = iapB.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            Assert(!denied.Succeeded && chanB.LastStoreSku == null && gw.PrecreateCalls == 0 &&
                orders.Orders.Count == countBefore, "Invalid checkout reserved an order");
            chanB.BlockCheckout = false;
            var resB1 = iapB.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            Assert(resB1.IsPendingRecovery && chanB.LastStoreSku == "300" && inv.GetBalance("gems").Paid == 100, "Family B pending push must wait cleanly");
            chanB.BlockCheckout = true; // removed SKU must not block settlement
            gw.FamilyBPendingOnce = true;
            Assert(iapB.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded && inv.GetBalance("gems").Paid == 100,
                "A valid pending response is a normal poll");
            gw.PollOffline = true;
            var offline = iapB.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(offline.IsPendingRecovery && offline.Reason == ErrorCode.NetworkUnavailable &&
                inv.GetBalance("gems").Paid == 100, "Failed poll was reported as a normal wait");
            gw.PollOffline = false;
            var recB = iapB.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(recB.Succeeded && inv.GetBalance("gems").Paid == 600, "Family B recover failed");

            // 3. Owner fencing: switching player mid-checkout returns OwnerChanged & does NOT credit new player
            chanA.OnCheckoutHook = () => session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("buyer_bob")), true);
            var fenced = iapA.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            Assert(fenced.IsPendingRecovery && fenced.Reason == ErrorCode.OwnerChanged, "Owner fencing failed");

            // 4. Switch back to buyer_alice -> refund revocation revokes entitlement & invokes handler idempotently
            chanA.OnCheckoutHook = null;
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("buyer_alice")), true);
            save.LoadForCurrentSession();
            var revCtx = new EntitlementRevocationContext("no_ads", OperationId.Compose("refund", "r1"));
            Assert(iapA.ProcessRefundAsync(revCtx).GetAwaiter().GetResult().Succeeded, "Refund failed");
            Assert(!ents.HasEntitlement("no_ads") && revocations.Count == 1, "Entitlement revocation failed");
            Assert(iapA.ProcessRefundAsync(revCtx).GetAwaiter().GetResult().Succeeded && revocations.Count == 1, "Refund must be idempotent");
            Assert(entSvc.Grant("demo").Succeeded, "grant");
            var revoke = new EntitlementRevocationContext("demo", OperationId.Compose("refund", "demo"));
            Assert(entSvc.RevokeAsync(revoke).GetAwaiter().GetResult().Value && !entSvc.HasEntitlement("demo"), "direct revoke");
            Assert(!entSvc.RevokeAsync(revoke).GetAwaiter().GetResult().Value, "direct revoke replay");
        }

        private static void CloudFence(string scenario)
        {
            var session = SignIn("cloud_old");
            var scope = session.Current.Scope.StorageId;
            var transport = new FakeCloudTransport();
            var cloud = new CloudSaveSyncService(transport, session);
            transport.ForceServerVersion(scope, 3, "A");
            if (scenario == "BusyCancellation")
            {
                using var cancelled = new CancellationTokenSource();
                transport.OnRead = () =>
                {
                    Assert(cloud.PushWithCasAsync("B").GetAwaiter().GetResult().Reason.Equals(ErrorCode.Busy),
                        "Write overlapped an unfinished read");
                    cancelled.Cancel();
                };
                bool observed = false;
                try { cloud.PullAsync(cancelled.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { observed = true; }
                Assert(observed && cloud.LastKnownServerVersion == 0 && transport.PutCount == 0, "Cancelled read changed state");
                transport.OnRead = null;
                Assert(cloud.PullAsync().GetAwaiter().GetResult().Value.Version == 3, "Read lock leaked");
                return;
            }
            if (scenario == "LegacyBucket")
            {
                var put = cloud.PushBucketWithCasAsync(SaveBucket.ColdArchive, "B").GetAwaiter().GetResult();
                Assert(!put.Succeeded && transport.PutCount == 0 && !cloud.PullBucketAsync(SaveBucket.ColdArchive).GetAwaiter().GetResult().Succeeded,
                    "Legacy transport aliased ColdArchive to HotProgress");
                cloud.Mode = DataAuthorityMode.ModeD_ServerAuthoritative;
                var auth = cloud.PushBucketWithCasAsync(SaveBucket.HotProgress, "B", serverAuthorityToken: "server").GetAwaiter().GetResult();
                Assert(!auth.Succeeded && transport.PutCount == 0, "Legacy transport silently dropped authority token");
                return;
            }
            if (scenario == "PullSwitch")
            {
                transport.OnRead = session.SignOut;
                var pull = cloud.PullAsync().GetAwaiter().GetResult();
                Assert(!pull.Succeeded && pull.Value.Version == 0, "Previous player's payload returned after sign-out");
                return;
            }
            if (scenario == "Retry409")
            {
                transport.OnRetry = () => transport.ForceServerVersion(scope, 4, "C");
                var retry = cloud.PushWithCasAsync("B", CloudConflictStrategy.PreferLocalOverwrite).GetAwaiter().GetResult();
                Assert(!retry.Succeeded && cloud.LastKnownServerVersion == 4 && cloud.LastConflictRemoteDocument.PayloadBase64 == "C",
                    "Second conflict returned obsolete remote data");
                return;
            }
            Assert(!cloud.PushWithCasAsync("B").GetAwaiter().GetResult().Succeeded, "Conflict expected");
            if (scenario == "Owner")
            {
                session.SignOut();
                Assert(cloud.LastConflictRemoteDocument.Version == 0, "Conflict visible after logout");
                return;
            }
            Assert(!cloud.PushWithCasAsync("B").GetAwaiter().GetResult().Succeeded && transport.PutCount == 1,
                "Repeating KeepRemote overwrote unseen changes");
            Assert(cloud.PullAsync().GetAwaiter().GetResult().Value.PayloadBase64 == "A", "A lost");
            Assert(cloud.PushWithCasAsync("AB").GetAwaiter().GetResult().Value == 4, "Resolved write failed");
            Assert(cloud.LastConflictRemoteDocument.Version == 0, "Resolved conflict retained");
        }

        private static void CloudOffline_ReportsOnlyTheRequestedBucketVersion()
        {
            var session = SignIn("cloud_offline");
            var transport = new FakeCloudTransport();
            var cloud = new CloudSaveSyncService(transport, session)
                { Mode = DataAuthorityMode.ModeB_LocalFirstCloudProgress };
            Assert(cloud.PushWithCasAsync("AQID").GetAwaiter().GetResult().Value == 1, "Hot setup failed");
            cloud.Mode = DataAuthorityMode.ModeA_PureOffline;
            var cold = cloud.PushBucketWithCasAsync(SaveBucket.ColdArchive, "BAUG").GetAwaiter().GetResult();
            Assert(cold.Succeeded && cold.Value == 0, "Offline archive returned the hot version: " + cold.Value);
            Assert(cloud.PushWithCasAsync("Ag==").GetAwaiter().GetResult().Value == 1, "Lost cached hot version");
            session.SignOut();
            Assert(cloud.PushWithCasAsync("Ag==").GetAwaiter().GetResult().Value == 0, "Leaked version after logout");
            Assert(transport.PutCount == 1, "Offline push contacted the server");
        }

        private static void Online_CloudSync_FourDataModes_Cas409Conflict_And_PlatformIsolatedMigration()
        {
            var session = SignIn("cloud_u1");
            var transport = new FakeCloudTransport();
            var cloud = new CloudSaveSyncService(transport, session);
            var mig = new GuestAccountMigrationService(transport, session);

            cloud.Mode = DataAuthorityMode.ModeA_PureOffline;
            Assert(cloud.PushWithCasAsync("AQID").GetAwaiter().GetResult().Succeeded && transport.PutCount == 0, "Mode A must not hit network");

            cloud.Mode = DataAuthorityMode.ModeB_LocalFirstCloudProgress;
            Assert(cloud.PushWithCasAsync("AQID").GetAwaiter().GetResult().Value == 1, "Initial CAS push failed");
            transport.ForceServerVersion(session.Current.Scope.StorageId, 2, "REMOTE");

            var conflict = cloud.PushWithCasAsync("LOCAL", CloudConflictStrategy.KeepRemote).GetAwaiter().GetResult();
            Assert(!conflict.Succeeded && cloud.LastKnownServerVersion == 2, "Expected 409 conflict updating server version");
            var resolved = cloud.PushWithCasAsync("LOCAL", CloudConflictStrategy.PreferLocalOverwrite).GetAwaiter().GetResult();
            Assert(resolved.Succeeded && resolved.Value == 3, "PreferLocalOverwrite CAS retry failed");

            var wxGuest = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("g1"));
            var appAuth = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("a1"));
            var wxAuth = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("a1"));
            Assert(!mig.MigrateGuestAccountAsync(wxGuest, appAuth, OperationId.Compose("mig", "1")).GetAwaiter().GetResult().Succeeded,
                "Cross-platform migration must be rejected");
            Assert(mig.MigrateGuestAccountAsync(wxGuest, wxAuth, OperationId.Compose("mig", "2")).GetAwaiter().GetResult().Reason == ErrorCode.OwnerChanged,
                "Remote migration must require the signed-in destination");
            session.SignIn(wxAuth, true);
            Assert(mig.MigrateGuestAccountAsync(wxGuest, wxAuth, OperationId.Compose("mig", "2")).GetAwaiter().GetResult().Succeeded,
                "Same-platform migration must succeed");
        }

        private sealed class StartupStore : ISaveBucketStore
        {
            public int Reads, Writes;
            public BucketWriteOutcome Outcome;
            public bool Ready;
            public byte[] Data = System.Text.Encoding.UTF8.GetBytes("prior_session\n");
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot)
            {
                Reads++;
                if (!Ready) throw new System.IO.IOException("platform still starting");
                return Data;
            }
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, ReadOnlySpan<byte> data)
            {
                Writes++;
                if (Outcome != BucketWriteOutcome.Succeeded) return Outcome;
                Data = data.ToArray();
                return BucketWriteOutcome.Succeeded;
            }
            public void DeleteScope(string scope) => throw new InvalidOperationException();
            public long? GetRemainingCapacityBytes() => null;
        }

        private static void Analytics_RevocationDuringDispatchStopsFanout()
        {
            foreach (var offline in new[] { false, true })
            {
                var consent = new LocalConsentService(new ConsentPrefsModel());
                consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
                var first = new List<AnalyticsEvent>();
                var second = new List<AnalyticsEvent>();
                var revoke = new ConditionalSink(() => { consent.ApplyDecision(ConsentState.Denied); return false; }, first);
                using var pipe = new AnalyticsPipelineService(new IAnalyticsSink[] { revoke, new RecordingSink(second) }, consent);
                pipe.IsOnline = !offline;
                pipe.Track("level_start");
                if (offline)
                {
                    pipe.Track("level_end");
                    pipe.IsOnline = true;
                    pipe.Track("next_round");
                }
                Assert(first.Count == 1 && second.Count == 0 && pipe.BufferedCount == 0, "Revocation must stop both the dispatch loop and the next sink");
            }
        }

        private static void Analytics_RevocationPurgesPersistedQueue()
        {
            var consent = new LocalConsentService(new ConsentPrefsModel());
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var received = new List<AnalyticsEvent>();
            var store = new StartupStore { Ready = true };
            using (var pipe = new AnalyticsPipelineService(new[] { new RecordingSink(received) }, consent, optionalPersistStore: store))
            {
                pipe.IsOnline = false;
                pipe.Track("run");
                pipe.FlushBufferToDisk();
                consent.ApplyDecision(ConsentState.Denied);
                Assert(pipe.BufferedCount == 0 && store.Data.Length == 0, "Withdrawal must remove the old queue");
            }
            store.Data = System.Text.Encoding.UTF8.GetBytes("previous_process\n");
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            using var cold = new AnalyticsPipelineService(new[] { new RecordingSink(received) }, consent, optionalPersistStore: store);
            consent.ApplyDecision(ConsentState.Denied);
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            Assert(cold.FlushBuffered() == 0 && received.Count == 0, "Withdrawal before first read must invalidate persisted events");
        }

        private static void Analytics_RestoreRechecksPrivacyAndFilter()
        {
            var store = new StartupStore { Ready = true, Data = System.Text.Encoding.UTF8.GetBytes("retired\nrun\temail=synthetic\n") };
            var received = new List<AnalyticsEvent>();
            using var pipe = new AnalyticsPipelineService(new[] { new RecordingSink(received) }, new FakeConsent { Allows = true },
                eventFilter: n => n != "retired", optionalPersistStore: store);
            Assert(pipe.FlushBuffered() == 1 && received[0].Name == "run" && received[0].Properties[0].Value == "[REDACTED]",
                "Restored events must pass current filter and sanitization");
        }

        private static void Analytics_RetryStorageFailureOnQuit()
        {
            foreach (var outcome in new[] { BucketWriteOutcome.Failed, BucketWriteOutcome.Indeterminate })
            {
                var store = new StartupStore { Ready = true, Outcome = outcome };
                var bus = new StructEventBus();
                using var pipe = new AnalyticsPipelineService(consent: new FakeConsent { Allows = true }, optionalPersistStore: store, eventBus: bus);
                pipe.IsOnline = false;
                pipe.Track("second");
                bus.Publish(new AppPauseEvent(true));
                store.Outcome = BucketWriteOutcome.Succeeded;
                bus.Publish(new AppQuitEvent());
                Assert(store.Writes == 2 && System.Text.Encoding.UTF8.GetString(store.Data) == "prior_session\nsecond\n",
                    "Failed or indeterminate writes must remain dirty for the next lifecycle flush");
            }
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

            Assert(!pipe.Track("Invalid Space Event!") && pipe.RejectedSchemaEvents == 1, "Invalid schema must be rejected");
            Assert(!pipe.Track("level_start") && received.Count == 0, "Denied consent must block tracking");

            consent.Allows = true;
            pipe.IsOnline = false;
            Assert(pipe.Track("purchase_ok", new AnalyticsProperty("email", "a@b.com"), new AnalyticsProperty("sku", "gems_500")), "Offline buffer failed");
            Assert(pipe.BufferedCount == 1 && received.Count == 0, "Expected 1 buffered event");

            pipe.IsOnline = true;
            Assert(pipe.FlushBuffered() == 1 && received.Count == 1 && sinkErrors == 1, "Flush + fault-isolated fanout failed");
            Assert(received[0].Properties.First(p => p.Key == "email").Value == "[REDACTED]", "PII email must be redacted");
            var store = new StartupStore();
            consent.Allows = false;
            using var cold = new AnalyticsPipelineService(new[] { new RecordingSink(received) }, consent, optionalPersistStore: store);
            cold.FlushBufferToDisk();
            Assert(!cold.Track("denied") && cold.FlushBuffered() == 0 && store.Reads == 0 && store.Writes == 0, "DI and denied tracking must not touch host storage");
            consent.Allows = true;
            Assert(!cold.Track("early") && cold.StorageReadFailures == 1 && store.Writes == 0, "Startup failure must preserve the previous queue");
            store.Ready = true;
            cold.IsOnline = false;
            Assert(cold.Track("next_session") && cold.BufferedCount == 2, "Retry must append after restored events");
            cold.IsOnline = true;
            Assert(cold.FlushBuffered() == 2 && cold.FlushBuffered() == 0 && store.Reads == 2 && store.Data.Length == 0, "Restore and drain once");
            Assert(received[1].Name == "prior_session" && received[2].Name == "next_session", "Restore order");
        }

        private static void Regen_RollbackSpend() => CheckFullAnchor(false);
        private static void Regen_ClawbackFromFull() => CheckFullAnchor(true);

        private static void Regen_ClawbackAfterIdle()
        {
            foreach (var elapsed in new[] { 90_000, 300_000 })
            {
                var inv = new DualLedgerInventoryModel();
                inv.ConfigureOfflineRegen(new RegenResourceConfig("fuel", 5, 60_000));
                var save = new ShardedSaveService(new InMemoryBucketStore(), SignIn("idle"),
                    new ISaveableModel[] { inv });
                save.LoadForCurrentSession();
                long now = 300_000 + elapsed;
                var refund = OperationId.Compose("refund", "idle");
                using (var b = save.BeginBatch(SaveBucket.HotProgress))
                {
                    inv.Grant(b, "fuel", 1, false, "seed", OperationId.Compose("seed", "free"), 300_000);
                    inv.Grant(b, "fuel", 2, true, "seed", OperationId.Compose("seed", "paid"), 300_000);
                    inv.SyncOfflineRegen(b, "fuel", 300_000);
                    Assert(inv.ClawbackPaid(b, "fuel", 0, "refund", refund, now) == 0 && inv.LedgerCount == 2, "zero refund mutated ledger");
                    Assert(inv.ClawbackPaid(b, "fuel", 3, "refund", refund, now) == 2, "refund exceeded paid balance");
                    Assert(save.Commit(b).Succeeded, "refund save failed");
                }
                save.LoadForCurrentSession();
                using var check = save.BeginBatch(SaveBucket.HotProgress);
                Assert(inv.SyncOfflineRegen(check, "fuel", now) == 0, "refund left pending regeneration");
                Assert(inv.GetBalance("fuel").Free == (elapsed == 90_000 ? 2 : 3) && inv.GetBalance("fuel").Paid == 0,
                    "regeneration exceeded pre-refund capacity");
                long next = now + (elapsed == 90_000 ? 30_000 : 60_000);
                Assert(inv.SyncOfflineRegen(check, "fuel", next - 1) == 0, "early regeneration");
                Assert(inv.SyncOfflineRegen(check, "fuel", next) == 1, "lost partial interval or incorrect cap reset");
                Assert(save.Commit(check).Succeeded, "sync failed");
            }
        }

        private static void CheckFullAnchor(bool refund)
        {
            var inv = new DualLedgerInventoryModel();
            inv.ConfigureOfflineRegen(new RegenResourceConfig("fuel", 5, 60_000));
            var save = new ShardedSaveService(new InMemoryBucketStore(), SignIn("regen"),
                new ISaveableModel[] { inv });
            save.LoadForCurrentSession();
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                inv.Grant(b, "fuel", 5, refund, "seed", OperationId.Compose("seed", "1"), 100_000);
                inv.SyncOfflineRegen(b, "fuel", 100_000);
                if (refund)
                    Assert(inv.ClawbackPaid(b, "fuel", 2, "refund", OperationId.Compose("refund", "1"), 400_000) == 2, "refund failed");
                else
                    Assert(inv.TrySpendBundle(b, new[] { new ItemAmount("fuel", 2) }, SpendOrder.FreeOnly,
                        "play", OperationId.Compose("play", "1"), 10_000), "spend failed");
                Assert(save.Commit(b).Succeeded, "save failed");
            }
            save.LoadForCurrentSession();
            using var check = save.BeginBatch(SaveBucket.HotProgress);
            long start = refund ? 400_000 : 100_000;
            Assert(inv.SyncOfflineRegen(check, "fuel", start + 59_999) == 0, "unearned regeneration after reload");
            Assert(inv.SyncOfflineRegen(check, "fuel", start + 60_000) == 1, "incorrect next tick");
            Assert(save.Commit(check).Succeeded, "sync failed");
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
                inv.Grant(b, "gems", 30, isPaid: false, "quest", OperationId.Compose("q", "1"), 1000);
                inv.Grant(b, "gems", 50, isPaid: true, "iap:gems", OperationId.Compose("iap", "1"), 1001);
                inv.Grant(b, "coins", 100, isPaid: false, "level", OperationId.Compose("lv", "1"), 1002);

                var spent = inv.TrySpendBundle(b, new[] { new ItemAmount("gems", 40), new ItemAmount("coins", 60) }, SpendOrder.FreeFirst, "shop", OperationId.Compose("sh", "1"), 1003);
                Assert(spent && inv.GetBalance("gems").Free == 0 && inv.GetBalance("gems").Paid == 40 && inv.GetTotal("coins") == 40, "Dual-ledger bundle spend mismatch");

                var failBundle = inv.TrySpendBundle(b, new[] { new ItemAmount("coins", 10), new ItemAmount("gems", 999) }, SpendOrder.FreeFirst, "shop", OperationId.Compose("sh", "2"), 1004);
                Assert(!failBundle && inv.GetTotal("coins") == 40, "Atomic bundle spend leaked partial deduction!");

                var overflow = inv.Grant(b, "energy", 15, isPaid: false, "gift", OperationId.Compose("g", "1"), 1005, allowOverflow: false);
                Assert(inv.GetTotal("energy") == 10 && overflow == 5, $"Expected energy=10 overflow=5, got {inv.GetTotal("energy")}/{overflow}");

                inv.AddUniqueItem(b, "u1", "boost_2x", expiresAtUtcMs: 2000);
                inv.AddUniqueItem(b, "u2", "permanent_skin", expiresAtUtcMs: 0);
                Assert(inv.PruneExpiredUniqueItems(b, 2500) == 1 && inv.UniqueItems.Count == 1, "Expired unique item prune failed");
                inv.AddUniqueItem(b, "demo", "consumable", expiresAtUtcMs: 0);
                Assert(inv.HasUniqueItem("demo") && inv.TryRemoveUniqueItem(b, "demo") &&
                       !inv.HasUniqueItem("demo") && !inv.TryRemoveUniqueItem(b, "demo"), "unique consume replay");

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

            var checkInStandalone = new CheckInService(checkInModel, save, claims, clock, optionalFulfillment: null);
            Assert(checkInStandalone.ClaimToday(RewardSpec.Local("coins", 100), OperationId.Compose("ci", "d1")).Succeeded && checkInStandalone.ClaimedDays == 1, "Standalone CheckIn failed");
            Assert(!checkInStandalone.CanClaimToday(), "Second check-in same day must be blocked");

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

            Assert(inv.GetTotal("coins") == 700, $"Expected 700 coins, got {inv.GetTotal("coins")}");
        }

        private static void TrustedClock_ServerAnchor_RollbackDetection_And_DevOffset()
        {
            var rawClock = new FakeClock { UtcMs = 1_700_000_500_000L, MonoMs = 10_000L };
            var faults = new RuntimeSimulationFaultSource();
            var trusted = new TrustedClockService(rawClock, _ => UniTask.FromResult<long?>(1_700_001_000_000L), faults);

            Assert(trusted.TrustState == ClockTrustState.LocalUnverified, "Initial state should be LocalUnverified");
            rawClock.UtcMs -= 600_000L;
            var clamped = trusted.UtcNowMilliseconds;
            Assert(trusted.TrustState == ClockTrustState.RollbackDetected && clamped == 1_700_000_500_000L,
                "Wall-clock rollback must be detected and clamped");

            Assert(trusted.RefreshServerAnchorAsync().GetAwaiter().GetResult(), "Server anchor refresh failed");
            Assert(trusted.TrustState == ClockTrustState.ServerAnchored, "Should be ServerAnchored");
            rawClock.MonoMs += 5_000L;
            rawClock.UtcMs = 1_000L;
            Assert(trusted.UtcNowMilliseconds == 1_700_001_005_000L, "ServerAnchored clock must advance purely by monotonic delta");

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

            windowScope.Dispose();
            Assert(windowScope.Token.IsCancellationRequested && !txScope.Token.IsCancellationRequested && txDisposed == 0,
                "Closing a Window must NEVER cancel an active commercial Transaction!");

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
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, inv });
            save.LoadForCurrentSession();

            var simProv = new DevSimAdMediationProvider(faults);
            var attr = new RecordingAttribution();
            var consent = new FakeConsent { Allows = true };
            var revBridge = new RevenueAttributionBridge(consent, new IAttributionProvider[] { attr });
            var settings = new AdPolicySettings
            {
                MinLevelForInterstitial = 1,
                RequireTutorialCompleted = true,
                InterstitialCooldownSeconds = 10,
                PostRewardedCooldownSeconds = 60
            };
            var freq = new AdFrequencyTracker(save, null, clock, session);
            using var pres = new AdPresentationCoordinator(simProv, consent, faults: faults, revenueBridge: revBridge);
            var ctxProvider = new MutableAdContextProvider { PlayerLevel = 5, TutorialCompleted = false };
            using var pipe = new AdPolicyPipeline(
                settings,
                AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq, simProv, consent: consent, faults: faults),
                clock: clock,
                contextProvider: ctxProvider);
            var inter = new InterstitialAdService(pipe, pres, freq);
            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock));
            var rv = new RewardedAdService(pres, save, claims, quotes, monFulfill, freq, settings);

            var placement = new AdPlacementContext("lvl_end", "inter_1");

            // 1. Novice protection blocks interstitial until TutorialCompleted = true
            var nov = inter.Evaluate(in placement);
            Assert(!nov.Allowed && nov.Steps.Any(s => s.RuleName == "TutorialCompleted" && !s.Passed), "TutorialCompleted novice protection failed");

            // 2. Complete tutorial, watch Rewarded Ad -> forwards ILRD to RevenueAttributionBridge & starts PostRewardedCooldown
            ctxProvider.TutorialCompleted = true;
            var rvReq = RewardedAdRequest.Single("rv_bonus", OperationId.Compose("rv", "a1"), "coins", 50);
            var rvRes = rv.ShowQuotedAsync(rvReq).GetAwaiter().GetResult();
            Assert(rvRes.Succeeded && inv.GetTotal("coins") == 50 && attr.AdRevenues.Count == 1,
                "DevSim rewarded ad or RevenueAttributionBridge fanout failed");

            var postRv = inter.Evaluate(in placement);
            Assert(!postRv.Allowed && postRv.Steps.Any(s => s.RuleName == "PostRewardedCooldown" && !s.Passed),
                "PostRewardedCooldown failed to suppress interstitial after rewarded ad");

            // 3. Advance past PostRewardedCooldown, enable SimulateOffline -> blocked by live ISimulationFaultSource!
            clock.MonoMs += 65_000L;
            faults.SetSnapshot(new SimulationFaultSnapshot(true, 0, false, false, false, 0));
            var off = inter.Evaluate(in placement);
            Assert(!off.Allowed && off.Steps.Any(s => s.RuleName == "ProviderReadiness" && !s.Passed),
                "Live ISimulationFaultSource.SimulateOffline did not block interstitial");
        }

        private static void FaultPlaybook_PurchaseLost_CrashReload_SwitchB_SwitchA_RecoverOnce()
        {
            var store = new InMemoryBucketStore();
            var faults = new RuntimeSimulationFaultSource();
            var gw = new FakeVerificationGateway();
            var chan = new DevSimPurchaseChannel(faults);

            PlayerSessionService MakeSession(string playerId)
            {
                var s = new PlayerSessionService();
                s.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse(playerId)), true);
                return s;
            }

            (PurchaseService iap, DualLedgerInventoryModel inv) BootProcess(PlayerSessionService sess)
            {
                var claims = new LocalClaimLedgerModel();
                var pending = new PendingFulfillmentLedgerModel();
                var orders = new PendingOrderLedgerModel();
                var ents = new EntitlementLedgerModel();
                var inv = new DualLedgerInventoryModel();
                var save = new ShardedSaveService(store, sess, new ISaveableModel[] { claims, pending, orders, ents, inv });
                save.LoadForCurrentSession();
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv));
                var entSvc = new EntitlementService(save, ents);
                var proc = new PurchaseOrderProcessor(chan, gw, save, orders, entSvc, monFulfill);
                var iap = new PurchaseService(chan, gw, sess, save, orders, proc, entSvc, monFulfill, faults: faults);
                return (iap, inv);
            }

            var report = SimulationScenarioRunner.Run("PurchaseResponseLost_AccountSwitch_Recovery", faults, new[]
            {
                new SimulationStep(
                    "1. Player A purchases while response/ack drops",
                    _ => chan.SimulateResponseLostAfterStoreSuccess = true,
                    () =>
                    {
                        var sessA = MakeSession("playbook_A");
                        var (iapA, invA) = BootProcess(sessA);
                        var res = iapA.PurchaseAsync("gems_500").GetAwaiter().GetResult();
                        return chan.DispatchCount == 1 && res.IsPendingRecovery && invA.GetBalance("gems").Paid == 100;
                    }),
                new SimulationStep(
                    "2. Crash/Reload as Player B -> RecoverPendingAsync MUST NOT leak A's grant to B",
                    _ => chan.SimulateResponseLostAfterStoreSuccess = false,
                    () =>
                    {
                        var sessB = MakeSession("playbook_B");
                        var (iapB, invB) = BootProcess(sessB);
                        iapB.RecoverPendingAsync().GetAwaiter().GetResult();
                        return invB.GetBalance("gems").Paid == 0;
                    }),
                new SimulationStep(
                    "3. Switch back to Player A -> RecoverPendingAsync completes ack idempotently with ZERO double grant",
                    null,
                    () =>
                    {
                        var sessA2 = MakeSession("playbook_A");
                        var (iapA2, invA2) = BootProcess(sessA2);
                        var rec = iapA2.RecoverPendingAsync().GetAwaiter().GetResult();
                        iapA2.RecoverPendingAsync().GetAwaiter().GetResult();
                        return rec.Succeeded && chan.DispatchCount == 1 && invA2.GetBalance("gems").Paid == 100;
                    })
            });
            Assert(report.Succeeded, "Fault Playbook failed: " + string.Join("; ", report.FailureMessages));
        }

        private static void Bff_LateTimeResponseDoesNotRewindClock()
        {
            var clock = new TrustedClockService(new ManualClock());
            var slow = new UniTaskCompletionSource<HttpResponse>();
            var cancelled = new UniTaskCompletionSource<HttpResponse>();
            int calls = 0;
            var transport = new AsyncStubHttpTransport((req, ct) =>
            {
                switch (++calls)
                {
                    case 1: return slow.Task;
                    case 2: return UniTask.FromResult(new HttpResponse(200, "{\"serverUtcMs\":20000}"));
                    case 3: return cancelled.Task;
                    default: return UniTask.FromResult(new HttpResponse(200, "{\"serverUtcMs\":0}"));
                }
            });
            var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport), clock);
            var first = client.FetchServerTimeUtcMsAsync();
            Assert(client.FetchServerTimeUtcMsAsync().GetAwaiter().GetResult() == 20000, "Second anchor missing");
            slow.TrySetResult(new HttpResponse(200, "{\"serverUtcMs\":10000}"));
            Assert(first.GetAwaiter().GetResult() == null && clock.LastServerAnchorUtcMs == 20000,
                "Late response rewound trusted clock");
            using var cancel = new CancellationTokenSource();
            var pending = client.FetchServerTimeUtcMsAsync(cancel.Token);
            cancel.Cancel();
            cancelled.TrySetResult(new HttpResponse(200, "{\"serverUtcMs\":30000}"));
            try { pending.GetAwaiter().GetResult(); Assert(false, "Caller cancellation ignored"); }
            catch (OperationCanceledException) { }
            Assert(client.FetchServerTimeUtcMsAsync().GetAwaiter().GetResult() == null &&
                clock.LastServerAnchorUtcMs == 20000, "Invalid or cancelled response replaced anchor");
        }

        private static void Bff_MigrationProof()
        {
            const string good = "{\"status\":\"migrated\",\"migrationId\":\"move\",\"fromGuestScopeId\":\"guest\",\"toAuthScopeId\":\"member\"}";
            int guests = 0, members = 0, moves = 0;
            string response = good;
            bool rejectProof = false;
            var transport = new StubHttpTransport(req =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                {
                    bool guest = req.JsonBody.Contains("\"guest\"");
                    string owner = guest ? "guest" : "member";
                    int version = guest ? ++guests : ++members;
                    return new HttpResponse(200, "{\"scopeId\":\"" + owner + "\",\"token\":\"" + owner + version + "\"}");
                }
                moves++;
                return rejectProof || req.JsonBody.Contains("\"guest1\"")
                    ? new HttpResponse(401, "{\"error\":\"guest_session_proof_required\"}")
                    : new HttpResponse(200, response);
            });
            var cloud = new HttpCloudSaveTransport(new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport)));
            OperationResult Move() => cloud.MigrateGuestAsync("guest", "member", "move", default).GetAwaiter().GetResult();
            Assert(Move().Succeeded && guests == 2 && members == 1 && moves == 2, "Only the expired guest proof must refresh");
            foreach (var invalid in new[] { "{}", good.Replace("migrated", "pending"), good.Replace("move", "other"),
                good.Replace("guest", "wrong"), good.Replace("member", "wrong") })
            {
                response = invalid;
                Assert(Move().IsPendingRecovery, "An unverified acknowledgment must not authorize local deletion");
            }
            int before = moves;
            rejectProof = true;
            Assert(!Move().Succeeded && moves == before + 2 && members == 1, "Guest proof retry must be bounded");
        }

        private static void Bff_CloudDocumentsRequireMatchingOwnerBucketAndVersion()
        {
            const string good = "{\"scopeId\":\"owner\",\"bucket\":\"ColdArchive\",\"version\":1,\"payloadBase64\":\"AQ==\"}";
            string response = good;
            int code = 200;
            var transport = new StubHttpTransport(req => req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal)
                ? new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"valid\"}")
                : new HttpResponse(code, response));
            var cloud = new HttpCloudSaveTransport(new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport)));
            bool Read() => cloud.GetLatestBucketAsync("owner", SaveBucket.ColdArchive, default).GetAwaiter().GetResult().Succeeded;
            bool Write() => cloud.PutBucketCasAsync("owner", SaveBucket.ColdArchive, 0, "AQ==", null, default).GetAwaiter().GetResult().Succeeded;
            Assert(Read() && Write(), "Valid save refused");
            foreach (string invalid in new[] { "{}", good.Replace("owner", "OTHER"), good.Replace("ColdArchive", "HotProgress"),
                good.Replace("\"bucket\":\"ColdArchive\",", ""), good.Replace(":1", ":-1"), good.Replace(":1", ":\"1\""),
                good.Replace("\"AQ==\"", "false"), good.Replace("\"version\":1,", "") })
            {
                response = invalid;
                code = 200;
                Assert(!Read() && !Write(), "Invalid document accepted");
                code = 409;
                response = "{\"error\":\"version_conflict\",\"remote\":" + invalid + "}";
                Assert(!Write(), "Invalid conflict accepted");
            }
            code = 200;
            response = good.Replace(":1", ":42");
            Assert(!Write(), "Unrelated acknowledgement advanced version");
            response = good.Replace("AQ==", "Ag==");
            Assert(!Write(), "Different write treated as successful");
        }

        private static void Bff_RejectsUnboundSessionBeforeDataAccess()
        {
            foreach (var body in new[] {
                "{\"token\":\"wrong\",\"scopeId\":\"OWNER\"}",
                "{\"token\":\"wrong\"}", "{\"token\":123,\"scopeId\":\"owner\"}",
                "{\"token\":\"  \",\"scopeId\":\"owner\"}", "{\"token\":\"wrong\",\"scopeId\":123}" })
            {
                int auth = 0, data = 0;
                var transport = new StubHttpTransport(req =>
                {
                    if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                    {
                        auth++;
                        return new HttpResponse(200, body);
                    }
                    data++;
                    return new HttpResponse(200, "{}");
                });
                var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
                var scope = body.Contains("\"scopeId\":123") ? "123" : "owner";
                var read = client.GetAuthenticatedAsync(scope, "/v1/save").GetAwaiter().GetResult();
                var write = client.PostAuthenticatedAsync(scope, "/v1/save", "{}").GetAwaiter().GetResult();
                Assert(!read.IsSuccess && !write.IsSuccess && auth == 2 && data == 0, "Invalid session reached save or was cached");
            }
        }

        private static void Bff_CancelledLoginCannotSeedCache()
        {
            // Case 1: Cancelled caller unblocks and a new caller arrives BEFORE the stale HTTP response returns.
            // Without atomic eviction on last-waiter cancellation, the new caller joins the cancelled InFlightAuth and throws.
            {
                int calls = 0;
                var gate = new UniTaskCompletionSource<HttpResponse>();
                var transport = new AsyncStubHttpTransport((req, ct) => ++calls == 1 ? gate.Task :
                    UniTask.FromResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"fresh\"}")));
                var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
                using var cancel = new CancellationTokenSource();
                var pending = client.EnsureScopeTokenAsync("owner", cancel.Token);
                cancel.Cancel();
                try { pending.GetAwaiter().GetResult(); Assert(false, "Cancelled session was returned"); }
                catch (OperationCanceledException) { }
                Assert(client.EnsureScopeTokenAsync("owner").GetAwaiter().GetResult() == "fresh" && calls == 2,
                    "New caller after last-waiter cancellation must not join cancelled in-flight auth");
                gate.TrySetResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"stale\"}"));
                Assert(client.EnsureScopeTokenAsync("owner").GetAwaiter().GetResult() == "fresh" && calls == 2,
                    "Late completion of cancelled login must not overwrite fresh cached token");
            }

            // Case 2: Stale response arrives immediately after cancel before caller resumes.
            {
                int calls = 0;
                var gate = new UniTaskCompletionSource<HttpResponse>();
                var transport = new AsyncStubHttpTransport((req, ct) => ++calls == 1 ? gate.Task :
                    UniTask.FromResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"fresh\"}")));
                var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
                using var cancel = new CancellationTokenSource();
                var pending = client.EnsureScopeTokenAsync("owner", cancel.Token);
                cancel.Cancel();
                gate.TrySetResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"stale\"}"));
                try { pending.GetAwaiter().GetResult(); Assert(false, "Cancelled session was returned"); }
                catch (OperationCanceledException) { }
                Assert(client.EnsureScopeTokenAsync("owner").GetAwaiter().GetResult() == "fresh" && calls == 2,
                    "Cancelled session was reused");
                try { client.EnsureScopeTokenAsync("owner", cancel.Token).GetAwaiter().GetResult(); Assert(false, "Cancelled cache hit"); }
                catch (OperationCanceledException) { }
            }
        }

        private static void Bff_PostHeadersBoundBeforeAuthentication()
        {
            var auth = new UniTaskCompletionSource<HttpResponse>();
            var refresh = new UniTaskCompletionSource<HttpResponse>();
            using var refreshing = new ManualResetEventSlim();
            var seen = new List<string>();
            int calls = 0;
            var transport = new AsyncStubHttpTransport(async (req, ct) =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                {
                    if (++calls == 1) return await auth.Task;
                    refreshing.Set();
                    return await refresh.Task;
                }
                seen.Add(req.Headers["Authorization"] + "/" + req.Headers["X-Server-Authority-Token"]);
                return new HttpResponse(seen.Count == 1 ? 401 : 200, "{}");
            });
            var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
            var headers = new Dictionary<string, string> { ["X-Server-Authority-Token"] = "first" };
            var pending = client.PostAuthenticatedAsync("owner", "/v1/save", "{}", extraHeaders: headers);
            headers["X-Server-Authority-Token"] = "second";
            auth.TrySetResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"old\"}"));
            Assert(refreshing.Wait(5000) && calls == 2 && seen.Count == 1, "Expected a single refresh in flight");
            headers["X-Server-Authority-Token"] = "third";
            refresh.TrySetResult(new HttpResponse(200, "{\"scopeId\":\"owner\",\"token\":\"new\"}"));
            Assert(pending.GetAwaiter().GetResult().IsSuccess &&
                seen.SequenceEqual(new[] { "Bearer old/first", "Bearer new/first" }),
                "Caller changed the proof during authentication or retry");
            headers["aUtHoRiZaTiOn"] = "Bearer stale";
            var invalid = client.PostAuthenticatedAsync("other", "/v1/save", "{}", extraHeaders: headers).GetAwaiter().GetResult();
            Assert(invalid.StatusCode == 0 && invalid.Error == "reserved_authorization_header" &&
                calls == 2 && seen.Count == 2, "Reserved header must fail before authentication or upload");
        }

        private static void Bff_RefreshRejectsForeignOwner()
        {
            int auth = 0, writes = 0;
            var transport = new StubHttpTransport(req =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                    return new HttpResponse(200, ++auth == 2 ? "{\"scopeId\":\"other\",\"token\":\"foreign\"}" :
                        "{\"scopeId\":\"owner\",\"token\":\"valid\"}");
                writes++;
                return new HttpResponse(401, "{}");
            });
            var client = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
            var response = client.PostAuthenticatedAsync("owner", "/v1/save", "{}").GetAwaiter().GetResult();
            Assert(response.StatusCode == 401 && writes == 1 && auth == 2, "Must not replay POST with a foreign session");
            Assert(client.EnsureScopeTokenAsync("owner").GetAwaiter().GetResult() == "valid" && auth == 3,
                "Rejected refresh must not populate cache");
        }

        private static void Bff_ParallelSessionMisses_ShareOneReservationPerScope()
        {
            var calls = 0;
            var pending = new UniTaskCompletionSource<HttpResponse>();
            var transport = new AsyncStubHttpTransport((req, ct) =>
            {
                Interlocked.Increment(ref calls);
                if (req.JsonBody.Contains("\"separate\""))
                    return UniTask.FromResult(new HttpResponse(200, "{\"token\":\"separate-test\",\"scopeId\":\"separate\"}"));
                return pending.Task;
            });
            var bff = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport));
            var readers = new UniTask<string>[48];
            System.Threading.Tasks.Parallel.For(0, readers.Length, i =>
            {
                readers[i] = bff.EnsureScopeTokenAsync("parallel");
            });
            Assert(calls == 1, "Only one HTTP request may own a cache miss per scope");
            var other = bff.EnsureScopeTokenAsync("separate");
            Assert(calls == 2, "Different scopes must authenticate independently");
            pending.TrySetResult(new HttpResponse(200, "{\"token\":\"session-test\",\"scopeId\":\"parallel\"}"));
            foreach (var reader in readers)
                Assert(reader.GetAwaiter().GetResult() == "session-test", "Shared authentication failed");
            Assert(other.GetAwaiter().GetResult() == "separate-test", "Separate scope failed");
            Assert(bff.EnsureScopeTokenAsync("parallel").GetAwaiter().GetResult() == "session-test" && calls == 2,
                "Cache must remain populated after completion");
        }

        private static HttpPurchaseVerificationGateway TestOrderGateway(GoBffProtocolTransport transport)
            => new HttpPurchaseVerificationGateway(new BffSessionClient(
                new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 0)));

        private const string PushOrder = "{\"scopeId\":\"owner\",\"storeId\":\"wechat_midas\",\"productId\":\"gems_500\"," +
            "\"protocolFamily\":\"OrderPrecreatePushPoll\",\"orderId\":\"order1\",\"status\":\"PENDING\"}";

        private static void Iap_PrecreateRequiresBinding()
        {
            var transport = new GoBffProtocolTransport();
            var gateway = TestOrderGateway(transport);
            foreach (var body in new[] {
                "{\"orderId\":\"order1\",\"status\":\"PENDING\"}",
                PushOrder.Replace("owner", "other"), PushOrder.Replace("wechat_midas", "douyin_pay"),
                PushOrder.Replace("gems_500", "other"), PushOrder.Replace("OrderPrecreatePushPoll", "ReceiptPull"),
                PushOrder.Replace("\"order1\"", "123")
            })
            {
                transport.PrecreateOverride = body;
                var result = gateway.PrecreateOrderAsync("owner", "gems_500", "wechat_midas", default).GetAwaiter().GetResult();
                Assert(result.IsPendingRecovery && result.Value == null, "Unbound order reached checkout: " + body);
            }
        }

        private static void Iap_ReceiptRequiresBinding()
        {
            var transport = new GoBffProtocolTransport();
            var gateway = TestOrderGateway(transport);
            const string paid = "{\"orderId\":\"server1\",\"scopeId\":\"owner\",\"storeId\":\"apple\",\"productId\":\"pack\"," +
                "\"protocolFamily\":\"ReceiptPull\",\"clientOrderId\":\"local1\",\"status\":\"PAID\",\"entitlementId\":\"vip\"}";
            foreach (var body in new[] {
                paid.Replace("local1", "local2"), paid.Replace("owner", "someone_else"),
                paid.Replace("pack", "other"), paid.Replace("apple", "google"),
                paid.Replace("ReceiptPull", "OrderPrecreatePushPoll"), paid.Replace("\"local1\"", "null"),
                paid.Replace("owner", "other").Replace("PAID", "REFUNDED")
            })
            {
                transport.ReceiptOverride = body;
                var result = gateway.VerifyReceiptAsync("owner", "local1", "pack", "apple", "test", default).GetAwaiter().GetResult();
                Assert(result.IsPendingRecovery && result.Value == null, "Unbound receipt changed settlement: " + body);
            }
            transport.ReceiptOverride = paid;
            Assert(gateway.VerifyReceiptAsync("owner", "local1", "pack", "apple", "test", default)
                .GetAwaiter().GetResult().Value.EntitlementId == "vip", "Valid entitlement-only order");
        }

        private static void Iap_PollRejectsPartialGrants()
        {
            var transport = new GoBffProtocolTransport();
            var gateway = TestOrderGateway(transport);
            foreach (var body in new[] { PushOrder.Replace("owner", "wrong"), PushOrder.Replace("gems_500", "other"),
                PushOrder.Replace("wechat_midas", "douyin_pay"), PushOrder.Replace("OrderPrecreatePushPoll", "ReceiptPull") })
            {
                transport.PollOverride = body.Replace("PENDING", "REFUNDED");
                var result = gateway.PollOrderStatusAsync("owner", "order1", "gems_500", "wechat_midas", default).GetAwaiter().GetResult();
                Assert(result.IsPendingRecovery && result.Value == null, "Unbound refund closed order: " + body);
            }
            var prefix = PushOrder.Replace("PENDING", "PAID").TrimEnd('}') + ",";
            const string good = "{\"itemId\":\"gems\",\"amount\":5,\"authority\":\"Local\",\"origin\":\"Paid\"}";
            foreach (var fields in new[] {
                "\"grants\":[" + good + ",null]", "\"grants\":[" + good + ",{}]",
                "\"grants\":[" + good.Replace("Local", "unknown") + "]",
                "\"grants\":[" + good.Replace("Paid", "unknown") + "]",
                "\"grants\":[" + good.Replace(":5", ":1.25") + "]",
                "\"grantItemId\":\"gems\",\"grantAmount\":\"100\"",
                "\"grants\":false,\"grantItemId\":\"gems\",\"grantAmount\":500",
                "\"entitlementId\":123", "\"grants\":[]"
            })
            {
                transport.PollOverride = prefix + fields + "}";
                var result = gateway.PollOrderStatusAsync("owner", "order1", default).GetAwaiter().GetResult();
                Assert(result.IsPendingRecovery && result.Value == null, "Partial grant accepted: " + fields);
            }
        }

        private static void Bff_UnconfiguredOriginFailsWithoutTransport()
        {
            var calls = 0;
            var http = new UnityHttpService(transport: new StubHttpTransport(req =>
            {
                Assert(!req.Headers.ContainsKey("Authorization"), "Default credential leaked without a trusted origin");
                calls++;
                return new HttpResponse(200, "ok");
            }), backoffDelay: (_, __) => throw new Exception("Missing origin must not retry"));
            var bff = new BffSessionClient(http);
            var auth = bff.AuthenticateScopeAsync("guest").GetAwaiter().GetResult();
            Assert(auth.Reason == ErrorCode.NetworkUnavailable, "Missing origin must not authenticate");
            Assert(bff.FetchServerTimeUtcMsAsync().GetAwaiter().GetResult() == null, "No server clock without origin");
            var cloud = new HttpCloudSaveTransport(bff).GetLatestAsync("guest", CancellationToken.None).GetAwaiter().GetResult();
            Assert(!cloud.Succeeded && calls == 0, "Unconfigured cloud must not look like an empty save");
            var response = http.GetAsync("/v1/time").GetAwaiter().GetResult();
            Assert(response.StatusCode == 0 && response.Error == "base_origin_missing", "Missing configuration diagnostic");
            try { http.GetAsync("/v1/time", ct: new CancellationToken(true)).GetAwaiter().GetResult(); Assert(false, "Cancellation lost"); }
            catch (OperationCanceledException) { }
            http.SetDefaultHeader("Authorization", "Bearer test");
            Assert(http.GetAsync("https://example.org/file").GetAwaiter().GetResult().IsSuccess && calls == 1,
                "Explicit public URL must still work without sending default credentials");
        }

        private static void BffSession_HttpCloud_And_HttpPurchaseGateway_OverUnityHttpService()
        {
            var transport = new GoBffProtocolTransport();
            var http = new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 1,
                backoffDelay: (_, __) => UniTask.CompletedTask);
            var bffSession = new BffSessionClient(http);
            var cloudTransport = new HttpCloudSaveTransport(bffSession);
            var iapGateway = new HttpPurchaseVerificationGateway(bffSession);
            var scope = "com.studio.ultra|app|http_u1";

            // 1. Auth + Cloud CAS Put v0->v1 + 409 conflict on stale v0 + GetLatest
            var put1 = cloudTransport.PutCasAsync(scope, 0, "UEFZMQ==", CancellationToken.None).GetAwaiter().GetResult();
            Assert(put1.Succeeded && put1.Value.Succeeded && put1.Value.NewVersion == 1, "HttpCloudSaveTransport PutCas v0->v1 failed");

            var conflict = cloudTransport.PutCasAsync(scope, 0, "U1RBTEU=", CancellationToken.None).GetAwaiter().GetResult();
            Assert(conflict.Succeeded && conflict.Value.Conflict && conflict.Value.RemoteDocument.Version == 1, "409 conflict parse failed");

            var latest = cloudTransport.GetLatestAsync(scope, CancellationToken.None).GetAwaiter().GetResult();
            Assert(latest.Succeeded && latest.Value.Version == 1 && latest.Value.PayloadBase64 == "UEFZMQ==", "GetLatest failed");

            // 2. Family A verify receipt -> PAID + no_ads + 100 paid gems
            var fa = iapGateway.VerifyReceiptAsync(scope, "local_1", "no_ads_pack", "apple", "rcpt_http_1", CancellationToken.None).GetAwaiter().GetResult();
            Assert(fa.Succeeded && fa.Value.EntitlementId == "no_ads" &&
                   fa.Value.Rewards.Items[0].Amount == 100 && fa.Value.Rewards.Items[0].Origin == CurrencyOrigin.Paid,
                "HttpPurchaseVerificationGateway Family A failed");

            // 3. Family B precreate -> PENDING poll -> server push -> PAID poll
            var pre = iapGateway.PrecreateOrderAsync(scope, "gems_500", "wechat_midas", CancellationToken.None).GetAwaiter().GetResult();
            Assert(pre.Succeeded && !string.IsNullOrEmpty(pre.Value), "Family B precreate failed");
            foreach (var status in new[] { "PAID", "CANCELLED", "REFUNDED", "", "UNKNOWN" })
            {
                transport.PrecreateOverride = PushOrder.Replace("owner", scope).Replace("PENDING", status);
                var closed = iapGateway.PrecreateOrderAsync(scope, "gems_500", "wechat_midas", "prior", CancellationToken.None).GetAwaiter().GetResult();
                Assert(status == "" || status == "UNKNOWN" ? closed.IsPendingRecovery : closed.Status == OperationStatus.Rejected,
                    "Old precreate response reopened checkout: " + status);
            }
            transport.PrecreateOverride = null;
            var pollPending = iapGateway.PollOrderStatusAsync(scope, pre.Value, CancellationToken.None).GetAwaiter().GetResult();
            Assert(pollPending.Succeeded && pollPending.Value.IsPendingServerPush, "Expected PENDING before webhook push");
            Assert(pollPending.Value.Rewards == null, "Pending orders cannot expose a grant");
            foreach (var invalid in new[] { "{}", "{\"status\":\"PAID\"}", "{\"orderId\":\"other\",\"status\":\"PAID\"}", "{\"orderId\":\"ordB_http1\",\"status\":\"UNKNOWN\"}" })
            {
                transport.PollOverride = invalid;
                var rejected = iapGateway.PollOrderStatusAsync(scope, pre.Value, CancellationToken.None).GetAwaiter().GetResult();
                Assert(rejected.IsPendingRecovery && rejected.Value == null, "Unverified response must not grant rewards");
            }
            transport.PollOverride = null;
            transport.ConfirmOrder(pre.Value);
            var pollPaid = iapGateway.PollOrderStatusAsync(scope, pre.Value, CancellationToken.None).GetAwaiter().GetResult();
            Assert(pollPaid.Succeeded && !pollPaid.Value.IsPendingServerPush && pollPaid.Value.Rewards.Items[0].Amount == 500, "Expected PAID 500 gems after push");
        }

        private static void Privacy_LatePromptCannotOverrideDecision()
        {
            var reply = new UniTaskCompletionSource<ConsentState>();
            var consent = new LocalConsentService(new ConsentPrefsModel(), promptBridge: _ => reply.Task);
            int changes = 0;
            consent.ConsentChanged += () => changes++;
            var pending = consent.EnsureConsentAsync();
            consent.ApplyDecision(ConsentState.Denied);
            reply.TrySetResult(ConsentState.GrantedPersonalized);
            Assert(pending.GetAwaiter().GetResult() == ConsentState.Denied && !consent.AllowsThirdPartySdks && changes == 1,
                "A late prompt reopened the SDK gate after an explicit denial");

            var next = new UniTaskCompletionSource<ConsentState>();
            var reset = new LocalConsentService(new ConsentPrefsModel(), promptBridge: _ => next.Task);
            var stale = reset.EnsureConsentAsync();
            reset.ApplyDecision(ConsentState.Unknown);
            next.TrySetResult(ConsentState.GrantedNonPersonalized);
            Assert(stale.GetAwaiter().GetResult() == ConsentState.Unknown && !reset.AllowsThirdPartySdks,
                "Resetting consent must invalidate any previously displayed prompt");

        }

        private static void Privacy_CancelledPromptCannotGrant()
        {
            var reply = new UniTaskCompletionSource<ConsentState>();
            int prompts = 0;
            var consent = new LocalConsentService(new ConsentPrefsModel(), promptBridge: _ => { prompts++; return reply.Task; });
            using var source = new CancellationTokenSource();
            var pending = consent.EnsureConsentAsync(source.Token);
            source.Cancel();
            reply.TrySetResult(ConsentState.GrantedNonPersonalized);
            bool canceled = false;
            try { pending.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && consent.CurrentState == ConsentState.Unknown && !consent.AllowsThirdPartySdks,
                "An uncooperative bridge granted consent after cancellation");
            try { consent.EnsureConsentAsync(source.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
            Assert(prompts == 1, "An already canceled call opened a prompt");
            Assert(consent.EnsureConsentAsync().GetAwaiter().GetResult() == ConsentState.GrantedNonPersonalized &&
                consent.AllowsThirdPartySdks && prompts == 2, "Fresh prompt was blocked after cancellation");
        }

        private static void Privacy_FailClosedConsent_StandalonePersistence_And_AnalyticsAutoFlush()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 5_000L };
            var store = new InMemoryBucketStore();
            var session = SignIn("consent_u1");
            var bus = new StructEventBus();
            var consentPrefs = new ConsentPrefsModel();
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefs, claims, pending, quotes, inv });
            save.LoadForCurrentSession();

            // 1. Null consent is STRICT Fail-Closed on Ads AND Analytics
            var prov = new FakeAdProvider();
            var presNull = new AdPresentationCoordinator(prov, consent: null);
            var settings = new AdPolicySettings();
            var freq = new AdFrequencyTracker(save, null, clock, session);
            using var pipeNullAds = new AdPolicyPipeline(settings, AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq, prov, consent: null), clock: clock);
            var interNull = new InterstitialAdService(pipeNullAds, presNull, freq);
            using var banNull = new BannerAdService(presNull, null, settings);
            var rvNull = new RewardedAdService(presNull, save, claims, quotes, new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv)), freq);

            var ctx = new AdPlacementContext("end", "inter", playerLevel: 10, tutorialCompleted: true);
            Assert(!interNull.Evaluate(in ctx).Allowed, "Null consent must block interstitial");
            Assert(!banNull.TryShow(), "Null consent must block banner");
            var nullRvReq = RewardedAdRequest.Single("rv", OperationId.Compose("rv", "nullc"), "coins", 10);
            Assert(!rvNull.ShowQuotedAsync(nullRvReq).GetAwaiter().GetResult().Succeeded, "Null consent must block rewarded ad");

            var recEvents = new List<AnalyticsEvent>();
            var pipeNull = new AnalyticsPipelineService(new IAnalyticsSink[] { new RecordingSink(recEvents) }, consent: null);
            Assert(!pipeNull.Track("level_start") && recEvents.Count == 0, "Null consent must block analytics");

            // 2. LocalConsentService (in HCGF.Runtime.Privacy, zero Ads dependency!) persists GrantedNonPersonalized in Prefs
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

        private static void BffAndGateway_StatusSemantics_PerScopeTokens_And_JsonUnescape()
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
                    return new HttpResponse(statusToReturn, "{\"error\":\"transient\"}", statusToReturn.ToString());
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
            var bff = new BffSessionClient(http);
            var cloud = new HttpCloudSaveTransport(bff);
            var iapGw = new HttpPurchaseVerificationGateway(bff);

            foreach (var code in new[] { 401, 408, 429, 503 })
            {
                statusToReturn = code;
                var vr = iapGw.VerifyReceiptAsync("sA", "ord1", "gems_500", "apple", "rcpt1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(vr.IsPendingRecovery, $"HTTP {code} must return PendingRecovery, got {vr.Status}");
            }

            var gA = cloud.GetLatestAsync("scope_A", CancellationToken.None).GetAwaiter().GetResult();
            var gB = cloud.GetLatestAsync("scope_B", CancellationToken.None).GetAwaiter().GetResult();
            var gA2 = cloud.GetLatestAsync("scope_A", CancellationToken.None).GetAwaiter().GetResult();
            Assert(gA.Succeeded && gB.Succeeded && gA2.Succeeded, "Per-scope GET failed");
            Assert(seenAuthByScope["scope_A"] == "Bearer tok_scope_A" && seenAuthByScope["scope_B"] == "Bearer tok_scope_B",
                "Per-scope Bearer tokens leaked or collided!");
            Assert(gA.Value.PayloadBase64 == "a\"b\\c", "JSON unescape failed: " + gA.Value.PayloadBase64);
        }

        private static void PurchaseMutex_QuoteRetry_And_EconomyClawbackIdempotency()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 10_000L };
            var store = new InMemoryBucketStore();
            var session = SignIn("w2_u1");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, orders, ents, inv });
            save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, fulfill);
            var entSvc = new EntitlementService(save, ents);

            // 1. FrozenQuote: Cancelled can be retried cleanly with same opId
            var adProv = new FakeAdProvider { NextRewardedResult = OperationResult.Cancelled("user_closed") };
            var pres = new AdPresentationCoordinator(adProv, new FakeConsent { Allows = true });
            var rv = new RewardedAdService(pres, save, claims, quotes, monFulfill, new AdFrequencyTracker(save, null, clock, session));
            var retryOp = OperationId.Compose("rv", "retry_same_op");
            var req = RewardedAdRequest.Single("rv_slot", retryOp, "coins", 75);
            var firstAttempt = rv.ShowQuotedAsync(req).GetAwaiter().GetResult();
            Assert(firstAttempt.IsCancelled && inv.GetTotal("coins") == 0, "Cancelled ad should not grant");
            adProv.NextRewardedResult = OperationResult.Completed("ok");
            var retryAttempt = rv.ShowQuotedAsync(req).GetAwaiter().GetResult();
            Assert(retryAttempt.Succeeded && inv.GetTotal("coins") == 75, "Retry of cancelled FrozenQuote failed");

            // 2. Concurrent PurchaseAsync / RecoverPendingAsync mutex blocks double entry
            var gate = new UniTaskCompletionSource<OperationResult<string>>();
            var gatedChan = new GatedPurchaseChannel(gate);
            var gw = new FakeVerificationGateway();
            var proc = new PurchaseOrderProcessor(gatedChan, gw, save, orders, entSvc, monFulfill);
            var iap = new PurchaseService(gatedChan, gw, session, save, orders, proc, entSvc, monFulfill);
            var task1 = iap.PurchaseAsync("no_ads_pack");
            var concurrentPurchase = iap.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            var concurrentRecover = iap.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(concurrentPurchase.Status == OperationStatus.Unavailable && concurrentPurchase.Reason == ErrorCode.Busy, "Concurrent PurchaseAsync must return Busy");
            Assert(concurrentRecover.Status == OperationStatus.Unavailable && concurrentRecover.Reason == ErrorCode.Busy, "Concurrent RecoverPendingAsync must return Busy");
            gate.TrySetResult(OperationResult<string>.Completed("tok_gated"));
            Assert(task1.GetAwaiter().GetResult().Succeeded, "Gated purchase failed");

            // 3. EconomyService ClawbackPaid idempotency
            var eco = new EconomyService(save, inv, claims, clock);
            var clawOp = OperationId.Compose("claw", "c1");
            var c1 = eco.ClawbackPaid("gems", 40, "refund_1", clawOp);
            var c2 = eco.ClawbackPaid("gems", 40, "refund_1", clawOp);
            Assert(c1.Succeeded && c1.Value == 40 && c2.Succeeded && c2.Value == 0 && inv.GetBalance("gems").Paid == 60,
                $"ClawbackPaid idempotency failed: paid={inv.GetBalance("gems").Paid}");
        }

        private static void ReviewFixes_P0_P1_P2_Regressions()
        {
            var clock = new FakeClock { UtcMs = 1_700_000_000_000L, MonoMs = 20_000L };
            var store = new InMemoryBucketStore();
            var session = SignIn("rev_user_a");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, quotes, orders, ents, inv });
            save.LoadForCurrentSession();

            // P0 #1: RewardedAdService detaches authoritative remote fulfillment from caller UI CancellationToken
            using (var uiCts = new CancellationTokenSource())
            {
                var remotePort = new RecordingRemoteFulfillmentPort();
                var adProv = new CancellingOnShowAdProvider(uiCts);
                var pres = new AdPresentationCoordinator(adProv, new FakeConsent { Allows = true });
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock), remotePort);
                var freq = new AdFrequencyTracker(save, null, clock, session);
                var rv = new RewardedAdService(pres, save, claims, quotes, monFulfill, freq);

                var opAuth = OperationId.Compose("rv_auth", "1");
                var reqAuth = new RewardedAdRequest(
                    "rv_vip",
                    opAuth,
                    new RewardSpec(new ItemAmount("vip_gems", 50, AssetAuthority.Authoritative, CurrencyOrigin.Free)));
                var res = rv.ShowQuotedAsync(reqAuth, uiCts.Token).GetAwaiter().GetResult();
                Assert(uiCts.IsCancellationRequested, "Expected UI CT to be cancelled during ad show");
                Assert(res.Succeeded && remotePort.CallCount == 1 && !remotePort.LastCtWasCancelled,
                    $"P0 #1 failed: status={res.Status}, calls={remotePort.CallCount}, ctCancelled={remotePort.LastCtWasCancelled}");
            }

            // P0 #2: RecoverPendingQuotes reconciles pending fulfillment BEFORE checking claims so quote converges to Fulfilled!
            {
                var opCrash = OperationId.Compose("rv_crash", "1");
                var spec = RewardSpec.Local("coins", 120);
                using (var b = save.BeginBatch(SaveBucket.CommercialLedger))
                {
                    quotes.Freeze(b, FrozenRewardQuote.FromRequest(opCrash.Value, "rv_slot", "v1", spec, 100, null));
                    Assert(save.Commit(b).Succeeded, "Freeze commit failed");
                }
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock));
                // Simulate crash right after StageLocalRewards (before HotProgress commit & before MarkApplied)
                Assert(monFulfill.StageLocalRewards(opCrash, "rewarded_ad:rv_slot", spec).Succeeded, "StageLocalRewards failed");
                var pres = new AdPresentationCoordinator(new FakeAdProvider(), new FakeConsent { Allows = true });
                var rv = new RewardedAdService(pres, save, claims, quotes, monFulfill, new AdFrequencyTracker(save, null, clock, session));
                var recoveredCount = rv.RecoverPendingQuotes();
                Assert(recoveredCount == 1 && quotes.Find(opCrash.Value).State == FrozenQuoteState.Fulfilled && inv.GetTotal("coins") == 120,
                    $"P0 #2 failed: recovered={recoveredCount}, state={quotes.Find(opCrash.Value).State}, coins={inv.GetTotal("coins")}");
            }

            // P0 #4: ProcessRefundAsync respects _transactionBusy mutex & atomically updates order + entitlement
            {
                var gate = new UniTaskCompletionSource<OperationResult<string>>();
                var gatedChan = new GatedPurchaseChannel(gate);
                var gw = new FakeVerificationGateway();
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock));
                var revLog = new List<string>();
                var entSvc = new EntitlementService(save, ents, new IEntitlementRevocationHandler[] { new RecordingRevocationHandler(revLog) });
                var proc = new PurchaseOrderProcessor(gatedChan, gw, save, orders, entSvc, monFulfill);
                var iap = new PurchaseService(gatedChan, gw, session, save, orders, proc, entSvc, monFulfill);

                var inFlight = iap.PurchaseAsync("no_ads_pack");
                var busyRefund = iap.ProcessRefundAsync(new EntitlementRevocationContext("no_ads", OperationId.Compose("ref", "busy"))).GetAwaiter().GetResult();
                Assert(busyRefund.Status == OperationStatus.Unavailable && busyRefund.Reason == ErrorCode.Busy,
                    "P0 #4 failed: ProcessRefundAsync must return Busy during active purchase");
                gate.TrySetResult(OperationResult<string>.Completed("tok_p04"));
                var buyRes = inFlight.GetAwaiter().GetResult();
                Assert(buyRes.Succeeded && ents.HasEntitlement("no_ads"), "Purchase failed");

                var refRes = iap.ProcessRefundAsync(new EntitlementRevocationContext("no_ads", OperationId.Compose("ref", "atomic"), buyRes.Receipt)).GetAwaiter().GetResult();
                Assert(refRes.Succeeded && !ents.HasEntitlement("no_ads") && revLog.Count == 1, "Atomic refund failed");
                Assert(orders.TryGetOrder(buyRes.Receipt, out var ordSnap) && ordSnap.State == PurchaseOrderState.Refunded,
                    "P0 #4 failed: order state was not atomically marked Refunded");
            }

            // P0 #5: BannerAdService auto-hides stale banner when account switches to a NoAds owner
            {
                var sessBanner = SignIn("banner_free");
                var bEnts = new EntitlementLedgerModel();
                var bSave = new ShardedSaveService(store, sessBanner, new ISaveableModel[] { bEnts });
                bSave.LoadForCurrentSession();

                // Seed second account with no_ads
                sessBanner.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("banner_vip")), true);
                bSave.LoadForCurrentSession();
                Assert(new EntitlementService(bSave, bEnts).Grant("no_ads").Succeeded, "Seed VIP no_ads failed");

                // Switch back to free account, show banner, then switch to VIP account
                sessBanner.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("banner_free")), true);
                bSave.LoadForCurrentSession();
                var bPres = new AdPresentationCoordinator(new DevSimAdMediationProvider(), new FakeConsent { Allows = true });
                using var banner = new BannerAdService(bPres, bEnts, new AdPolicySettings());
                Assert(banner.TryShow() && banner.IsVisible, "Free user banner should be visible");

                sessBanner.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("banner_vip")), true);
                bSave.LoadForCurrentSession();
                Assert(!banner.IsVisible, "P0 #5 failed: BannerAdService stayed visible after switching to VIP NoAds account");
            }

            // P0 #6: OpportunityEvaluator rejects currency options when economy unavailable & enforces SpendOrder.PaidOnly
            {
                var eval = new OpportunityEvaluator();
                var paidOpt = new OpportunityOption("paid_only_skin", OfferOptionKind.HardCurrency, "gems",
                    reward: RewardSpec.Local("skin_1", 1), costItemId: "gems", costAmount: 50, costSpendOrder: SpendOrder.PaidOnly);

                // Missing economy -> ineligible with economy_unavailable
                var rNoEco = eval.EvaluateOptions(new OpportunityContext(), new[] { paidOpt });
                Assert(!rNoEco[0].Eligible && rNoEco[0].Reason == "economy_unavailable",
                    $"P0 #6 failed (no economy): eligible={rNoEco[0].Eligible}, reason={rNoEco[0].Reason}");

                // Player has 100 Free gems + 20 Paid gems: total=120 >= 50, but PaidOnly requires Paid >= 50 -> ineligible!
                var ctxPaidCheck = new OpportunityContext
                {
                    GetBalance = id => id == "gems" ? 120 : 0,
                    GetDualBalance = id => id == "gems" ? new DualBalance(free: 100, paid: 20) : default
                };
                var rPaidFail = eval.EvaluateOptions(ctxPaidCheck, new[] { paidOpt });
                Assert(!rPaidFail[0].Eligible && rPaidFail[0].Reason == "insufficient_balance",
                    "P0 #6 failed: PaidOnly must reject when Paid < cost even if Free+Paid >= cost");

                ctxPaidCheck.GetDualBalance = id => id == "gems" ? new DualBalance(free: 0, paid: 50) : default;
                var rPaidOk = eval.EvaluateOptions(ctxPaidCheck, new[] { paidOpt });
                Assert(rPaidOk[0].Eligible, "P0 #6 failed: PaidOnly should allow when Paid >= cost");
            }

            // P1 #4: AdPolicyPipeline default context hint when no IAdContextProvider is registered
            {
                var settings = new AdPolicySettings { MinLevelForInterstitial = 3, RequireTutorialCompleted = true };
                var freq = new AdFrequencyTracker(save, null, clock, session);
                var prov = new FakeAdProvider();
                using var pipe = new AdPolicyPipeline(
                    settings,
                    AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq, prov, consent: new FakeConsent { Allows = true }),
                    clock: clock,
                    contextProvider: null);
                var p = new AdPlacementContext("lvl_end", "inter_1");
                var trace = pipe.Evaluate(in p, isShowingAd: false);
                var tutStep = trace.Steps.First(s => s.RuleName == "TutorialCompleted");
                Assert(!tutStep.Passed && tutStep.Detail.Contains("no IAdContextProvider"),
                    "P1 #4 failed: missing default hint in AdDecisionTrace: " + tutStep.Detail);
            }

            // P2 #1: ProductCatalog.RequireRegisteredProducts blocks unknown productId before channel checkout
            {
                var strictCatalog = new ProductCatalog(new[]
                {
                    new ProductDefinition("known_pack", ProductKind.Consumable)
                }, requireRegisteredProducts: true);
                var chan = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
                var gw = new FakeVerificationGateway();
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv, clock));
                var entSvc = new EntitlementService(save, ents);
                var proc = new PurchaseOrderProcessor(chan, gw, save, orders, entSvc, monFulfill);
                var iap = new PurchaseService(chan, gw, session, save, orders, proc, entSvc, monFulfill, catalog: strictCatalog);

                var bad = iap.PurchaseAsync("typo_pack").GetAwaiter().GetResult();
                Assert(bad.Status == OperationStatus.Rejected && bad.Reason == new ErrorCode("unknown_product") && chan.LastStoreSku == null,
                    $"P2 #1 failed: status={bad.Status}, reason={bad.Reason}, sku={chan.LastStoreSku}");
            }

            // P2 #2: BffSessionClient coalesces concurrent 401 token refreshes into a single /v1/auth/session call
            {
                var authCalls = 0;
                var authGate = new UniTaskCompletionSource<HttpResponse>();
                var expired401Gate = new UniTaskCompletionSource<HttpResponse>();
                var req401Count = 0;
                var transport = new AsyncStubHttpTransport(async (req, ct) =>
                {
                    if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                    {
                        var callNum = Interlocked.Increment(ref authCalls);
                        if (callNum == 1)
                            return new HttpResponse(200, "{\"token\":\"tok_old\",\"scopeId\":\"coal_scope\"}");
                        return await authGate.Task;
                    }
                    if (req.Headers.TryGetValue("Authorization", out var auth) && auth == "Bearer tok_old")
                    {
                        Interlocked.Increment(ref req401Count);
                        return await expired401Gate.Task;
                    }
                    return new HttpResponse(200, "{\"ok\":true}");
                });
                var http = new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 0);
                var bff = new BffSessionClient(http);

                // Seed initial token tok_old
                Assert(bff.AuthenticateScopeAsync("coal_scope").GetAwaiter().GetResult().Succeeded && authCalls == 1, "Initial auth failed");

                // Fire 3 concurrent requests all in-flight with tok_old -> release 401 to all 3 -> must coalesce into ONE refresh call (authCalls == 2)!
                var t1 = bff.PostAuthenticatedAsync("coal_scope", "/v1/save", "{}", false, null, CancellationToken.None);
                var t2 = bff.PostAuthenticatedAsync("coal_scope", "/v1/save", "{}", false, null, CancellationToken.None);
                var t3 = bff.PostAuthenticatedAsync("coal_scope", "/v1/save", "{}", false, null, CancellationToken.None);
                expired401Gate.TrySetResult(new HttpResponse(401, "{\"error\":\"expired\"}", "401"));
                authGate.TrySetResult(new HttpResponse(200, "{\"token\":\"tok_new\",\"scopeId\":\"coal_scope\"}"));

                var r1 = t1.GetAwaiter().GetResult();
                var r2 = t2.GetAwaiter().GetResult();
                var r3 = t3.GetAwaiter().GetResult();
                Assert(r1.IsSuccess && r2.IsSuccess && r3.IsSuccess, "Coalesced requests failed");
                Assert(req401Count == 3 && authCalls == 2,
                    $"P2 #2 failed: expected 1 initial + 1 coalesced refresh (authCalls=2), got authCalls={authCalls}, 401s={req401Count}");
            }
        }

        private static void ProductCatalog_PluggableSources_StoreMetadataHydration_MiniGameFallback_And_BootStep()
        {
            // 1. Multi-source priority merging + fault isolation:
            //    Priority 0 (local config table) provides baseline SKUs;
            //    Priority 50 (throwing offline BFF source) is isolated;
            //    Priority 100 (remote offer source) overrides gems_500 and adds starter_pack.
            var localSource = new StubCatalogSource(priority: 0, () => UniTask.FromResult<IReadOnlyList<ProductDefinition>>(new[]
            {
                new ProductDefinition("no_ads_pack", ProductKind.NonConsumable,
                    new Dictionary<string, string> { ["apple"] = "ios.no_ads", ["wechat_midas"] = "180" }, 2.99, "USD"),
                new ProductDefinition("gems_500", ProductKind.Consumable,
                    new Dictionary<string, string> { ["apple"] = "ios.gems_500", ["wechat_midas"] = "300" }, 4.99, "USD")
            }));
            var brokenSource = new StubCatalogSource(priority: 50, () => throw new IOException("bff_offline"));
            var remoteOverride = new StubCatalogSource(priority: 100, () => UniTask.FromResult<IReadOnlyList<ProductDefinition>>(new[]
            {
                new ProductDefinition("gems_500", ProductKind.Consumable,
                    new Dictionary<string, string> { ["apple"] = "ios.gems_500_promo", ["wechat_midas"] = "280" }, 3.99, "USD"),
                new ProductDefinition("starter_pack", ProductKind.NonConsumable,
                    new Dictionary<string, string> { ["apple"] = "ios.starter", ["wechat_midas"] = "60" }, 6.00, "CNY")
            }));

            // 2. Native App scenario: store metadata provider hydrates real localized EUR/JPY prices & availability
            var hydratedMeta = new[]
            {
                new StoreProductMetadata("ios.no_ads", "€3,49", 3.49, "EUR", "Werbefrei", "Keine Werbung", isAvailable: true),
                new StoreProductMetadata("ios.gems_500_promo", "¥600", 600.0, "JPY", "500 Gems", "Promo", isAvailable: true),
                new StoreProductMetadata("ios.starter", "$0.99", 0.99, "USD", "Starter", "Unavailable in region", isAvailable: false)
            };
            IReadOnlyList<string> requestedSkus = null;
            var appMetaProvider = new StubStoreMetadataProvider("apple", skus =>
            {
                requestedSkus = skus;
                return UniTask.FromResult(OperationResult<IReadOnlyList<StoreProductMetadata>>.Completed(hydratedMeta));
            });

            var appCatalog = new ProductCatalog(
                requireRegisteredProducts: true,
                sources: new IProductCatalogSource[] { remoteOverride, brokenSource, localSource },
                metadataProvider: appMetaProvider,
                storeId: "apple");

            var updatedEvents = 0;
            appCatalog.CatalogUpdated += () => updatedEvents++;

            // Boot step automatically runs SyncFromSourcesAsync + RefreshStoreMetadataAsync in Stage2_CommercialReady
            var bootStep = new ProductCatalogBootStep(appCatalog);
            Assert(bootStep.Stage == BootStage.Stage2_CommercialReady && bootStep.AllowDegradedFailure && !bootStep.RequiresPrivacyConsent,
                "ProductCatalogBootStep metadata mismatch");
            bootStep.ExecuteAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert(updatedEvents >= 2, $"Expected CatalogUpdated on sync + hydration, got {updatedEvents}");
            Assert(appCatalog.AllProducts.Count == 3 && requestedSkus != null && requestedSkus.Contains("ios.gems_500_promo"),
                "Priority merge or SKU query list failed");

            var noAdsDisplay = appCatalog.GetDisplayInfo("no_ads_pack");
            Assert(noAdsDisplay.IsStoreHydrated && noAdsDisplay.DisplayPrice == "€3,49" &&
                   noAdsDisplay.CurrencyCode == "EUR" && Math.Abs(noAdsDisplay.PriceAmount - 3.49) < 0.001 && noAdsDisplay.IsAvailable,
                $"App hydrated display mismatch: {noAdsDisplay.DisplayPrice}/{noAdsDisplay.CurrencyCode}");
            var starterDisplay = appCatalog.GetDisplayInfo("starter_pack");
            Assert(starterDisplay.IsStoreHydrated && !starterDisplay.IsAvailable, "Unavailable store product should surface IsAvailable=false");

            // 3. MiniGame scenario (WeChat Midas / Douyin): NO metadata provider -> zero network calls & clean RMB fallback!
            var miniCatalog = new ProductCatalog(
                requireRegisteredProducts: true,
                sources: new IProductCatalogSource[] { remoteOverride, localSource },
                metadataProvider: null,
                storeId: "wechat_midas");
            Assert(miniCatalog.SyncFromSourcesAsync().GetAwaiter().GetResult().Succeeded, "MiniGame sync failed");
            var miniMetaRes = miniCatalog.RefreshStoreMetadataAsync().GetAwaiter().GetResult();
            Assert(miniMetaRes.Succeeded && miniMetaRes.Receipt == "metadata_fallback", "MiniGame metadata refresh must cleanly no-op");
            var miniDisplay = miniCatalog.GetDisplayInfo("starter_pack");
            Assert(!miniDisplay.IsStoreHydrated && miniDisplay.DisplayPrice == "¥6.00" &&
                   miniDisplay.CurrencyCode == "CNY" && miniDisplay.StoreSku == "60" && miniDisplay.IsAvailable,
                $"MiniGame fallback display mismatch: price={miniDisplay.DisplayPrice}, sku={miniDisplay.StoreSku}");

            // 4. Purchase attribution enriches currency & amount from hydrated store metadata when BFF omits PriceUsd!
            var store = new InMemoryBucketStore();
            var session = SignIn("attr_hydrated");
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, orders, ents, inv });
            save.LoadForCurrentSession();

            var attr = new RecordingAttribution();
            var revBridge = new RevenueAttributionBridge(new FakeConsent { Allows = true }, new IAttributionProvider[] { attr });
            var chan = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
            var gw = new FakeVerificationGateway(); // PriceUsd defaults to 0 -> falls back to hydrated EUR 3.49!
            var monFulfill = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv));
            var entSvc = new EntitlementService(save, ents);
            var proc = new PurchaseOrderProcessor(chan, gw, save, orders, entSvc, monFulfill, revenueBridge: revBridge, catalog: appCatalog);
            var iap = new PurchaseService(chan, gw, session, save, orders, proc, entSvc, monFulfill, catalog: appCatalog);

            var buyRes = iap.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(buyRes.Succeeded && attr.PurchaseDetails.Count == 1 &&
                   attr.PurchaseDetails[0].Currency == "EUR" && Math.Abs(attr.PurchaseDetails[0].Amount - 3.49) < 0.001,
                $"Expected hydrated EUR 3.49 attribution, got {attr.PurchaseDetails.FirstOrDefault()}");
        }

        private static void RealGoBff_SubprocessHttpLoopback_Time_BucketCloud_Iap_Migration()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Server/hcgf-bff/go.mod")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate Server/hcgf-bff");
            var bffDir = Path.Combine(dir.FullName, "Server/hcgf-bff");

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
                File.WriteAllText(tmpDb + ".catalog", LoopbackCatalog);
                psi.Environment["HCGF_CATALOG_PATH"] = tmpDb + ".catalog";
                psi.Environment["PORT"] = port.ToString();
                psi.Environment.Remove("HCGF_TLS_CERT_FILE");
                psi.Environment.Remove("HCGF_TLS_KEY_FILE");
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
                var rawClock = new FakeClock { UtcMs = 1_000_000L, MonoMs = 500L };
                var trusted = new TrustedClockService(rawClock);
                var bffSession = new BffSessionClient(unityHttp, trusted);
                var cloudTransport = new HttpCloudSaveTransport(bffSession);
                var iapGateway = new HttpPurchaseVerificationGateway(bffSession);

                // 1. /v1/time anchors TrustedClockService cleanly via IServerTimeSyncSink (ZERO concrete downcast!)
                var serverMs = bffSession.FetchServerTimeUtcMsAsync().GetAwaiter().GetResult();
                Assert(serverMs.HasValue && trusted.TrustState == ClockTrustState.ServerAnchored,
                    "TrustedClockService failed to anchor against real Go BFF /v1/time");
                Assert(trusted.UtcNowMilliseconds > 1_700_000_000_000L, "Real BFF server time looks invalid: " + trusted.UtcNowMilliseconds);

                // 2. Bucket-scoped Cloud CAS (HotProgress vs ColdArchive independent, CommercialLedger 403!)
                var scope = "com.studio.ultra|wx|loop_u1";
                var putHot = cloudTransport.PutBucketCasAsync(scope, SaveBucket.HotProgress, 0, "SE9UMQ==", null, CancellationToken.None).GetAwaiter().GetResult();
                var putCold = cloudTransport.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 0, "Q09MRDE=", null, CancellationToken.None).GetAwaiter().GetResult();
                Assert(putHot.Succeeded && putHot.Value.Succeeded && putHot.Value.NewVersion == 1, "Real BFF HotProgress PUT failed");
                Assert(putCold.Succeeded && putCold.Value.Succeeded && putCold.Value.NewVersion == 1, "Real BFF ColdArchive PUT failed");
                var getHot = cloudTransport.GetLatestBucketAsync(scope, SaveBucket.HotProgress, CancellationToken.None).GetAwaiter().GetResult();
                var getCold = cloudTransport.GetLatestBucketAsync(scope, SaveBucket.ColdArchive, CancellationToken.None).GetAwaiter().GetResult();
                Assert(getHot.Value.PayloadBase64 == "SE9UMQ==" && getCold.Value.PayloadBase64 == "Q09MRDE=", "Real BFF bucket isolation failed");

                var putComm = cloudTransport.PutBucketCasAsync(scope, SaveBucket.CommercialLedger, 0, "Q09NTQ==", null, CancellationToken.None).GetAwaiter().GetResult();
                Assert(!putComm.Succeeded, "Real BFF MUST reject client overwrite of CommercialLedger (403)");

                // 3. Family A IAP verify over real HTTP via decoupled HttpPurchaseVerificationGateway (including multi-item starter_pack bundle!)
                var fa = iapGateway.VerifyReceiptAsync(scope, "loc_loop_1", "no_ads_pack", "apple", "rcpt_loop_1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(fa.Succeeded && fa.Value.EntitlementId == "no_ads" &&
                       fa.Value.Rewards.Items[0].Amount == 100 && fa.Value.Rewards.Items[0].Origin == CurrencyOrigin.Paid,
                    "Real BFF Family A verify failed");

                var bundle = iapGateway.VerifyReceiptAsync(scope, "loc_loop_bundle", "starter_pack", "apple", "rcpt_loop_bundle", CancellationToken.None).GetAwaiter().GetResult();
                Assert(bundle.Succeeded && bundle.Value.Rewards != null && bundle.Value.Rewards.Items.Count == 2 &&
                       bundle.Value.Rewards.Items[0].ItemId == "coins" && bundle.Value.Rewards.Items[0].Amount == 2000 &&
                       bundle.Value.Rewards.Items[1].ItemId == "gems" && bundle.Value.Rewards.Items[1].Amount == 50,
                    "Real BFF multi-item bundle grants parse failed");

                // 3b. Dynamic redacted catalog via BffProductCatalogSource -> ProductCatalog
                var bffCatalog = new ProductCatalog(
                    requireRegisteredProducts: true,
                    sources: new IProductCatalogSource[] { new BffProductCatalogSource(unityHttp) },
                    storeId: "apple");
                Assert(bffCatalog.SyncFromSourcesAsync().GetAwaiter().GetResult().Succeeded &&
                       bffCatalog.TryGetProduct("starter_pack", out var spDef) &&
                       spDef.Kind == ProductKind.NonConsumable &&
                       spDef.ResolveStoreSku("apple") == "com.studio.orbitmerge.starter.ios",
                    "Real BFF /v1/monetization/catalog sync failed");

                // 3c. Family B Idempotency-Key deduplication + NonConsumable already_owned rejection
                var pre1 = iapGateway.PrecreateOrderAsync(scope, "gems_500", "wechat_midas", "idem_loop_500", CancellationToken.None).GetAwaiter().GetResult();
                var pre2 = iapGateway.PrecreateOrderAsync(scope, "gems_500", "wechat_midas", "idem_loop_500", CancellationToken.None).GetAwaiter().GetResult();
                Assert(pre1.Succeeded && pre2.Succeeded && pre1.Value == pre2.Value, "Real BFF Idempotency-Key precreate failed");
                var dupOwned = iapGateway.PrecreateOrderAsync(scope, "no_ads_pack", "wechat_midas", "idem_loop_owned", CancellationToken.None).GetAwaiter().GetResult();
                Assert(dupOwned.Status == OperationStatus.Rejected && dupOwned.Reason.ToString() == "already_owned", "Real BFF must reject NonConsumable precreate when already owned");

                // 3d. Server refund -> BffRevocationSyncService syncs offline refund and revokes local no_ads entitlement!
                var scopeObj = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("loop_u2"));
                var loopSess2 = new PlayerSessionService();
                loopSess2.SignIn(scopeObj, true);
                var loopStore = new InMemoryBucketStore();
                var loopClaims = new LocalClaimLedgerModel();
                var loopPending = new PendingFulfillmentLedgerModel();
                var loopOrders = new PendingOrderLedgerModel();
                var loopEnts = new EntitlementLedgerModel();
                var loopInv = new DualLedgerInventoryModel();
                var loopSave = new ShardedSaveService(loopStore, loopSess2, new ISaveableModel[] { loopClaims, loopPending, loopOrders, loopEnts, loopInv });
                loopSave.LoadForCurrentSession();
                var loopEntSvc = new EntitlementService(loopSave, loopEnts);
                Assert(loopEntSvc.Grant("no_ads").Succeeded && loopEnts.HasEntitlement("no_ads"), "Local no_ads seed failed");
                var loopFulfill = new MonetizationFulfillmentService(loopSave, loopPending, loopClaims, new EconomyFulfillmentPort(loopInv));
                var loopChan = new FakePurchaseChannel("apple", PurchaseProtocolFamily.ReceiptPull);
                var loopProc = new PurchaseOrderProcessor(loopChan, iapGateway, loopSave, loopOrders, loopEntSvc, loopFulfill);
                var loopIap = new PurchaseService(loopChan, iapGateway, loopSess2, loopSave, loopOrders, loopProc, loopEntSvc, loopFulfill);

                var auditFulfill = new MonetizationFulfillmentService(loopSave, loopPending, loopClaims,
                    new EconomyFulfillmentPort(loopInv), new HttpRemoteRewardFulfillmentPort(bffSession, loopSess2), loopSess2);
                var auditProc = new PurchaseOrderProcessor(loopChan, iapGateway, loopSave, loopOrders, loopEntSvc, auditFulfill);
                var auditIap = new PurchaseService(loopChan, iapGateway, loopSess2, loopSave, loopOrders, auditProc, loopEntSvc, auditFulfill);
                var sale = auditIap.PurchaseAsync("audit").GetAwaiter().GetResult();
                var wallet = bffSession.GetAuthenticatedAsync(scopeObj.StorageId, "/v1/wallet/auditcoins").GetAwaiter().GetResult();
                Assert(sale.Succeeded && HCGF.Kernel.Serialization.MiniJsonReader.ParseObject(wallet.Body).GetInt64("balance") == 7 &&
                    loopInv.GetBalance("ticket").Paid == 1 && loopInv.GetTotal("auditcoins") == 0, "Order must settle mixed rewards exactly once");

                var fa2 = iapGateway.VerifyReceiptAsync(scopeObj.StorageId, "loc_loop_2", "no_ads_pack", "apple", "rcpt_loop_2", CancellationToken.None).GetAwaiter().GetResult();
                Assert(fa2.Succeeded, "Scope2 Family A failed");
                using (var refReq2 = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v1/iap/refund"))
                {
                    refReq2.Headers.TryAddWithoutValidation("X-Webhook-Secret", "loopback_secret");
                    refReq2.Content = new StringContent($"{{\"scopeId\":\"{scopeObj.StorageId}\",\"orderId\":\"{fa2.Value.OrderId}\",\"revocationId\":\"srv_rev_loop_2\"}}", Encoding.UTF8, "application/json");
                    Assert(httpClient.SendAsync(refReq2).GetAwaiter().GetResult().IsSuccessStatusCode, "Scope2 refund failed");
                }
                var revSync2 = new BffRevocationSyncService(bffSession, loopSess2, loopIap);
                var synced = revSync2.SyncServerRevocationsAsync().GetAwaiter().GetResult();
                Assert(synced.Succeeded && synced.Value >= 1 && !loopEnts.HasEntitlement("no_ads"),
                    $"BffRevocationSyncService did not revoke local no_ads: status={synced.Status}, count={synced.Value}, hasNoAds={loopEnts.HasEntitlement("no_ads")}");

                // 3e. Authoritative remote reward fulfillment over real HTTP via HttpRemoteRewardFulfillmentPort
                var remotePort = new HttpRemoteRewardFulfillmentPort(bffSession, loopSess2);
                var authOp = OperationId.Compose("rv_loop", "1");
                var authSpec = new RewardSpec(new ItemAmount("vip_gems", 30, AssetAuthority.Authoritative, CurrencyOrigin.Free));
                Assert(remotePort.FulfillAuthoritativeAsync(authSpec, "rewarded_ad:bonus", authOp).GetAwaiter().GetResult().Succeeded, "Authoritative remote fulfillment failed");
                Assert(remotePort.FulfillAuthoritativeAsync(authSpec, "rewarded_ad:bonus", authOp).GetAwaiter().GetResult().Succeeded, "Authoritative remote replay failed");
                var wResp = bffSession.GetAuthenticatedAsync(scopeObj.StorageId, "/v1/wallet/vip_gems").GetAwaiter().GetResult();
                Assert(wResp.IsSuccess && HCGF.Kernel.Serialization.MiniJsonReader.ParseObject(wResp.Body).GetInt64("balance") == 30,
                    "Authoritative remote reward wallet balance mismatch: " + wResp.Body);

                // Strip one real success body after the server has committed. Replay must
                // release the local half without crediting the server wallet again.
                var replies = 0;
                var interrupted = new AsyncStubHttpTransport(async (req, ct) =>
                {
                    var response = await realTransport.SendAsync(req, ct);
                    if (req.Url.EndsWith("/v1/monetization/rewards/fulfill", StringComparison.Ordinal) &&
                        response.StatusCode == 200 && ++replies == 1) return new HttpResponse(200, "");
                    return response;
                });
                var retryClient = new BffSessionClient(new UnityHttpService(baseUrl, interrupted));
                var mixed = new MonetizationFulfillmentService(loopSave, loopPending, loopClaims, new EconomyFulfillmentPort(loopInv),
                    new HttpRemoteRewardFulfillmentPort(retryClient, loopSess2), loopSess2);
                var mixedId = OperationId.Compose("rv_loop", "lost_ack");
                var mixedSpec = new RewardSpec(new ItemAmount("stars", 4), new ItemAmount("bonus", 7, AssetAuthority.Authoritative));
                OperationResult RetryMixed() => mixed.FulfillRewardAsync(mixedId, "rv", mixedSpec).GetAwaiter().GetResult();
                long RemoteBonus() => HCGF.Kernel.Serialization.MiniJsonReader.ParseObject(
                    bffSession.GetAuthenticatedAsync(scopeObj.StorageId, "/v1/wallet/bonus").GetAwaiter().GetResult().Body).GetInt64("balance");
                Assert(RetryMixed().IsPendingRecovery && replies == 1 && RemoteBonus() == 7 &&
                    loopInv.GetBalance("stars").Free == 0 && !loopClaims.HasClaimed(mixedId), "Unconfirmed server grant must wait");
                Assert(RetryMixed().Succeeded && RetryMixed().Succeeded && RemoteBonus() == 7 &&
                    loopInv.GetBalance("stars").Free == 4 && loopClaims.HasClaimed(mixedId), "Lost receipt recovery duplicated a grant");

                Checkout_ReservationAndMigration(baseUrl, realTransport, httpClient);

                // 4. Authenticated guest migration (with fromGuestToken proof!)
                var guestScope = "com.studio.ultra|wx|loop_guest";
                var authScope = "com.studio.ultra|wx|loop_auth";
                Assert(cloudTransport.PutBucketCasAsync(guestScope, SaveBucket.HotProgress, 0, "R1VFU1Q=", null, CancellationToken.None).GetAwaiter().GetResult().Succeeded,
                    "Real BFF guest PUT failed");
                var mig = cloudTransport.MigrateGuestAsync(guestScope, authScope, "mig_loop_1", CancellationToken.None).GetAwaiter().GetResult();
                Assert(mig.Succeeded, "Real BFF authenticated guest migration failed: " + mig.Reason);
                var stalePut = cloudTransport.PutCasAsync(guestScope, 0, "AQ==", default).GetAwaiter().GetResult();
                Assert(!stalePut.Succeeded && stalePut.Reason == ErrorCode.OwnerChanged, "Retired guest must not enter CAS conflict resolution");

                // A stale device still has the guest session locally. Keep a pending order recoverable
                // and surface the owner change instead of reporting a successful recovery pass.
                var oldOwner = scopeObj.StorageId;
                var reservation = iapGateway.PrecreateOrderAsync(oldOwner, "gems_500", "wechat_midas", "before_move", default).GetAwaiter().GetResult();
                Assert(reservation.Succeeded && loopProc.PersistOrder(new PendingPurchaseOrder
                {
                    OwnerStorageId = oldOwner, OrderId = reservation.Value, StoreId = "wechat_midas", ProductId = "gems_500",
                    ProtocolFamily = PurchaseProtocolFamily.OrderPrecreatePushPoll, State = PurchaseOrderState.StorePending
                }).Succeeded, "Pending order fixture");
                Assert(cloudTransport.MigrateGuestAsync(oldOwner, "com.studio.ultra__wx__loop_new", "move_order", default)
                    .GetAwaiter().GetResult().Succeeded, "Move pending order");
                var staleRecovery = loopIap.RecoverPendingAsync().GetAwaiter().GetResult();
                loopSave.LoadForCurrentSession();
                var retained = loopOrders.Find(reservation.Value);
                Assert(staleRecovery.IsPendingRecovery && staleRecovery.Reason == ErrorCode.OwnerChanged &&
                    retained != null && !retained.Acknowledged && retained.State == PurchaseOrderState.StorePending,
                    "Retired guest recovery must report owner change and keep the unacknowledged order");
            }
            finally
            {
                if (proc != null && !proc.HasExited)
                {
                    try { proc.Kill(entireProcessTree: true); proc.WaitForExit(3000); } catch { }
                }
                File.Delete(tmpDb + ".catalog");
                if (File.Exists(tmpDb)) { try { File.Delete(tmpDb); } catch { } }
            }
        }

        private sealed class MutableAdContextProvider : IAdContextProvider
        {
            public int PlayerLevel { get; set; } = 1;
            public bool TutorialCompleted { get; set; }
        }

        private sealed class BlockLabOption : IOpportunityEligibilityRule
        {
            public string RuleName => "demo";
            public bool IsEligible(OpportunityContext ctx, OpportunityOption option, out string reason)
            {
                reason = "demo";
                return option.OptionId != "revive_gems_ok";
            }
        }

        private sealed class CustomPredicateRule : IAdPolicyRule
        {
            private readonly Func<bool> _predicate;
            public string RuleName { get; }
            public int Order { get; }
            public CustomPredicateRule(string name, int order, Func<bool> predicate) { RuleName = name; Order = order; _predicate = predicate; }
            public AdDecisionStep Evaluate(in AdPolicyEvaluationInput input)
                => new AdDecisionStep(RuleName, _predicate(), _predicate() ? "ok" : "blocked_custom");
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

        private sealed class WithdrawAttribution : IAttributionProvider
        {
            private readonly IPrivacy _consent;
            public WithdrawAttribution(IPrivacy consent) => _consent = consent;
            public void ReportAdRevenue(in AdRevenueInfo info) => _consent.ApplyDecision(ConsentState.Denied);
            public void ReportPurchaseRevenue(string productId, double amount, string currency, string transactionId)
                => _consent.ApplyDecision(ConsentState.Denied);
        }

        private static void Attribution_WithdrawalStopsSiblingProviders()
        {
            var consent = new LocalConsentService(new ConsentPrefsModel());
            var last = new RecordingAttribution();
            var bridge = new RevenueAttributionBridge(consent, new IAttributionProvider[] { new WithdrawAttribution(consent), last });
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            bridge.ReportAdRevenue(new AdRevenueInfo("lab", "unit", "sample", "reward", 0.1, "test"));
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            bridge.ReportPurchaseRevenue("sample", 0.1, "USD", "test");
            Assert(last.AdRevenues.Count == 0 && last.Purchases.Count == 0, "Attribution continued after consent withdrawal");
        }

        private static void Trace_HeadersAndReceiptsAreRedacted()
        {
            var detail = OperationTracer.SanitizeDetail("Authorization: Bearer sampleOne, receiptToken=sampleTwo, access_token=sampleThree, stage=verified");
            Assert(!detail.Contains("sample") && detail.Contains("stage=verified"), "Trace preserved a synthetic credential or hid the safe stage");
        }

        private sealed class RecordingAttribution : IAttributionProvider
        {
            public List<AdRevenueInfo> AdRevenues { get; } = new List<AdRevenueInfo>();
            public List<string> Purchases { get; } = new List<string>();
            public List<(string ProductId, double Amount, string Currency)> PurchaseDetails { get; } = new List<(string, double, string)>();
            public void ReportAdRevenue(in AdRevenueInfo info) => AdRevenues.Add(info);
            public void ReportPurchaseRevenue(string productId, double amount, string currency, string transactionId)
            {
                Purchases.Add(productId);
                PurchaseDetails.Add((productId, amount, currency));
            }
        }

        private sealed class StubCatalogSource : IProductCatalogSource
        {
            private readonly Func<UniTask<IReadOnlyList<ProductDefinition>>> _loader;
            public int Priority { get; }
            public StubCatalogSource(int priority, Func<UniTask<IReadOnlyList<ProductDefinition>>> loader)
            {
                Priority = priority;
                _loader = loader;
            }
            public UniTask<IReadOnlyList<ProductDefinition>> LoadProductsAsync(CancellationToken ct = default) => _loader();
        }

        private sealed class StubStoreMetadataProvider : IStoreProductMetadataProvider
        {
            private readonly Func<IReadOnlyList<string>, UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>>> _fetch;
            public string StoreId { get; }
            public StubStoreMetadataProvider(string storeId, Func<IReadOnlyList<string>, UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>>> fetch)
            {
                StoreId = storeId;
                _fetch = fetch;
            }
            public UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>> FetchProductsAsync(IReadOnlyList<string> storeSkus, CancellationToken ct = default)
                => _fetch(storeSkus);
        }

        private sealed class GoBffProtocolTransport : IHttpTransport
        {
            private readonly Dictionary<string, (long Ver, string Payload)> _saves = new Dictionary<string, (long, string)>();
            private readonly Dictionary<string, string> _orderStatus = new Dictionary<string, string>();
            private string _activeScope;

            public string PrecreateOverride { get; set; }
            public string ReceiptOverride { get; set; }
            public string PollOverride { get; set; }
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
                        return UniTask.FromResult(new HttpResponse(409, $"{{\"error\":\"version_conflict\",\"remote\":{{\"scopeId\":\"{_activeScope}\",\"version\":{cur.Ver},\"payloadBase64\":\"{cur.Payload ?? ""}\"}}}}", "409"));
                    var next = (cur.Ver + 1, pay);
                    _saves[_activeScope] = next;
                    return UniTask.FromResult(new HttpResponse(200, $"{{\"scopeId\":\"{_activeScope}\",\"version\":{next.Item1},\"payloadBase64\":\"{next.pay}\"}}"));
                }
                if (req.Url.EndsWith("/v1/iap/verify-receipt", StringComparison.Ordinal))
                    return UniTask.FromResult(new HttpResponse(200, ReceiptOverride ?? "{\"scopeId\":\"" + _activeScope + "\",\"productId\":\"no_ads_pack\",\"storeId\":\"apple\",\"protocolFamily\":\"ReceiptPull\",\"clientOrderId\":\"local_1\",\"orderId\":\"ordA_http1\",\"status\":\"PAID\",\"entitlementId\":\"no_ads\",\"grantItemId\":\"gems\",\"grantAmount\":100}"));
                if (req.Url.EndsWith("/v1/iap/precreate", StringComparison.Ordinal))
                {
                    if (PrecreateOverride != null) return UniTask.FromResult(new HttpResponse(200, PrecreateOverride));
                    _orderStatus["ordB_http1"] = "PENDING";
                    return UniTask.FromResult(new HttpResponse(200, "{\"scopeId\":\"" + _activeScope + "\",\"productId\":\"gems_500\",\"storeId\":\"wechat_midas\",\"protocolFamily\":\"OrderPrecreatePushPoll\",\"orderId\":\"ordB_http1\",\"status\":\"PENDING\",\"grantItemId\":\"gems\",\"grantAmount\":500}"));
                }
                if (req.Url.Contains("/v1/iap/orders/"))
                {
                    var oid = req.Url.Substring(req.Url.LastIndexOf('/') + 1);
                    if (PollOverride != null) return UniTask.FromResult(new HttpResponse(200, PollOverride));
                    var st = _orderStatus.TryGetValue(oid, out var s) ? s : "PENDING";
                    return UniTask.FromResult(new HttpResponse(200, $"{{\"scopeId\":\"{_activeScope}\",\"productId\":\"gems_500\",\"storeId\":\"wechat_midas\",\"protocolFamily\":\"OrderPrecreatePushPoll\",\"orderId\":\"{oid}\",\"status\":\"{st}\",\"grantItemId\":\"gems\",\"grantAmount\":500}}"));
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

        private class FakeAdProvider : IAdMediationProvider
        {
            public event Action<AdRevenueInfo> RevenueObserved { add { } remove { } }
            public int Shows { get; private set; }
            public OperationResult NextRewardedResult { get; set; } = OperationResult.Completed("ad_ok");
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
            {
                Shows++;
                return UniTask.FromResult(OperationResult.Completed());
            }
            public UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
            {
                Shows++;
                return UniTask.FromResult(NextRewardedResult);
            }
        }

        private sealed class FakePurchaseChannel : IPurchaseChannel, IStoreCheckoutPreflight
        {
            public bool BlockCheckout;
            public bool FailDispatch;
            public CapabilityReadiness CheckCheckout(string sku) => BlockCheckout
                ? CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady)
                : CapabilityReadiness.Ready();
            public string StoreId { get; }
            public PurchaseProtocolFamily ProtocolFamily { get; }
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public string LastStoreSku { get; private set; }
            public Action OnCheckoutHook { get; set; }
            public FakePurchaseChannel(string storeId, PurchaseProtocolFamily fam) { StoreId = storeId; ProtocolFamily = fam; }
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string orderId, CancellationToken ct = default)
            {
                LastStoreSku = storeSku;
                if (FailDispatch) return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable));
                OnCheckoutHook?.Invoke();
                return UniTask.FromResult(OperationResult<string>.Completed("tok_" + orderId));
            }
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string token, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
        }

        private sealed class FakeVerificationGateway : IPurchaseVerificationGateway
        {
            public int PrecreateCalls;
            public bool FamilyBPendingOnce;
            public bool PollCancelled;
            public bool PollOffline;
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string owner, string productId, string storeId, string idempotencyKey, CancellationToken ct)
            {
                PrecreateCalls++;
                return UniTask.FromResult(OperationResult<string>.Completed("srv_ord_" + productId));
            }
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string owner, string orderId, string productId, string storeId, string token, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = orderId,
                    EntitlementId = productId == "no_ads_pack" ? "no_ads" : null,
                    Rewards = RewardSpec.PaidLocal("gems", 100)
                }));
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string owner, string orderId, CancellationToken ct)
            {
                if (PollCancelled)
                    return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed, "order_cancelled"));
                if (PollOffline)
                    return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable));
                if (FamilyBPendingOnce)
                {
                    FamilyBPendingOnce = false;
                    return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = orderId, IsPendingServerPush = true }));
                }
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = orderId,
                    Rewards = RewardSpec.PaidLocal("gems", 500)
                }));
            }
        }

        private sealed class RecordingRevocationHandler : IEntitlementRevocationHandler
        {
            private readonly List<string> _log;
            public RecordingRevocationHandler(List<string> log) => _log = log;
            public UniTask HandleRevocationAsync(EntitlementRevocationContext context, CancellationToken ct = default)
            {
                _log.Add(context.EntitlementId);
                return UniTask.CompletedTask;
            }
        }

        private sealed class FakeCloudTransport : ICloudSaveTransport
        {
            private readonly Dictionary<string, CloudSaveDocument> _docs = new Dictionary<string, CloudSaveDocument>(StringComparer.Ordinal);
            public int PutCount;
            public Action OnRead, OnRetry;
            public void ForceServerVersion(string scope, long ver, string payload) => _docs[scope] = new CloudSaveDocument(ver, payload);
            public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string scope, CancellationToken ct)
            {
                OnRead?.Invoke();
                return UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(_docs.TryGetValue(scope, out var d) ? d : default));
            }
            public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string scope, long expectedVersion, string payload, CancellationToken ct)
            {
                if (++PutCount == 2) OnRetry?.Invoke();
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

        private sealed class FakeConsent : IPrivacy
        {
            public bool Allows;
            public ConsentState CurrentState => Allows ? ConsentState.GrantedPersonalized : ConsentState.Denied;
            public bool AllowsThirdPartySdks => Allows;
            public void ApplyDecision(ConsentState state) => Allows = state == ConsentState.GrantedPersonalized || state == ConsentState.GrantedNonPersonalized;
            public UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default) => UniTask.FromResult(CurrentState);
        }

        private sealed class ThrowingSink : IAnalyticsSink { public void Track(in AnalyticsEvent evt) => throw new InvalidOperationException("sink_boom"); }
        private sealed class RecordingSink : IAnalyticsSink
        {
            private readonly List<AnalyticsEvent> _list;
            public RecordingSink(List<AnalyticsEvent> list) => _list = list;
            public void Track(in AnalyticsEvent evt) => _list.Add(evt);
        }

        private sealed class RecordingRemoteFulfillmentPort : IRemoteRewardFulfillmentPort
        {
            public int CallCount { get; private set; }
            public bool Fail;
            public Action OnRemote;
            public int LastCount;
            public bool LastCtWasCancelled { get; private set; }
            public UniTask<OperationResult> FulfillAuthoritativeAsync(RewardSpec authoritativeItems, string source, OperationId operationId, CancellationToken ct = default)
            {
                CallCount++;
                OnRemote?.Invoke();
                LastCount = authoritativeItems.Items.Count;
                if (Fail) return UniTask.FromResult(OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable));
                LastCtWasCancelled = ct.IsCancellationRequested;
                return UniTask.FromResult(ct.IsCancellationRequested ? OperationResult.Cancelled(operationId.Value) : OperationResult.Completed(operationId.Value));
            }
        }

        private sealed class CancellingOnShowAdProvider : IAdMediationProvider
        {
            private readonly CancellationTokenSource _cts;
            public CancellingOnShowAdProvider(CancellationTokenSource cts) => _cts = cts;
            public event Action<AdRevenueInfo> RevenueObserved { add { } remove { } }
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
            public UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
            {
                _cts.Cancel();
                return UniTask.FromResult(OperationResult.Completed("ad_done"));
            }
        }

        private sealed class AsyncStubHttpTransport : IHttpTransport
        {
            private readonly Func<HttpTransportRequest, CancellationToken, UniTask<HttpResponse>> _handler;
            public AsyncStubHttpTransport(Func<HttpTransportRequest, CancellationToken, UniTask<HttpResponse>> handler) => _handler = handler;
            public UniTask<HttpResponse> SendAsync(HttpTransportRequest req, CancellationToken ct) => _handler(req, ct);
        }

        private static void V2_L0_Facades_Wallet_Ads_Store_And_GameSave_Integration()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.v2.hybrid", "app", PlayerId.Parse("player1")), true);
            var clock = new ManualClock(1_700_000_000_000L);
            var inv = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            var prefs = new ConsentPrefsModel();
            var quotes = new FrozenQuoteLedgerModel();
            var adState = new AdPolicyStateModel();
            var pending = new PendingFulfillmentLedgerModel();
            var entitlementsModel = new EntitlementLedgerModel();
            var ordersModel = new PendingOrderLedgerModel();
            var models = new ISaveableModel[] { inv, claims, prefs, quotes, adState, pending, entitlementsModel, ordersModel };

            var rawSave = new ShardedSaveService(store, session, models);
            rawSave.LoadForCurrentSession();

            var econ = new EconomyService(rawSave, inv, claims, clock);
            IWallet wallet = econ;
            IGameSave gameSave = new GameSaveService(rawSave, models, claims, econ);

            // 1. IWallet Grant / Has / Spend / Exchange + IGameSave.Commit atomic grant
            Assert(wallet.Grant("coins", 100, "welcome", "welcome:1").Succeeded, "IWallet.Grant failed");
            Assert(wallet.Get("coins") == 100 && wallet.Has("coins", 80), "IWallet balance check failed");
            Assert(wallet.Grant("coins", 100, "welcome", "welcome:1").Succeeded && wallet.Get("coins") == 100, "IWallet idempotency failed");
            Assert(wallet.Exchange("coins", 40, "sword", 1, SpendOrder.FreeFirst, "shop", "shop:sword:1").Succeeded, "IWallet.Exchange failed");
            Assert(wallet.Get("coins") == 60 && wallet.Get("sword") == 1, "IWallet post-exchange balance mismatch");

            var txRes = gameSave.Commit(tx =>
            {
                tx.Grant("coins", 50, "daily");
                tx.Spend("coins", 10, SpendOrder.FreeFirst, "tax");
            }, idempotencyKey: "daily:1");
            Assert(txRes.Succeeded && wallet.Get("coins") == 100, "IGameSave.Commit economy integration failed");

            // 2. IAds Fail-Closed Consent + Rewarded Ad Frozen Quote Grant + Interstitial NoAds blocking via IStore
            var consent = new LocalConsentService(prefs, rawSave);
            var faults = new RuntimeSimulationFaultSource();
            var adProv = new DevSimAdMediationProvider(faults);
            var pres = new AdPresentationCoordinator(adProv, consent);
            var entSvc = new EntitlementService(rawSave, entitlementsModel);
            var fulfillPort = new EconomyFulfillmentPort(inv, clock);
            var fulfill = new MonetizationFulfillmentService(rawSave, pending, claims, fulfillPort);
            var freq = new AdFrequencyTracker(rawSave, adState, clock, session);
            var policySettings = new AdPolicySettings { MinLevelForInterstitial = 1, RequireTutorialCompleted = false, InterstitialCooldownSeconds = 0, PostRewardedCooldownSeconds = 0 };
            var rules = AdPolicyPipeline.CreateDefaultInterstitialRules(policySettings, freq, adProv, entitlementsModel, consent, null, faults);
            var policy = new AdPolicyPipeline(policySettings, rules, null, clock);
            IAds ads = new AdServiceFacade(
                new InterstitialAdService(policy, pres, freq),
                new RewardedAdService(pres, rawSave, claims, quotes, fulfill, freq, policySettings),
                new BannerAdService(pres, entitlementsModel, policySettings));

            // Fail-closed before consent
            var deniedAd = ads.ShowRewardedAsync("double_coins", Reward.Of("coins", 200)).GetAwaiter().GetResult();
            Assert(!deniedAd.Succeeded && wallet.Get("coins") == 100, "IAds must fail-closed before consent");

            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var okAd = ads.ShowRewardedAsync("double_coins", Reward.Of("coins", 200)).GetAwaiter().GetResult();
            Assert(okAd.Succeeded && wallet.Get("coins") == 300, "IAds.ShowRewardedAsync should grant frozen reward");

            // 3. IStore Purchase "no_ads_pack" -> entitlement automatically blocks subsequent interstitial!
            var channel = new DevSimPurchaseChannel(faults);
            var gateway = new DevSimPurchaseVerificationGateway(faults);
            var catalog = new ProductCatalog(requireRegisteredProducts: true, storeId: channel.StoreId);
            catalog.Register(new ProductDefinition("no_ads_pack", ProductKind.NonConsumable, null, 2.99, "USD"));
            var guard = new MonetizationTransactionGuard(null, session);
            var proc = new PurchaseOrderProcessor(channel, gateway, rawSave, ordersModel, entSvc, fulfill, guard, catalog: catalog);
            var purchaseSvc = new PurchaseService(channel, gateway, session, rawSave, ordersModel, proc, entSvc, fulfill, guard, catalog);
            IStore iStore = new StoreFacade(purchaseSvc, catalog, entitlementsModel);

            var disp = iStore.GetProduct("no_ads_pack");
            Assert(disp.ProductId == "no_ads_pack" && !iStore.HasEntitlement("no_ads"), "IStore initial state mismatch");
            var buyRes = iStore.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(buyRes.Succeeded && iStore.HasEntitlement("no_ads"), "IStore.PurchaseAsync failed to grant entitlement");

            var blockedInter = ads.TryShowInterstitialAsync("level_complete").GetAwaiter().GetResult();
            Assert(!blockedInter.Succeeded, "Interstitial must be automatically blocked once IStore grants no_ads");
        }

        private sealed class FakeNetworkStatus : INetworkStatus
        {
            private bool _online = true;
            public bool IsOnline => _online;
            public NetworkReachabilityKind Reachability => _online ? NetworkReachabilityKind.Wifi : NetworkReachabilityKind.Offline;
            public event Action<bool> OnlineChanged;
            public void SetOnline(bool online)
            {
                if (_online == online) return;
                _online = online;
                OnlineChanged?.Invoke(online);
            }
        }

        private sealed class V2NetRecordingSink : IAnalyticsSink
        {
            public readonly List<string> Events = new List<string>();
            public void Track(in AnalyticsEvent evt) => Events.Add(evt.Name);
        }

        private sealed class DelayedAdProvider : IAdMediationProvider
        {
            public UniTaskCompletionSource<OperationResult> Gate;
            public bool ObservedCancelled;
#pragma warning disable CS0067
            public event Action<AdRevenueInfo> RevenueObserved;
#pragma warning restore CS0067
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
                => UniTask.FromResult(OperationResult.Completed());
            public async UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
            {
                using (ct.Register(() => ObservedCancelled = true))
                    return await Gate.Task;
            }
        }

        private static void V2_NetworkStatus_GatesAdsAndAnalytics_And_TransactionScopeIsolatesUiClose()
        {
            var net = new FakeNetworkStatus();
            var store = new InMemoryBucketStore();
            var clock = new FakeClock();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.v2.net", "app", PlayerId.Parse("p1")), true);
            var inv = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            var prefs = new ConsentPrefsModel();
            var quotes = new FrozenQuoteLedgerModel();
            var adState = new AdPolicyStateModel();
            var pending = new PendingFulfillmentLedgerModel();
            var entModel = new EntitlementLedgerModel();
            var models = new ISaveableModel[] { inv, claims, prefs, quotes, adState, pending, entModel };
            var rawSave = new ShardedSaveService(store, session, models);
            rawSave.LoadForCurrentSession();

            var consent = new LocalConsentService(prefs, rawSave);
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);

            // 1. AnalyticsPipelineService respects INetworkStatus and auto-flushes when back online
            var sink = new V2NetRecordingSink();
            using var analytics = new AnalyticsPipelineService(new IAnalyticsSink[] { sink }, consent, networkStatus: net);
            net.SetOnline(false);
            Assert(analytics.Track("level_start") && sink.Events.Count == 0 && analytics.BufferedCount == 1,
                "Analytics should buffer while INetworkStatus reports offline");
            net.SetOnline(true);
            Assert(sink.Events.Count == 1 && analytics.BufferedCount == 0,
                "Analytics should auto-flush when INetworkStatus transitions back online");

            // 2. AdPolicyPipeline NetworkOnlineRule blocks interstitial when INetworkStatus reports offline (no simulation faults!)
            var adProv = new DelayedAdProvider();
            var pres = new AdPresentationCoordinator(adProv, consent);
            var fulfillPort = new EconomyFulfillmentPort(inv, clock);
            var fulfill = new MonetizationFulfillmentService(rawSave, pending, claims, fulfillPort);
            var freq = new AdFrequencyTracker(rawSave, adState, clock, session);
            var policySettings = new AdPolicySettings { MinLevelForInterstitial = 1, RequireTutorialCompleted = false, InterstitialCooldownSeconds = 0, PostRewardedCooldownSeconds = 0 };
            var rules = AdPolicyPipeline.CreateDefaultInterstitialRules(policySettings, freq, adProv, entModel, consent, null, faults: null, networkStatus: net);
            var policy = new AdPolicyPipeline(policySettings, rules, null, clock);

            net.SetOnline(false);
            var offTrace = policy.Evaluate(new AdPlacementContext("opp", "inter_1"), isShowingAd: false);
            Assert(!offTrace.Allowed && offTrace.Steps.Any(s => s.RuleName == "NetworkOnline" && !s.Passed && s.Detail == "device_offline"),
                "NetworkOnlineRule must block when INetworkStatus is offline");
            net.SetOnline(true);
            var onTrace = policy.Evaluate(new AdPlacementContext("opp", "inter_1"), isShowingAd: false);
            Assert(onTrace.Allowed, "NetworkOnlineRule should allow when INetworkStatus is back online");

            // 3. AdServiceFacade with LifecycleScopeRegistry isolates rewarded ad fulfillment from WindowScope close!
            using var scopes = new LifecycleScopeRegistry();
            using var winScope = new WindowScope();
            IAds ads = new AdServiceFacade(
                new InterstitialAdService(policy, pres, freq),
                new RewardedAdService(pres, rawSave, claims, quotes, fulfill, freq, policySettings),
                new BannerAdService(pres, entModel, policySettings),
                scopes);

            adProv.Gate = new UniTaskCompletionSource<OperationResult>();
            var uiTask = ads.ShowRewardedAsync("bonus", Reward.Of("coins", 150), winScope.OpenToken);
            // User closes the UI window mid-ad -> UI task cancels, but underlying ad transaction stays alive!
            winScope.CloseAndReset();
            var uiCancelled = false;
            try { uiTask.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { uiCancelled = true; }
            Assert(uiCancelled && !adProv.ObservedCancelled,
                "Closing WindowScope must cancel UI waiter WITHOUT cancelling underlying ad transaction");

            // Ad SDK finishes rewarding after window closed -> player STILL receives coins!
            adProv.Gate.TrySetResult(OperationResult.Completed());
            var waitUntil = Environment.TickCount64 + 2000;
            while (inv.GetTotal("coins") != 150 && Environment.TickCount64 < waitUntil)
                Thread.Sleep(5);
            Assert(inv.GetTotal("coins") == 150,
                $"Rewarded ad should still credit 150 coins after UI window closed, got {inv.GetTotal("coins")}");

            // 4. Parameterized DebugCommandRegistry
            var cmdReg = new DebugCommandRegistry();
            string receivedArg = null;
            using (cmdReg.Register("Eco", "add_coins", arg => receivedArg = arg, defaultArgument: "500"))
            {
                Assert(cmdReg.TryInvoke("Eco", "add_coins") && receivedArg == "500", "Default parameterized arg failed");
                Assert(cmdReg.TryInvoke("Eco", "add_coins", "9999") && receivedArg == "9999", "Explicit parameterized arg failed");
            }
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
