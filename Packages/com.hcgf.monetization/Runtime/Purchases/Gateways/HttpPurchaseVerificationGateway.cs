using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;

namespace HCGF.Monetization.Purchases.Gateways
{
    public sealed class PurchaseGatewaySettings
    {
        // Standalone development players can use a local catalog and simulated verification.
        public bool OfflineDevelopmentCatalog { get; set; }
        public string DefaultStoreId { get; set; } = "apple";
    }

    // A persisted order carries stronger expectations than a standalone status lookup.
    internal interface IBoundOrderPoll
    {
        UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(
            string ownerStorageId, string orderId, string productId, string storeId, CancellationToken ct);
    }

    /// <summary>
    /// Focused HTTP IAP verification gateway implementing IPurchaseVerificationGateway over IBffHttpClient.
    /// Strictly handles ONLY /v1/iap/* endpoints — zero auth/clock/cloud-save logic.
    /// Separates terminal rejections (400/403/404/409/422) from transient errors (401/408/429/5xx)
    /// so network or auth glitches NEVER cancel a paid IAP order.
    /// </summary>
    public sealed class HttpPurchaseVerificationGateway : IPurchaseVerificationGateway, IBoundOrderPoll, IOrderReservationQuery
    {
        private readonly IBffHttpClient _bff;
        private readonly string _defaultStoreId;

        public HttpPurchaseVerificationGateway(IBffHttpClient bff, string defaultStoreId = "apple")
        {
            _bff = bff ?? throw new ArgumentNullException(nameof(bff));
            _defaultStoreId = string.IsNullOrWhiteSpace(defaultStoreId) ? "apple" : defaultStoreId.Trim();
        }

        public UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct)
            => PrecreateOrderAsync(ownerStorageId, productId, storeId, idempotencyKey: Guid.NewGuid().ToString("N"), ct);

