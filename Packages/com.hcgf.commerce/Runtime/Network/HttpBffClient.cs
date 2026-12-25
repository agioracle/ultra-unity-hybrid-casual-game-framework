using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Network;
using HCGF.Kernel.Results;

namespace HCGF.Commerce.Network
{
    /// <summary>
    /// Real HTTP client bridging HCGF.Commerce (IBffPurchaseClient + ICloudSaveTransport)
    /// directly to the standard Go + Gin BFF (Server/hcgf-bff) over IHttpService.
    /// Zero external JSON packages (100% netstandard2.1 + Unity IL2CPP safe).
    /// </summary>
    public sealed class HttpBffClient : IBffPurchaseClient, ICloudSaveTransport
    {
        private readonly IHttpService _http;
        private readonly string _storeId;
        private string _authenticatedScope;

        public HttpBffClient(IHttpService http, string storeId = "apple")
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _storeId = string.IsNullOrWhiteSpace(storeId) ? "apple" : storeId.Trim();
        }

        public async UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(scopeId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var body = $"{{\"scopeId\":\"{Esc(scopeId)}\"}}";
            var resp = await _http.PostJsonAsync("/v1/auth/session", body, allowRetry: true, ct: ct);
            if (!resp.IsSuccess)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
            var tok = ExtractStr(resp.Body, "token");
            if (string.IsNullOrEmpty(tok))
                return OperationResult.Rejected(ErrorCode.VerificationFailed);
            _http.SetDefaultHeader("Authorization", "Bearer " + tok);
            _authenticatedScope = scopeId;
            return OperationResult.Completed(tok);
        }

        private async UniTask<bool> EnsureAuthenticatedAsync(string scopeId, CancellationToken ct)
        {
            if (string.Equals(_authenticatedScope, scopeId, StringComparison.Ordinal)) return true;
            var r = await AuthenticateScopeAsync(scopeId, ct);
            return r.Succeeded;
        }

        private async UniTask<HttpResponse> PostAuthenticatedAsync(string scopeId, string path, string body, bool allowRetry, CancellationToken ct)
        {
            if (!await EnsureAuthenticatedAsync(scopeId, ct))
                return new HttpResponse(0, string.Empty, "auth_unavailable");
            var resp = await _http.PostJsonAsync(path, body, allowRetry: allowRetry, ct: ct);
            if (resp.StatusCode == 401)
            {
                _authenticatedScope = null;
                if (await EnsureAuthenticatedAsync(scopeId, ct))
                    resp = await _http.PostJsonAsync(path, body, allowRetry: allowRetry, ct: ct);
            }
            return resp;
        }

        private async UniTask<HttpResponse> GetAuthenticatedAsync(string scopeId, string path, bool allowRetry, CancellationToken ct)
        {
            if (!await EnsureAuthenticatedAsync(scopeId, ct))
                return new HttpResponse(0, string.Empty, "auth_unavailable");
            var resp = await _http.GetAsync(path, allowRetry: allowRetry, ct: ct);
            if (resp.StatusCode == 401)
            {
                _authenticatedScope = null;
                if (await EnsureAuthenticatedAsync(scopeId, ct))
                    resp = await _http.GetAsync(path, allowRetry: allowRetry, ct: ct);
            }
            return resp;
        }

