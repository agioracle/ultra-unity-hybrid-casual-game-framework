using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Kernel.Results;

namespace HCGF.Commerce.Network
{
    /// <summary>
    /// Decentralized per-module settings POCO for production HttpBffClient wiring (Ch 10.4).
    /// </summary>
    public sealed class BffRuntimeSettings
    {
        public string DefaultStoreId { get; set; } = "apple";
    }

    /// <summary>
    /// Production HTTP client bridging HCGF.Commerce (IBffPurchaseClient + IBucketedCloudSaveTransport)
    /// directly to the standard Go + Gin BFF (Server/hcgf-bff) over IHttpService.
    /// - Per-scope token cache transmitted via per-request Authorization header (zero shared default-header race)
    /// - Transient 401/408/429/5xx return PendingRecovery (never terminally cancelling paid IAP orders)
    /// - Bucket-aware Mode C/D cloud save CAS + authenticated guest migration (fromGuestToken)
    /// - Server time anchor sync into ITrustedClock via GET /v1/time
    /// </summary>
    public sealed class HttpBffClient : IBffPurchaseClient, IBucketedCloudSaveTransport
    {
        private readonly IHttpService _http;
        private readonly string _storeId;
        private readonly ITrustedClock _trustedClock;
        private readonly Func<string, CancellationToken, UniTask<string>> _credentialProvider;
        private readonly Dictionary<string, string> _tokensByScope = new Dictionary<string, string>(StringComparer.Ordinal);

        public HttpBffClient(
            IHttpService http,
            string storeId = "apple",
            ITrustedClock trustedClock = null,
            Func<string, CancellationToken, UniTask<string>> credentialProvider = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _storeId = string.IsNullOrWhiteSpace(storeId) ? "apple" : storeId.Trim();
            _trustedClock = trustedClock;
            _credentialProvider = credentialProvider;
        }

        public async UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, string credential = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(scopeId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            var cred = credential;
            if (string.IsNullOrEmpty(cred) && _credentialProvider != null)
                cred = await _credentialProvider(scopeId, ct);

            var body = string.IsNullOrEmpty(cred)
                ? $"{{\"scopeId\":\"{Esc(scopeId)}\"}}"
                : $"{{\"scopeId\":\"{Esc(scopeId)}\",\"credential\":\"{Esc(cred)}\"}}";
            var resp = await _http.PostJsonAsync("/v1/auth/session", body, allowRetry: true, ct: ct);
            if (!resp.IsSuccess)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
            var tok = ExtractStr(resp.Body, "token");
            if (string.IsNullOrEmpty(tok))
                return OperationResult.Rejected(ErrorCode.VerificationFailed);

            _tokensByScope[scopeId] = tok;
            return OperationResult.Completed(tok);
        }

        public UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, CancellationToken ct = default)
            => AuthenticateScopeAsync(scopeId, null, ct);

        public async UniTask<long?> FetchServerTimeUtcMsAsync(CancellationToken ct = default)
        {
            var resp = await _http.GetAsync("/v1/time", allowRetry: true, ct: ct);
            if (!resp.IsSuccess) return null;
            var ms = ExtractLong(resp.Body, "serverUtcMs");
            if (ms <= 0) return null;
            if (_trustedClock is HCGF.Runtime.Time.TrustedClockService svc)
                svc.ApplyServerAnchor(ms);
            return ms;
        }

        private async UniTask<string> EnsureScopeTokenAsync(string scopeId, CancellationToken ct)
        {
            if (_tokensByScope.TryGetValue(scopeId, out var cached) && !string.IsNullOrEmpty(cached))
                return cached;
            var r = await AuthenticateScopeAsync(scopeId, null, ct);
            return r.Succeeded && _tokensByScope.TryGetValue(scopeId, out var fresh) ? fresh : null;
        }