        public async UniTask<OperationResult<string>> PrecreateOrderAsync(
            string ownerStorageId,
            string productId,
            string storeId,
            string idempotencyKey,
            CancellationToken ct)
        {
            var effStore = string.IsNullOrWhiteSpace(storeId) ? _defaultStoreId : storeId;
            var body = $"{{\"storeId\":\"{MiniJsonReader.EscapeString(effStore)}\",\"productId\":\"{MiniJsonReader.EscapeString(productId)}\"}}";
            Dictionary<string, string> extraHeaders = null;
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                extraHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Idempotency-Key"] = idempotencyKey.Trim()
                };
            }
            var resp = await _bff.PostAuthenticatedAsync(ownerStorageId, "/v1/iap/precreate", body, allowRetry: !string.IsNullOrWhiteSpace(idempotencyKey), extraHeaders: extraHeaders, ct: ct);
            if (resp.StatusCode == 409)
            {
                var reason = MiniJsonReader.ParseObject(resp.Body).GetString("error");
                if (reason == "guest_already_migrated")
                    return OperationResult<string>.Rejected(ErrorCode.OwnerChanged);
                if (reason == "already_owned" || reason == "order_pending")
                    return OperationResult<string>.Rejected(new ErrorCode(reason));
            }
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);

            var obj = MiniJsonReader.ParseObject(resp.Body);
            // Never reopen a settled order or accept missing identity fields as a match.
            if (!BoundTo(obj, ownerStorageId, productId, effStore, "OrderPrecreatePushPoll") ||
                !obj.TryGetString("orderId", out var oid) || string.IsNullOrWhiteSpace(oid) ||
                !obj.TryGetString("status", out var status))
                return OperationResult<string>.PendingRecovery(ErrorCode.VerificationFailed);
            if (status == "PENDING") return OperationResult<string>.Completed(oid);
            if (status == "CANCELLED" || status == "REFUNDED" || status == "PAID")
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            return OperationResult<string>.PendingRecovery(ErrorCode.VerificationFailed);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(
            string ownerStorageId,
            string orderId,
            string productId,
            string storeId,
            string storeToken,
            CancellationToken ct)
        {
            var effStore = string.IsNullOrWhiteSpace(storeId) ? _defaultStoreId : storeId;
            var body = $"{{\"storeId\":\"{MiniJsonReader.EscapeString(effStore)}\",\"clientOrderId\":\"{MiniJsonReader.EscapeString(orderId)}\",\"productId\":\"{MiniJsonReader.EscapeString(productId)}\",\"receiptToken\":\"{MiniJsonReader.EscapeString(storeToken)}\"}}";
            var resp = await _bff.PostAuthenticatedAsync(ownerStorageId, "/v1/iap/verify-receipt", body, allowRetry: true, ct: ct);
            if (resp.StatusCode == 409)
            {
                var error = MiniJsonReader.ParseObject(resp.Body).GetString("error");
                if (error == "guest_already_migrated")
                    return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.OwnerChanged, receipt: orderId);
                if (error == "wallet_overflow")
                    return OperationResult<VerifiedOrderGrant>.PendingRecovery(new ErrorCode(error), receipt: orderId);
            }
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body, ownerStorageId, productId, effStore, orderId, receipt: true);
        }

        public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct)
            => PollOrderStatusAsync(ownerStorageId, orderId, null, null, ct);

        public async UniTask<OperationResult<string>> LookupReservationAsync(
            string ownerStorageId, string idempotencyKey, string productId, string storeId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(ownerStorageId) || string.IsNullOrWhiteSpace(idempotencyKey))
                return OperationResult<string>.Rejected(ErrorCode.InvalidArgument);
            var effStore = string.IsNullOrWhiteSpace(storeId) ? _defaultStoreId : storeId;
            var resp = await _bff.GetAuthenticatedAsync(ownerStorageId, "/v1/iap/reservations/" + Uri.EscapeDataString(idempotencyKey.Trim()), allowRetry: true, ct: ct);
            if (resp.StatusCode == 404)
                return OperationResult<string>.Rejected(ErrorCode.NotFound);
            if (resp.StatusCode == 409 && MiniJsonReader.ParseObject(resp.Body).GetString("error") == "guest_already_migrated")
                return OperationResult<string>.PendingRecovery(ErrorCode.OwnerChanged);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);

            var obj = MiniJsonReader.ParseObject(resp.Body);
            if (!BoundTo(obj, ownerStorageId, productId, effStore, "OrderPrecreatePushPoll") ||
                !obj.TryGetString("orderId", out var oid) || string.IsNullOrWhiteSpace(oid) ||
                !obj.TryGetString("status", out var status) || string.IsNullOrWhiteSpace(status))
                return OperationResult<string>.PendingRecovery(ErrorCode.VerificationFailed);
            return OperationResult<string>.Completed(oid, status);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(
            string ownerStorageId, string orderId, string productId, string storeId, CancellationToken ct)
        {
            var resp = await _bff.GetAuthenticatedAsync(ownerStorageId, "/v1/iap/orders/" + Uri.EscapeDataString(orderId), allowRetry: true, ct: ct);
            if (resp.StatusCode == 409 && MiniJsonReader.ParseObject(resp.Body).GetString("error") == "guest_already_migrated")
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.OwnerChanged, receipt: orderId);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body, ownerStorageId, productId, storeId, orderId, receipt: false);
        }

        private static bool IsTerminalClientRejection(int statusCode)
            => statusCode == 400 || statusCode == 403 || statusCode == 404 || statusCode == 409 || statusCode == 422;

        private static bool BoundTo(MiniJsonObject obj, string owner, string product, string store, string family)
            => obj.TryGetString("scopeId", out var scope) && !string.IsNullOrWhiteSpace(scope) && scope == owner &&
               obj.TryGetString("protocolFamily", out var protocol) && protocol == family &&
               obj.TryGetString("productId", out var sku) && !string.IsNullOrWhiteSpace(sku) && (product == null || sku == product) &&
               obj.TryGetString("storeId", out var channel) && !string.IsNullOrWhiteSpace(channel) && (store == null || channel == store);

        private static OperationResult<VerifiedOrderGrant> Unverified()
            => OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.VerificationFailed);

        private static OperationResult<VerifiedOrderGrant> ParseOrderGrant(
            string json, string owner, string product, string store, string expectedOrderId, bool receipt)
        {
            var obj = MiniJsonReader.ParseObject(json);
            if (!BoundTo(obj, owner, product, store, receipt ? "ReceiptPull" : "OrderPrecreatePushPoll") ||
                !obj.TryGetString("orderId", out var oid) || string.IsNullOrWhiteSpace(oid) ||
                !obj.TryGetString("status", out var status) || string.IsNullOrWhiteSpace(expectedOrderId))
                return Unverified();
            // Receipt orders have distinct client and server IDs. Check before even processing a refund.
            if (receipt ? !obj.TryGetString("clientOrderId", out var clientId) || clientId != expectedOrderId
                        : oid != expectedOrderId)
                return Unverified();
            if (string.Equals(status, "REFUNDED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "CANCELLED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed, "order_" + status.ToLowerInvariant());
            }

            if (string.Equals(status, "PENDING", StringComparison.OrdinalIgnoreCase))
                return OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = oid, IsPendingServerPush = true });
            if (!string.Equals(status, "PAID", StringComparison.OrdinalIgnoreCase))
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.VerificationFailed);

            string ent = null;
            if (obj.ContainsKey("entitlementId") && (!obj.TryGetString("entitlementId", out ent) || string.IsNullOrWhiteSpace(ent)))
                return Unverified();
            var price = obj.GetDouble("priceUsd");
            var cur = obj.GetString("currency", "USD");

            RewardSpec rewards = null;
            if (obj.ContainsKey("grants"))
            {
                if (!obj.TryGetObjectArray("grants", out var grants) || grants.Count == 0) return Unverified();
                var items = new ItemAmount[grants.Count];
                for (var i = 0; i < grants.Count; i++)
                {
                    var g = grants[i];
                    if (!g.TryGetString("itemId", out var item) || string.IsNullOrWhiteSpace(item) ||
                        !g.TryGetInt64("amount", out var amount) || amount <= 0 ||
                        !g.TryGetString("origin", out var origin) || (origin != "Paid" && origin != "Free") ||
                        !g.TryGetString("authority", out var authority) || (authority != "Local" && authority != "Authoritative"))
                        return Unverified();
                    items[i] = new ItemAmount(item, amount,
                        authority == "Local" ? AssetAuthority.Local : AssetAuthority.Authoritative,
                        origin == "Paid" ? CurrencyOrigin.Paid : CurrencyOrigin.Free);
                }
                rewards = new RewardSpec(items);
            }
            else if (obj.ContainsKey("grantItemId") || obj.ContainsKey("grantAmount"))
            {
                if (!obj.TryGetString("grantItemId", out var item) || string.IsNullOrWhiteSpace(item) ||
                    !obj.TryGetInt64("grantAmount", out var amount) || amount <= 0) return Unverified();
                rewards = RewardSpec.PaidLocal(item, amount);
            }
            if (rewards == null && ent == null) return Unverified();

            var grant = new VerifiedOrderGrant
            {
                OrderId = oid,
                EntitlementId = ent,
                Rewards = rewards,
                PriceUsd = price,
                CurrencyCode = string.IsNullOrEmpty(cur) ? "USD" : cur
            };
            return OperationResult<VerifiedOrderGrant>.Completed(grant);
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseVerificationGateway), Id = "hcgf.monetization.iap.http", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp | HcgfPlatforms.MiniGame)]
    [HcgfRequiresCapability(typeof(IBffHttpClient))]
    internal sealed class HttpPurchaseGatewayProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<PurchaseGatewaySettings>();
            registrar.RegisterFactory<IPurchaseVerificationGateway>(r =>
                new HttpPurchaseVerificationGateway(r.Resolve<IBffHttpClient>(), cfg.DefaultStoreId));
        }
    }
}
