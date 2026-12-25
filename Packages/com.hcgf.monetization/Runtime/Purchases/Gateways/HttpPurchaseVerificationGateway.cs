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
        public string DefaultStoreId { get; set; } = "apple";
    }

    /// <summary>
    /// Focused HTTP IAP verification gateway implementing IPurchaseVerificationGateway over IBffHttpClient.
    /// Strictly handles ONLY /v1/iap/* endpoints — zero auth/clock/cloud-save logic.
    /// Separates terminal rejections (400/403/404/409/422) from transient errors (401/408/429/5xx)
    /// so network or auth glitches NEVER cancel a paid IAP order.
    /// </summary>
    public sealed class HttpPurchaseVerificationGateway : IPurchaseVerificationGateway
    {
        private readonly IBffHttpClient _bff;
        private readonly string _defaultStoreId;

        public HttpPurchaseVerificationGateway(IBffHttpClient bff, string defaultStoreId = "apple")
        {
            _bff = bff ?? throw new ArgumentNullException(nameof(bff));
            _defaultStoreId = string.IsNullOrWhiteSpace(defaultStoreId) ? "apple" : defaultStoreId.Trim();
        }

        public UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct)
            => PrecreateOrderAsync(ownerStorageId, productId, storeId, idempotencyKey: null, ct);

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
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);

            var obj = MiniJsonReader.ParseObject(resp.Body);
            var oid = obj.GetString("orderId");
            return string.IsNullOrEmpty(oid)
                ? OperationResult<string>.Rejected(ErrorCode.VerificationFailed)
                : OperationResult<string>.Completed(oid);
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
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct)
        {
            var resp = await _bff.GetAuthenticatedAsync(ownerStorageId, "/v1/iap/orders/" + Uri.EscapeDataString(orderId), allowRetry: true, ct: ct);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        private static bool IsTerminalClientRejection(int statusCode)
            => statusCode == 400 || statusCode == 403 || statusCode == 404 || statusCode == 409 || statusCode == 422;

        private static OperationResult<VerifiedOrderGrant> ParseOrderGrant(string json)
        {
            var obj = MiniJsonReader.ParseObject(json);
            var oid = obj.GetString("orderId", string.Empty);
            var status = obj.GetString("status", string.Empty);
            if (string.Equals(status, "REFUNDED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "CANCELLED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed, "order_" + status.ToLowerInvariant());
            }

            var ent = obj.GetString("entitlementId");
            var price = obj.GetDouble("priceUsd");
            var cur = obj.GetString("currency", "USD");

            RewardSpec rewards = null;
            var grantObjs = obj.GetObjects("grants");
            if (grantObjs.Count > 0)
            {
                var items = new List<ItemAmount>(grantObjs.Count);
                for (var i = 0; i < grantObjs.Count; i++)
                {
                    var g = grantObjs[i];
                    var gItem = g.GetString("itemId");
                    var gAmt = g.GetInt64("amount");
                    if (string.IsNullOrEmpty(gItem) || gAmt <= 0) continue;
                    var origin = string.Equals(g.GetString("origin"), "Free", StringComparison.OrdinalIgnoreCase)
                        ? CurrencyOrigin.Free
                        : CurrencyOrigin.Paid;
                    var auth = string.Equals(g.GetString("authority"), "Authoritative", StringComparison.OrdinalIgnoreCase)
                        ? AssetAuthority.Authoritative
                        : AssetAuthority.Local;
                    items.Add(new ItemAmount(gItem, gAmt, auth, origin));
                }
                if (items.Count > 0)
                    rewards = new RewardSpec(items.ToArray());
            }
            else
            {
                var item = obj.GetString("grantItemId");
                var amt = obj.GetInt64("grantAmount");
                if (!string.IsNullOrEmpty(item) && amt > 0)
                    rewards = RewardSpec.PaidLocal(item, amt);
            }

            var grant = new VerifiedOrderGrant
            {
                OrderId = oid,
                EntitlementId = ent,
                Rewards = rewards,
                IsPendingServerPush = string.Equals(status, "PENDING", StringComparison.OrdinalIgnoreCase),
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