        public async UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct)
        {
            var effStore = string.IsNullOrWhiteSpace(storeId) ? _storeId : storeId;
            var body = $"{{\"storeId\":\"{Esc(effStore)}\",\"productId\":\"{Esc(productId)}\"}}";
            var resp = await PostAuthenticatedAsync(ownerStorageId, "/v1/iap/precreate", body, allowRetry: false, ct: ct);
            if (resp.StatusCode >= 400 && resp.StatusCode < 500)
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess) return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);
            var oid = ExtractStr(resp.Body, "orderId");
            return string.IsNullOrEmpty(oid)
                ? OperationResult<string>.Rejected(ErrorCode.VerificationFailed)
                : OperationResult<string>.Completed(oid);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeToken, CancellationToken ct)
        {
            var body = $"{{\"storeId\":\"{Esc(_storeId)}\",\"clientOrderId\":\"{Esc(orderId)}\",\"productId\":\"{Esc(productId)}\",\"receiptToken\":\"{Esc(storeToken)}\"}}";
            var resp = await PostAuthenticatedAsync(ownerStorageId, "/v1/iap/verify-receipt", body, allowRetry: true, ct: ct);
            if (resp.StatusCode >= 400 && resp.StatusCode < 500)
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess) return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct)
        {
            var resp = await GetAuthenticatedAsync(ownerStorageId, "/v1/iap/orders/" + Uri.EscapeDataString(orderId), allowRetry: true, ct: ct);
            if (resp.StatusCode >= 400 && resp.StatusCode < 500)
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess) return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        public async UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
        {
            var resp = await GetAuthenticatedAsync(storageScopeId, "/v1/save", allowRetry: true, ct: ct);
            if (!resp.IsSuccess) return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);
            var ver = ExtractLong(resp.Body, "version");
            var payload = ExtractStr(resp.Body, "payloadBase64") ?? string.Empty;
            return OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(ver, payload));
        }

        public async UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
        {
            var body = $"{{\"expectedVersion\":{expectedVersion},\"payloadBase64\":\"{Esc(payloadBase64)}\"}}";
            var resp = await PostAuthenticatedAsync(storageScopeId, "/v1/save", body, allowRetry: false, ct: ct);

            if (resp.StatusCode == 409)
            {
                var remVer = ExtractLong(resp.Body, "version");
                var remPay = ExtractStr(resp.Body, "payloadBase64") ?? string.Empty;
                return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, remVer, new CloudSaveDocument(remVer, remPay)));
            }
            if (!resp.IsSuccess)
                return OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable);

            var newVer = ExtractLong(resp.Body, "version");
            return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, newVer, new CloudSaveDocument(newVer, payloadBase64)));
        }

        public async UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            var body = $"{{\"fromGuestScopeId\":\"{Esc(fromGuestScopeId)}\",\"migrationId\":\"{Esc(migrationId)}\"}}";
            var resp = await PostAuthenticatedAsync(toAuthScopeId, "/v1/account/migrate-guest", body, allowRetry: true, ct: ct);
            if (resp.StatusCode == 403)
                return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
            return resp.IsSuccess ? OperationResult.Completed(migrationId) : OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
        }

        private static OperationResult<VerifiedOrderGrant> ParseOrderGrant(string json)
        {
            var oid = ExtractStr(json, "orderId") ?? string.Empty;
            var status = ExtractStr(json, "status") ?? string.Empty;
            if (string.Equals(status, "REFUNDED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "CANCELLED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed, "order_" + status.ToLowerInvariant());
            }

            var ent = ExtractStr(json, "entitlementId");
            var item = ExtractStr(json, "grantItemId");
            var amt = ExtractLong(json, "grantAmount");
            var price = ExtractDouble(json, "priceUsd");
            var cur = ExtractStr(json, "currency") ?? "USD";
            var grant = new VerifiedOrderGrant
            {
                OrderId = oid,
                EntitlementId = ent,
                LocalRewards = !string.IsNullOrEmpty(item) && amt > 0 ? RewardSpec.Local(item, amt) : null,
                IsPendingServerPush = string.Equals(status, "PENDING", StringComparison.OrdinalIgnoreCase),
                PriceUsd = price,
                CurrencyCode = cur
            };
            return OperationResult<VerifiedOrderGrant>.Completed(grant);
        }

        private static string ExtractStr(string json, string key)
        {
            var m = Regex.Match(json ?? string.Empty, "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : null;
        }

        private static long ExtractLong(string json, string key)
        {
            var m = Regex.Match(json ?? string.Empty, "\"" + key + "\"\\s*:\\s*(-?\\d+)");
            return m.Success && long.TryParse(m.Groups[1].Value, out var v) ? v : 0L;
        }

        private static double ExtractDouble(string json, string key)
        {
            var m = Regex.Match(json ?? string.Empty, "\"" + key + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
            return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0;
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new System.Text.StringBuilder(s.Length + 8);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
