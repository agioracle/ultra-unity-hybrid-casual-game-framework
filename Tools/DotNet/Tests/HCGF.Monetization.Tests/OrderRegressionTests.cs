using System;
using System.Linq;
using HCGF.Contracts.Economy;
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