        private static Dictionary<string, string> BuildAuthHeaders(string token, IReadOnlyDictionary<string, string> extra = null)
        {
            var hdrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Authorization"] = "Bearer " + token
            };
            if (extra != null)
            {
                foreach (var kv in extra)
                    hdrs[kv.Key] = kv.Value;
            }
            return hdrs;
        }

        private async UniTask<HttpResponse> PostAuthenticatedAsync(
            string scopeId, string path, string body, bool allowRetry, CancellationToken ct,
            IReadOnlyDictionary<string, string> extraHeaders = null)
        {
            var tok = await EnsureScopeTokenAsync(scopeId, ct);
            if (string.IsNullOrEmpty(tok))
                return new HttpResponse(0, string.Empty, "auth_unavailable");

            var resp = await _http.PostJsonAsync(path, body, BuildAuthHeaders(tok, extraHeaders), allowRetry: allowRetry, ct: ct);
            if (resp.StatusCode == 401)
            {
                _tokensByScope.Remove(scopeId);
                tok = await EnsureScopeTokenAsync(scopeId, ct);
                if (!string.IsNullOrEmpty(tok))
                    resp = await _http.PostJsonAsync(path, body, BuildAuthHeaders(tok, extraHeaders), allowRetry: allowRetry, ct: ct);
            }
            return resp;
        }

        private async UniTask<HttpResponse> GetAuthenticatedAsync(string scopeId, string path, bool allowRetry, CancellationToken ct)
        {
            var tok = await EnsureScopeTokenAsync(scopeId, ct);
            if (string.IsNullOrEmpty(tok))
                return new HttpResponse(0, string.Empty, "auth_unavailable");

            // Pass per-request Authorization via Post-free Get path; UnityHttpService GetAsync uses default headers unless set,
            // so if _http supports per-request headers or fallback we check cleanly.
            var resp = await SendAuthenticatedGetAsync(path, tok, allowRetry, ct);
            if (resp.StatusCode == 401)
            {
                _tokensByScope.Remove(scopeId);
                tok = await EnsureScopeTokenAsync(scopeId, ct);
                if (!string.IsNullOrEmpty(tok))
                    resp = await SendAuthenticatedGetAsync(path, tok, allowRetry, ct);
            }
            return resp;
        }

        private UniTask<HttpResponse> SendAuthenticatedGetAsync(string path, string token, bool allowRetry, CancellationToken ct)
        {
            if (_http is IPerRequestHeaderHttpService ext)
                return ext.GetAsync(path, BuildAuthHeaders(token), allowRetry, ct);
            // Fallback for custom mock IHttpService implementations in tests: temporarily scope header only around synchronous Send dispatch
            _http.SetDefaultHeader("Authorization", "Bearer " + token);
            try { return _http.GetAsync(path, allowRetry, ct); }
            finally { _http.RemoveDefaultHeader("Authorization"); }
        }

        /// <summary>
        /// Strictly separates terminal business rejections (400/403/404/409/422) from transient errors (401/408/429/5xx/0)
        /// so expired auth, timeouts, or rate limits NEVER cancel a paid IAP order!
        /// </summary>
        private static bool IsTerminalClientRejection(int statusCode)
            => statusCode == 400 || statusCode == 403 || statusCode == 404 || statusCode == 409 || statusCode == 422;

        public async UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, CancellationToken ct)
        {
            var effStore = string.IsNullOrWhiteSpace(storeId) ? _storeId : storeId;
            var body = $"{{\"storeId\":\"{Esc(effStore)}\",\"productId\":\"{Esc(productId)}\"}}";
            var resp = await PostAuthenticatedAsync(ownerStorageId, "/v1/iap/precreate", body, allowRetry: false, ct: ct);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<string>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<string>.Unavailable(ErrorCode.NetworkUnavailable);
            var oid = ExtractStr(resp.Body, "orderId");
            return string.IsNullOrEmpty(oid)
                ? OperationResult<string>.Rejected(ErrorCode.VerificationFailed)
                : OperationResult<string>.Completed(oid);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeToken, CancellationToken ct)
        {
            var body = $"{{\"storeId\":\"{Esc(_storeId)}\",\"clientOrderId\":\"{Esc(orderId)}\",\"productId\":\"{Esc(productId)}\",\"receiptToken\":\"{Esc(storeToken)}\"}}";
            var resp = await PostAuthenticatedAsync(ownerStorageId, "/v1/iap/verify-receipt", body, allowRetry: true, ct: ct);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        public async UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct)
        {
            var resp = await GetAuthenticatedAsync(ownerStorageId, "/v1/iap/orders/" + Uri.EscapeDataString(orderId), allowRetry: true, ct: ct);
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<VerifiedOrderGrant>.Rejected(ErrorCode.VerificationFailed);
            if (!resp.IsSuccess)
                return OperationResult<VerifiedOrderGrant>.PendingRecovery(ErrorCode.NetworkUnavailable);
            return ParseOrderGrant(resp.Body);
        }

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
            => GetLatestBucketAsync(storageScopeId, SaveBucket.HotProgress, ct);

        public async UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, SaveBucket bucket, CancellationToken ct)
        {
            var path = bucket == SaveBucket.HotProgress ? "/v1/save" : "/v1/save?bucket=" + Uri.EscapeDataString(bucket.ToString());
            var resp = await GetAuthenticatedAsync(storageScopeId, path, allowRetry: true, ct: ct);
            if (!resp.IsSuccess) return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);
            var ver = ExtractLong(resp.Body, "version");
            var payload = ExtractStr(resp.Body, "payloadBase64") ?? string.Empty;
            return OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(ver, payload));
        }

        public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
            => PutBucketCasAsync(storageScopeId, SaveBucket.HotProgress, expectedVersion, payloadBase64, null, ct);

        public async UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(
            string storageScopeId, SaveBucket bucket, long expectedVersion, string payloadBase64, string serverAuthorityToken, CancellationToken ct)
        {
            var body = $"{{\"bucket\":\"{Esc(bucket.ToString())}\",\"expectedVersion\":{expectedVersion},\"payloadBase64\":\"{Esc(payloadBase64)}\"}}";
            Dictionary<string, string> extra = null;
            if (!string.IsNullOrWhiteSpace(serverAuthorityToken))
                extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["X-Server-Authority-Token"] = serverAuthorityToken };

            var resp = await PostAuthenticatedAsync(storageScopeId, "/v1/save", body, allowRetry: false, ct: ct, extraHeaders: extra);

            if (resp.StatusCode == 409)
            {
                var remVer = ExtractLong(resp.Body, "version");
                var remPay = ExtractStr(resp.Body, "payloadBase64") ?? string.Empty;
                return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, remVer, new CloudSaveDocument(remVer, remPay)));
            }
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.PolicySuppressed);
            if (!resp.IsSuccess)
                return OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable);

            var newVer = ExtractLong(resp.Body, "version");
            return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, newVer, new CloudSaveDocument(newVer, payloadBase64)));
        }

        public async UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            // Obtain an authenticated guest token proving ownership of fromGuestScopeId before requesting migration!
            var guestTok = await EnsureScopeTokenAsync(fromGuestScopeId, ct);
            var body = string.IsNullOrEmpty(guestTok)
                ? $"{{\"fromGuestScopeId\":\"{Esc(fromGuestScopeId)}\",\"migrationId\":\"{Esc(migrationId)}\"}}"
                : $"{{\"fromGuestScopeId\":\"{Esc(fromGuestScopeId)}\",\"fromGuestToken\":\"{Esc(guestTok)}\",\"migrationId\":\"{Esc(migrationId)}\"}}";
            var resp = await PostAuthenticatedAsync(toAuthScopeId, "/v1/account/migrate-guest", body, allowRetry: true, ct: ct);
            if (resp.StatusCode == 403)
                return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult.Rejected(ErrorCode.VerificationFailed, "guest_migration_rejected");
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

        internal static string ExtractStr(string json, string key)
        {
            var m = Regex.Match(json ?? string.Empty, "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            return m.Success ? UnescapeJsonString(m.Groups[1].Value) : null;
        }

        private static string UnescapeJsonString(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.IndexOf('\\') < 0) return raw;
            var sb = new StringBuilder(raw.Length);
            for (var i = 0; i < raw.Length; i++)
            {
                var c = raw[i];
                if (c != '\\' || i + 1 >= raw.Length) { sb.Append(c); continue; }
                var next = raw[++i];
                switch (next)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 < raw.Length &&
                            ushort.TryParse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(next); break;
                }
            }
            return sb.ToString();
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
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }
    }

    [HcgfProvider(Contract = typeof(IBffPurchaseClient), Id = "hcgf.bff.http", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp | HcgfPlatforms.MiniGame)]
    internal sealed class HttpBffPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<BffRuntimeSettings>();
            registrar.RegisterFactory<HttpBffClient>(r =>
            {
                var http = r.Resolve<IHttpService>();
                r.TryResolve<ITrustedClock>(out var clock);
                return new HttpBffClient(http, cfg.DefaultStoreId, clock);
            });
            registrar.RegisterFactory<IBffPurchaseClient>(r => r.Resolve<HttpBffClient>());
        }
    }

    [HcgfProvider(Contract = typeof(ICloudSaveTransport), Id = "hcgf.cloud.http", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp | HcgfPlatforms.MiniGame)]
    internal sealed class HttpBffCloudProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<BffRuntimeSettings>();
            registrar.RegisterFactory<ICloudSaveTransport>(r =>
            {
                if (r.TryResolve<HttpBffClient>(out var existing)) return existing;
                var http = r.Resolve<IHttpService>();
                r.TryResolve<ITrustedClock>(out var clock);
                return new HttpBffClient(http, cfg.DefaultStoreId, clock);
            });
        }
    }
}
