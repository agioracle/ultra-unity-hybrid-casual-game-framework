using System;
using System.Linq;
using HCGF.Contracts.Debug;
using HCGF.Debug;
using HCGF.Monetization.Simulation;
using System.Net.Http;
using System.Text;
using HCGF.Online.CloudSave;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Save;
using HCGF.Economy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Purchases.Gateways;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Monetization.Purchases.Services;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Monetization.Tests
{
    internal static partial class Program
    {
        private sealed class CheckoutFixture : IDisposable
        {
            public readonly PlayerSessionService Session = SignIn("checkout_a");
            public readonly LocalClaimLedgerModel Claims = new LocalClaimLedgerModel();
            public readonly PendingFulfillmentLedgerModel Pending = new PendingFulfillmentLedgerModel();
            public readonly PendingOrderLedgerModel Orders = new PendingOrderLedgerModel();
            public readonly EntitlementLedgerModel Rights = new EntitlementLedgerModel();
            public readonly DualLedgerInventoryModel Inventory = new DualLedgerInventoryModel();
            public readonly ShardedSaveService Save;
            public readonly FakePurchaseChannel Channel;
            public readonly PurchaseService Purchases;

            public CheckoutFixture(IPurchaseVerificationGateway gateway, InMemoryBucketStore store,
                PurchaseProtocolFamily family = PurchaseProtocolFamily.ReceiptPull)
            {
                Channel = new FakePurchaseChannel("mock", family);
                Save = new ShardedSaveService(store, Session, new ISaveableModel[] { Claims, Pending, Orders, Rights, Inventory });
                Save.LoadForCurrentSession();
                var rights = new EntitlementService(Save, Rights);
                var fulfillment = new MonetizationFulfillmentService(Save, Pending, Claims,
                    new EconomyFulfillmentPort(Inventory), session: Session);
                var processor = new PurchaseOrderProcessor(Channel, gateway, Save, Orders, rights, fulfillment);
                Purchases = new PurchaseService(Channel, gateway, Session, Save, Orders, processor, rights, fulfillment);
            }

            public void Dispose() => Session.Dispose();
        }

        private static HttpPurchaseVerificationGateway TestGateway(Func<HttpTransportRequest, HttpResponse> respond)
        {
            using var session = SignIn("checkout_a");
            var owner = session.Current.Scope.StorageId;
            var transport = new StubHttpTransport(req => req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal)
                ? new HttpResponse(200, "{\"token\":\"test\",\"scopeId\":\"" + owner + "\"}")
                : respond(req));
            return new HttpPurchaseVerificationGateway(new BffSessionClient(
                new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 0)));
        }

        private static void Checkout_RejectedSimulationCannotSettle()
        {
            using var faults = new RuntimeSimulationFaultSource();
            var gateway = new DevSimPurchaseVerificationGateway(faults);
            using var f = new CheckoutFixture(gateway, new InMemoryBucketStore());
            var channel = new DevSimPurchaseChannel(faults) { ProtocolFamily = PurchaseProtocolFamily.OrderPrecreatePushPoll };
            var rights = new EntitlementService(f.Save, f.Rights);
            var fulfillment = new MonetizationFulfillmentService(f.Save, f.Pending, f.Claims,
                new EconomyFulfillmentPort(f.Inventory), session: f.Session);
            var processor = new PurchaseOrderProcessor(channel, gateway, f.Save, f.Orders, rights, fulfillment);
            var purchases = new PurchaseService(channel, gateway, f.Session, f.Save, f.Orders, processor, rights, fulfillment);
            faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal,
                SimulatedPurchaseOutcome.Rejected, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal,
                SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.Default));
            Assert(purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Status == OperationStatus.Rejected, "push rejection");
            faults.ClearAll();
            f.Save.LoadForCurrentSession();
            Assert(purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded && channel.DispatchCount == 0 &&
                f.Orders.Orders.Single().IsTerminal && !f.Rights.HasEntitlement("no_ads") && f.Inventory.GetTotal("gems") == 0,
                "rejected simulated order granted on recovery");
            Assert(purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Succeeded &&
                f.Inventory.GetTotal("gems") == 100, "new purchase must still settle");
        }

        private static void Checkout_StaleRefund()
        {
            using var f = new CheckoutFixture(new FakeVerificationGateway(), new InMemoryBucketStore());
            var owner = f.Session.Current.Scope.StorageId;
            var stale = true;
            var transport = new StubHttpTransport(req =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                    return new HttpResponse(200, "{\"token\":\"test\",\"scopeId\":\"" + owner + "\"}");
                var body = "{\"scopeId\":\"" + owner + "\",\"entitlements\":" + (stale ? "[]" : "[\"no_ads\"]") +
                    ",\"revocations\":[{\"orderStatus\":\"REFUNDED\",\"revocationId\":\"prior\",\"orderId\":\"old\",\"entitlementId\":\"no_ads\"}]}";
                if (stale)
                {
                    stale = false;
                    Assert(f.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Succeeded, "repurchase");
                }
                return new HttpResponse(200, body);
            });
            var sync = new BffRevocationSyncService(new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport)),
                f.Session, f.Purchases);
            Assert(sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().IsPendingRecovery &&
                f.Rights.HasEntitlement("no_ads"), "stale response revoked repurchase");
            Assert(sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded &&
                f.Rights.HasEntitlement("no_ads"), "fresh response did not preserve repurchase");
        }

        private static void Checkout_AbandonedIntent()
        {
            using var f = new CheckoutFixture(new FakeVerificationGateway(), new InMemoryBucketStore());
            using (var batch = f.Save.BeginBatch(SaveBucket.CommercialLedger))
            {
                foreach (var state in new[] { PurchaseOrderState.IntentPersisted, PurchaseOrderState.Dispatched })
                    f.Orders.Upsert(batch, new PendingPurchaseOrder { OrderId = state.ToString(), State = state,
                        OwnerStorageId = f.Session.Current.Scope.StorageId, ProtocolFamily = PurchaseProtocolFamily.ReceiptPull });
                Assert(f.Save.Commit(batch).Succeeded, "seed interrupted orders");
            }
            f.Save.LoadForCurrentSession();
            Assert(f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().IsPendingRecovery, "missing dispatched receipt");
            f.Save.LoadForCurrentSession();
            Assert(f.Orders.Find("IntentPersisted").State == PurchaseOrderState.Cancelled &&
                f.Orders.Find("Dispatched").State == PurchaseOrderState.Dispatched &&
                f.Orders.GetPendingOrders().Count == 1 && f.Channel.LastStoreSku == null, "incorrect dispatch barrier");
        }

        private static void Checkout_LatePush()
        {
            var store = new InMemoryBucketStore();
            var gateway = new FakeVerificationGateway { FamilyBPendingOnce = true };
            using var f = new CheckoutFixture(gateway, store, PurchaseProtocolFamily.OrderPrecreatePushPoll);
            f.Channel.FailDispatch = true;
            var sale = f.Purchases.PurchaseAsync("gems_500").GetAwaiter().GetResult();
            f.Save.LoadForCurrentSession();
            Assert(sale.IsPendingRecovery && !f.Orders.Find(sale.Receipt).IsTerminal, "bridge prematurely closed order");
            Assert(f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded &&
                f.Inventory.GetTotal("gems") == 0 && f.Orders.GetPendingOrders().Count == 1, "pending push was settled");
            for (int i = 0; i < 2; i++)
                Assert(f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded &&
                    f.Inventory.GetTotal("gems") == 500 && f.Orders.Find(sale.Receipt).IsTerminal, "late payment lost or replayed");
        }

        private static void Checkout_EntitlementSwitch()
        {
            using var f = new CheckoutFixture(new FakeVerificationGateway(), new InMemoryBucketStore());
            var original = f.Session.Current.Scope;
            f.Rights.EntitlementChanged += (_, active) =>
            {
                if (!active) return;
                f.Session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("buyer_b")), true);
                f.Save.LoadForCurrentSession();
            };
            var result = f.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            var key = OperationId.Compose("iap", result.Receipt);
            Assert(result.IsPendingRecovery && result.Reason == ErrorCode.OwnerChanged, "unfenced entitlement callback");
            f.Save.LoadForCurrentSession();
            Assert(!f.Claims.HasClaimed(key) && f.Inventory.GetTotal("gems") == 0 && f.Orders.Orders.Count == 0 &&
                f.Pending.Entries.Count == 0 && !f.Rights.HasEntitlement("no_ads"), "A's order entered B's storage");
            f.Session.SignIn(original, true);
            f.Save.LoadForCurrentSession();
            for (var i = 0; i < 2; i++)
            {
                Assert(f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded, "original owner recovery");
                f.Save.LoadForCurrentSession();
                Assert(f.Claims.HasClaimed(key) && f.Inventory.GetBalance("gems").Paid == 100 &&
                    f.Orders.Find(result.Receipt).Acknowledged && f.Rights.HasEntitlement("no_ads"), "original owner delivery");
            }
        }

        private static void Checkout_WalletOverflow()
        {
            var store = new InMemoryBucketStore();
            var calls = 0;
            string request = null;
            var gateway = TestGateway(req =>
            {
                calls++;
                if (calls == 1)
                {
                    request = req.JsonBody;
                    return new HttpResponse(409, "{\"error\":\"wallet_overflow\"}");
                }
                Assert(req.JsonBody == request, "recovery changed original receipt");
                var id = MiniJsonReader.ParseObject(request).GetString("clientOrderId");
                using var owner = SignIn("checkout_a");
                return new HttpResponse(200, "{\"scopeId\":\"" + owner.Current.Scope.StorageId +
                    "\",\"productId\":\"pack\",\"storeId\":\"mock\",\"protocolFamily\":\"ReceiptPull\",\"orderId\":\"srv\"," +
                    "\"clientOrderId\":\"" + id + "\",\"status\":\"PAID\",\"grantItemId\":\"gems\",\"grantAmount\":100}");
            });
            using (var f = new CheckoutFixture(gateway, store))
            {
                var result = f.Purchases.PurchaseAsync("pack").GetAwaiter().GetResult();
                Assert(result.IsPendingRecovery && result.Reason.ToString() == "wallet_overflow", "overflow cancelled order");
            }
            using var resumed = new CheckoutFixture(gateway, store);
            var saved = resumed.Orders.Orders.Single();
            Assert(!saved.Acknowledged && saved.StoreToken == "tok_" + saved.OrderId, "lost receipt");
            for (var i = 0; i < 2; i++)
                Assert(resumed.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded, "receipt retry");
            Assert(calls == 2 && resumed.Inventory.GetBalance("gems").Paid == 100 &&
                resumed.Orders.Find(saved.OrderId).Acknowledged, "retry must settle once");
        }

        private static void Checkout_ReservationAndMigration(string baseUrl, IHttpTransport real, HttpClient http)
        {
            const PurchaseProtocolFamily family = PurchaseProtocolFamily.OrderPrecreatePushPoll;
            var storage = new InMemoryBucketStore();
            string firstId = null;
            bool loseReply = true;
            int launches = 0;
            var dropped = new AsyncStubHttpTransport(async (request, ct) =>
            {
                var response = await real.SendAsync(request, ct);
                if (request.Url.EndsWith("/v1/iap/precreate", StringComparison.Ordinal) && response.IsSuccess && loseReply)
                {
                    firstId ??= MiniJsonReader.ParseObject(response.Body).GetString("orderId");
                    return new HttpResponse(503, "");
                }
                return response;
            });
            var bff = new BffSessionClient(new UnityHttpService(baseUrl, dropped, maxGetRetries: 0));
            var gateway = new HttpPurchaseVerificationGateway(bff);
            using (var lost = new CheckoutFixture(gateway, storage, family))
            {
                lost.Channel.OnCheckoutHook = () => launches++;
                Assert(lost.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().IsPendingRecovery &&
                    firstId != null && launches == 0, "precreate response must be lost after server commit");
            }
            loseReply = false;
            using (var retry = new CheckoutFixture(gateway, storage, family))
            {
                retry.Channel.OnCheckoutHook = () => launches++;
                Assert(retry.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Reason.ToString() == "checkout_retry_required" &&
                    launches == 0, "background recovery must not launch checkout");
                storage.NextWriteOutcome = BucketWriteOutcome.Failed;
                Assert(!retry.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Succeeded &&
                    launches == 0, "no checkout before durable handoff");
                storage.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            }
            using var f = new CheckoutFixture(gateway, storage, family);
            f.Channel.OnCheckoutHook = () => launches++;
            Assert(f.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().IsPendingRecovery &&
                f.Orders.Orders.Single().OrderId == firstId && launches == 1, "retry did not bind the original reservation");
            var source = f.Session.Current.Scope;
            var target = new PlatformScope(source.GameId, source.PlatformKey, PlayerId.Parse("checkout_member"));
            var migration = new GuestAccountMigrationService(new HttpCloudSaveTransport(bff), f.Session, storage, f.Save);
            OperationResult Move()
            {
                f.Session.SignIn(target, true);
                f.Save.LoadForCurrentSession();
                return migration.MigrateGuestAccountAsync(source, target, OperationId.Parse("checkout_move")).GetAwaiter().GetResult();
            }
            void Webhook(string endpoint, string order)
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v1/iap/" + endpoint);
                req.Headers.TryAddWithoutValidation("X-Webhook-Secret", "loopback_secret");
                req.Content = new StringContent("{\"scopeId\":\"" + f.Session.Current.Scope.StorageId +
                    "\",\"orderId\":\"" + order + "\",\"revocationId\":\"rev_" + order + "\"}", Encoding.UTF8, "application/json");
                using var response = http.SendAsync(req).GetAwaiter().GetResult();
                Assert(response.IsSuccessStatusCode, endpoint + " callback failed");
            }
            var blocked = Move();
            Assert(blocked.IsPendingRecovery && blocked.Reason.ToString() == "order_pending" &&
                f.Orders.Orders.Count == 0 && f.Inventory.GetTotal("gems") == 0, "migration copied an unsettled order");
            f.Session.SignIn(source, true);
            f.Save.LoadForCurrentSession();
            Webhook("webhook/push", firstId);
            Assert(f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult().Succeeded &&
                f.Inventory.GetBalance("gems").Paid == 100 && launches == 1, "guest recovery after migration refusal");
            Assert(f.Purchases.PurchaseAsync("gems_500").GetAwaiter().GetResult().IsPendingRecovery, "second pending order");
            var second = f.Orders.Orders.Single(x => !x.IsTerminal).OrderId;
            Webhook("refund", second);
            var sync = new BffRevocationSyncService(bff, f.Session, f.Purchases);
            Assert(sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded &&
                f.Orders.Find(second).State == PurchaseOrderState.Cancelled, "cancel unpaid order");
            Assert(Move().Succeeded && f.Inventory.GetBalance("gems").Paid == 100, "migration after settlement failed");
            Webhook("refund", firstId);
            for (int i = 0; i < 2; i++)
            {
                Assert(sync.SyncServerRevocationsAsync().GetAwaiter().GetResult().Succeeded, "guest cancellation blocked later refund");
                f.Save.LoadForCurrentSession();
                Assert(f.Orders.Find(firstId).State == PurchaseOrderState.Refunded &&
                    f.Orders.Find(second).State == PurchaseOrderState.Cancelled &&
                    f.Inventory.GetTotal("gems") == 0 && !f.Rights.HasEntitlement("no_ads"), "migrated reversal mismatch");
            }
        }

        private sealed class QueryableReceiptChannel : IPurchaseChannel, IStorePendingTransactionQuery
        {
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public string PendingToken;

            public CapabilityReadiness CheckReadiness(string operation = null)
                => CapabilityReadiness.Ready();

            public Cysharp.Threading.Tasks.UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(
                string productId, string storeSku, string orderId, System.Threading.CancellationToken ct = default)
                => Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult<string>.Completed(PendingToken ?? "tok"));

            public Cysharp.Threading.Tasks.UniTask<OperationResult> AcknowledgeOrConsumeAsync(string orderId, System.Threading.CancellationToken ct = default)
                => Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult.Completed(orderId));

            public Cysharp.Threading.Tasks.UniTask<OperationResult<string>> TryQueryPendingReceiptAsync(
                string productId, string storeSku, string orderId, System.Threading.CancellationToken ct = default)
                => Cysharp.Threading.Tasks.UniTask.FromResult(string.IsNullOrEmpty(PendingToken)
                    ? OperationResult<string>.Rejected(ErrorCode.NotFound)
                    : OperationResult<string>.Completed(PendingToken));
        }

        private sealed class DeferredHttpTransport : IHttpTransport
        {
            private readonly Func<HttpTransportRequest, System.Threading.CancellationToken, Cysharp.Threading.Tasks.UniTask<HttpResponse>> _handler;
            public DeferredHttpTransport(Func<HttpTransportRequest, System.Threading.CancellationToken, Cysharp.Threading.Tasks.UniTask<HttpResponse>> handler) => _handler = handler;
            public Cysharp.Threading.Tasks.UniTask<HttpResponse> SendAsync(HttpTransportRequest req, System.Threading.CancellationToken ct) => _handler(req, ct);
        }

        private sealed class CountingMigrationTransport : IBucketedCloudSaveTransport
        {
            public int MigrateCalls;
            public Cysharp.Threading.Tasks.UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string s, System.Threading.CancellationToken ct)
                => Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(0, string.Empty)));
            public Cysharp.Threading.Tasks.UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string s, SaveBucket b, System.Threading.CancellationToken ct)
                => GetLatestAsync(s, ct);
            public Cysharp.Threading.Tasks.UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string s, long v, string p, System.Threading.CancellationToken ct)
                => Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, v + 1, new CloudSaveDocument(v + 1, p))));
            public Cysharp.Threading.Tasks.UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(string s, SaveBucket b, long v, string p, string a, System.Threading.CancellationToken ct)
                => PutCasAsync(s, v, p, ct);
            public Cysharp.Threading.Tasks.UniTask<OperationResult> MigrateGuestAsync(string f, string t, string m, System.Threading.CancellationToken ct)
            {
                MigrateCalls++;
                return Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult.Completed(m));
            }
        }

        private sealed class CountingRevocationHandler : IEntitlementRevocationHandler
        {
            public int Calls;
            public Cysharp.Threading.Tasks.UniTask HandleRevocationAsync(EntitlementRevocationContext context, System.Threading.CancellationToken ct = default)
            {
                Calls++;
                return Cysharp.Threading.Tasks.UniTask.CompletedTask;
            }
        }

        private static void Wave2_FamilyA_InterruptedCheckout_RecoveryAndAbandonment()
        {
            using var session = SignIn("wave2_fama");
            var store = new InMemoryBucketStore();
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var rightsModel = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, orders, rightsModel, inv });
            save.LoadForCurrentSession();

            var rights = new EntitlementService(save, rightsModel);
            var fulfillment = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(inv), session: session);
            var channel = new QueryableReceiptChannel { PendingToken = "recovered_apple_tx_1" };
            var gateway = new FakeVerificationGateway();
            var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, rights, fulfillment);
            var purchases = new PurchaseService(channel, gateway, session, save, orders, processor, rights, fulfillment);

            // Simulate crash right after persisting Created Family A order (empty StoreToken).
            var orphan = new PendingPurchaseOrder
            {
                OrderId = "fama_crash_1",
                ProductId = "no_ads_pack",
                StoreId = "apple",
                OwnerStorageId = session.Current.Scope.StorageId,
                ProtocolFamily = PurchaseProtocolFamily.ReceiptPull,
                State = PurchaseOrderState.Created,
                StoreToken = string.Empty
            };
            using (var b = save.BeginBatch(SaveBucket.CommercialLedger)) { orders.Upsert(b, orphan); save.Commit(b); }

            // 1. RecoverPendingAsync queries IStorePendingTransactionQuery and completes the order.
            var rec = purchases.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(rec.Succeeded, "Family A interrupted checkout should recover via IStorePendingTransactionQuery");
            Assert(orders.Find("fama_crash_1").Acknowledged && rightsModel.HasEntitlement("no_ads"), "Order should be fulfilled & acknowledged");

            // 2. Manual AttachRecoveredReceiptAsync and AbandonUnverifiedOrderAsync when no store receipt exists.
            channel.PendingToken = null;
            var orphan2 = new PendingPurchaseOrder
            {
                OrderId = "fama_crash_2",
                ProductId = "gems_500",
                StoreId = "apple",
                OwnerStorageId = session.Current.Scope.StorageId,
                ProtocolFamily = PurchaseProtocolFamily.ReceiptPull,
                State = PurchaseOrderState.Created,
                StoreToken = string.Empty
            };
            var orphan3 = new PendingPurchaseOrder
            {
                OrderId = "fama_crash_3",
                ProductId = "gems_500",
                StoreId = "apple",
                OwnerStorageId = session.Current.Scope.StorageId,
                ProtocolFamily = PurchaseProtocolFamily.ReceiptPull,
                State = PurchaseOrderState.Created,
                StoreToken = string.Empty
            };
            using (var b = save.BeginBatch(SaveBucket.CommercialLedger)) { orders.Upsert(b, orphan2); orders.Upsert(b, orphan3); save.Commit(b); }

            var attached = purchases.AttachRecoveredReceiptAsync("fama_crash_2", "late_store_receipt").GetAwaiter().GetResult();
            Assert(attached.Succeeded && orders.Find("fama_crash_2").Acknowledged, "AttachRecoveredReceiptAsync must settle order");
            var abandoned = purchases.AbandonUnverifiedOrderAsync("fama_crash_3").GetAwaiter().GetResult();
            Assert(abandoned.Succeeded && orders.Find("fama_crash_3").State == PurchaseOrderState.Cancelled && orders.Find("fama_crash_3").Acknowledged,
                "AbandonUnverifiedOrderAsync must cancel unverified Family A order");
        }

        private static void Wave2_FamilyB_UncreatedReservation_AutoCancelOn404()
        {
            var gateway = TestGateway(req =>
            {
                if (req.Url.Contains("/v1/iap/reservations/"))
                    return new HttpResponse(404, "{\"error\":\"order_not_found\"}");
                return new HttpResponse(500, "{}");
            });
            var storage = new InMemoryBucketStore();
            using var f = new CheckoutFixture(gateway, storage, PurchaseProtocolFamily.OrderPrecreatePushPoll);
            var orphan = new PendingPurchaseOrder
            {
                OrderId = "famb_crash_1",
                ProductId = "no_ads_pack",
                StoreId = "mock",
                OwnerStorageId = f.Session.Current.Scope.StorageId,
                ProtocolFamily = PurchaseProtocolFamily.OrderPrecreatePushPoll,
                State = PurchaseOrderState.Created
            };
            using (var b = f.Save.BeginBatch(SaveBucket.CommercialLedger)) { f.Orders.Upsert(b, orphan); f.Save.Commit(b); }

            var rec = f.Purchases.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(rec.Succeeded, "Family B 404 reservation lookup should cancel orphan cleanly");
            Assert(f.Orders.Find("famb_crash_1").State == PurchaseOrderState.Cancelled && f.Orders.Find("famb_crash_1").Acknowledged,
                "Uncreated Family B order must be cancelled after BFF 404");
        }

        private static void Wave2_GuestMigration_PreflightRejectsLocalConflictBeforeRemoteCall()
        {
            var guest = new PlatformScope("com.studio.wave2", "wx", PlayerId.Parse("guest_conflict"));
            var auth = new PlatformScope("com.studio.wave2", "wx", PlayerId.Parse("auth_conflict"));
            using var session = new PlayerSessionService();
            var store = new InMemoryBucketStore();
            var rights = new EntitlementLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { rights });

            session.SignIn(guest, true);
            save.LoadForCurrentSession();
            using (var b = save.BeginBatch(SaveBucket.CommercialLedger)) { rights.Grant(b, "no_ads"); save.Commit(b); }

            session.SignIn(auth, true);
            save.LoadForCurrentSession();
            using (var b = save.BeginBatch(SaveBucket.CommercialLedger)) { rights.Grant(b, "starter_pack"); save.Commit(b); }

            var transport = new CountingMigrationTransport();
            var migration = new GuestAccountMigrationService(transport, session, store, save);
            var res = migration.MigrateGuestAccountAsync(guest, auth, OperationId.Parse("mig_preflight_conflict")).GetAwaiter().GetResult();
            Assert(res.IsPendingRecovery && res.Reason == ErrorCode.SaveRecoveryRequired,
                "Expected local CommercialLedger conflict PendingRecovery(SaveRecoveryRequired)");
            Assert(transport.MigrateCalls == 0, "Remote MigrateGuestAsync must NOT be called when local preflight detects conflict");
        }

        private static void Wave2_BffSession_LeaderCancellationDoesNotPoisonWaiter()
        {
            var gate = new Cysharp.Threading.Tasks.UniTaskCompletionSource<HttpResponse>();
            var requests = 0;
            var transport = new DeferredHttpTransport(async (req, ct) =>
            {
                System.Threading.Interlocked.Increment(ref requests);
                return await gate.Task;
            });
            var bff = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", transport, maxGetRetries: 0));
            using var cts1 = new System.Threading.CancellationTokenSource();
            using var cts2 = new System.Threading.CancellationTokenSource();
            var scope = "com.studio.wave2__app__p1";

            var t1 = bff.AuthenticateScopeAsync(scope, ct: cts1.Token);
            var t2 = bff.AuthenticateScopeAsync(scope, ct: cts2.Token);
            cts1.Cancel();
            gate.TrySetResult(new HttpResponse(200, "{\"token\":\"shared_tok\",\"scopeId\":\"" + scope + "\"}"));

            var leaderCancelled = false;
            try { t1.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { leaderCancelled = true; }
            var r2 = t2.GetAwaiter().GetResult();
            Assert(leaderCancelled, "Cancelled leader must throw OperationCanceledException");
            Assert(r2.Succeeded && r2.Receipt == "shared_tok", "Uncancelled waiter must succeed when leader cancels");
            Assert(requests == 1, "Both callers should share single in-flight auth request");
            var cached = bff.EnsureScopeTokenAsync(scope).GetAwaiter().GetResult();
            Assert(cached == "shared_tok" && requests == 1, "Uncancelled waiter must populate cache");
        }

        private static void Wave2_IndeterminateRevocation_WalletOverflow_And_MalformedLedger()
        {
            // 1. EntitlementService indeterminate commit defers side effects until retry after recovery
            using var session = SignIn("wave2_indet");
            var store = new InMemoryBucketStore();
            var ledger = new EntitlementLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { ledger });
            save.LoadForCurrentSession();
            var handler = new CountingRevocationHandler();
            var events = 0;
            var svc = new EntitlementService(save, ledger, new[] { handler });
            svc.Query.EntitlementChanged += (_, __) => events++;
            Assert(svc.Grant("no_ads").Succeeded, "grant failed");
            Assert(events == 1, "grant event expected");

            store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
            var revCtx = new EntitlementRevocationContext("no_ads", OperationId.Parse("rev_indet_1"), "ord_1");
            var rev1 = svc.RevokeAsync(revCtx).GetAwaiter().GetResult();
            Assert(rev1.IsPendingRecovery && rev1.Reason == ErrorCode.SaveRecoveryRequired, "Indeterminate must return PendingRecovery");
            Assert(handler.Calls == 0 && events == 1, "Side effects must not fire on Indeterminate");

            store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            Assert(save.RetryPendingRecovery().Succeeded, "RetryPendingRecovery must succeed");
            var rev2 = svc.RevokeAsync(revCtx).GetAwaiter().GetResult();
            Assert(rev2.Succeeded && handler.Calls == 1 && events == 2, "Replay after recovery must dispatch revocation handler & event once");

            // 2. HttpRemoteRewardFulfillmentPort maps 409 wallet_overflow to PendingRecovery("wallet_overflow")
            var overflowTransport = new StubHttpTransport(req =>
            {
                if (req.Url.EndsWith("/v1/auth/session", StringComparison.Ordinal))
                    return new HttpResponse(200, "{\"token\":\"tok\",\"scopeId\":\"" + session.Current.Scope.StorageId + "\"}");
                return new HttpResponse(409, "{\"error\":\"wallet_overflow\"}");
            });
            var bff = new BffSessionClient(new UnityHttpService("https://bff.hcgf.local", overflowTransport, maxGetRetries: 0));
            var remotePort = new HttpRemoteRewardFulfillmentPort(bff, session);
            var ov = remotePort.FulfillAuthoritativeAsync(
                new RewardSpec(new ItemAmount("gems", 10, AssetAuthority.Authoritative)), "test", OperationId.Parse("ov_1")).GetAwaiter().GetResult();
            Assert(ov.IsPendingRecovery && ov.Reason.ToString() == "wallet_overflow", "409 wallet_overflow must map to PendingRecovery(wallet_overflow)");

            // 3. PendingPurchaseOrder.TryReadLedger rejects malformed family without mutating caller list
            var existing = new System.Collections.Generic.List<PendingPurchaseOrder>
            {
                new PendingPurchaseOrder { OrderId = "keep_me", ProductId = "p", StoreId = "st" }
            };
            var badBytes = BuildMalformedOrderPayload();
            Assert(!PendingPurchaseOrder.TryReadLedger(badBytes, 1, existing) && existing.Count == 1 && existing[0].OrderId == "keep_me",
                "TryReadLedger must reject invalid ProtocolFamily without clearing caller list");
        }

        private static byte[] BuildMalformedOrderPayload()
        {
            var w = new System.Buffers.ArrayBufferWriter<byte>();
            SaveBinaryIO.WriteInt32(w, 1);
            SaveBinaryIO.WriteString(w, "bad_ord");
            SaveBinaryIO.WriteString(w, "sku");
            SaveBinaryIO.WriteString(w, "owner");
            SaveBinaryIO.WriteByte(w, 99); // invalid PurchaseProtocolFamily
            SaveBinaryIO.WriteString(w, string.Empty);
            SaveBinaryIO.WriteBool(w, false);
            SaveBinaryIO.WriteBool(w, false);
            SaveBinaryIO.WriteByte(w, 0);
            SaveBinaryIO.WriteString(w, "apple");
            SaveBinaryIO.WriteString(w, "USD");
            SaveBinaryIO.WriteInt64(w, 0);
            return w.WrittenSpan.ToArray();
        }

        // Test-only server catalog for the real Go loopback. Exercise both local and server-owned grants.
        private const string LoopbackCatalog = @"[
          {""productId"":""no_ads_pack"",""kind"":""NonConsumable"",""entitlementId"":""no_ads"",""grantItemId"":""gems"",""grantAmount"":100},
          {""productId"":""starter_pack"",""kind"":""NonConsumable"",""storeSkus"":{""apple"":""com.studio.orbitmerge.starter.ios""},
            ""entitlementId"":""starter_pack"",""grants"":[{""itemId"":""coins"",""amount"":2000},{""itemId"":""gems"",""amount"":50}]},
          {""productId"":""gems_500"",""grantItemId"":""gems"",""grantAmount"":500},
          {""productId"":""audit"",""grants"":[{""itemId"":""auditcoins"",""amount"":7,""origin"":""Paid"",""authority"":""Authoritative""},
            {""itemId"":""ticket"",""amount"":1,""origin"":""Paid"",""authority"":""Local""}]}
        ]";
    }
}
