using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Time;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;

namespace HCGF.Online.Bff
{
    /// <summary>
    /// Focused authenticated BFF HTTP session client implementing IBffHttpClient:
    /// - Exchanges scope credentials for Bearer tokens via POST /v1/auth/session
    /// - Caches tokens per storageScopeId and transmits per-request Authorization headers (zero shared-header race)
    /// - Coalesces concurrent per-scope authentication / 401 refresh requests (prevents auth stampede)
    /// - Syncs server time anchor via GET /v1/time into IServerTimeSyncSink
    /// </summary>
    public sealed class BffSessionClient : IBffHttpClient
    {
        private readonly IHttpService _http;
        private readonly IServerTimeSyncSink _timeSyncSink;
        private readonly Func<string, CancellationToken, UniTask<string>> _credentialProvider;
        private readonly Dictionary<string, string> _tokensByScope = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, UniTaskCompletionSource<OperationResult>> _inFlightAuth =
            new Dictionary<string, UniTaskCompletionSource<OperationResult>>(StringComparer.Ordinal);

        public BffSessionClient(
            IHttpService http,
            IServerTimeSyncSink timeSyncSink = null,
            Func<string, CancellationToken, UniTask<string>> credentialProvider = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _timeSyncSink = timeSyncSink;
            _credentialProvider = credentialProvider;
        }

        public async UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, string credential = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(scopeId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            // Coalesce concurrent auth / 401 refreshes for the same scopeId
            if (string.IsNullOrEmpty(credential) && _inFlightAuth.TryGetValue(scopeId, out var existingTcs))
                return await existingTcs.Task;

            var tcs = new UniTaskCompletionSource<OperationResult>();
            var registeredInFlight = string.IsNullOrEmpty(credential);
            if (registeredInFlight)
                _inFlightAuth[scopeId] = tcs;

            try
            {
                var cred = credential;
                if (string.IsNullOrEmpty(cred) && _credentialProvider != null)
                    cred = await _credentialProvider(scopeId, ct);

                var body = string.IsNullOrEmpty(cred)
                    ? $"{{\"scopeId\":\"{MiniJsonReader.EscapeString(scopeId)}\"}}"
                    : $"{{\"scopeId\":\"{MiniJsonReader.EscapeString(scopeId)}\",\"credential\":\"{MiniJsonReader.EscapeString(cred)}\"}}";
                var resp = await _http.PostJsonAsync("/v1/auth/session", body, allowRetry: true, ct: ct);
                OperationResult result;
                if (!resp.IsSuccess)
                {
                    result = OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                }
                else
                {
                    var tok = MiniJsonReader.ParseObject(resp.Body).GetString("token");
                    if (string.IsNullOrEmpty(tok))
                    {
                        result = OperationResult.Rejected(ErrorCode.VerificationFailed);
                    }
                    else
                    {
                        _tokensByScope[scopeId] = tok;
                        result = OperationResult.Completed(tok);
                    }
                }

                tcs.TrySetResult(result);
                return result;
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
                throw;
            }
            finally
            {
                if (registeredInFlight && _inFlightAuth.TryGetValue(scopeId, out var cur) && ReferenceEquals(cur, tcs))
                    _inFlightAuth.Remove(scopeId);
            }
        }

        public async UniTask<string> EnsureScopeTokenAsync(string scopeId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(scopeId)) return null;
            if (_tokensByScope.TryGetValue(scopeId, out var cached) && !string.IsNullOrEmpty(cached))
                return cached;
            var res = await AuthenticateScopeAsync(scopeId, null, ct);
            return res.Succeeded && _tokensByScope.TryGetValue(scopeId, out var fresh) ? fresh : null;
        }

        public async UniTask<long?> FetchServerTimeUtcMsAsync(CancellationToken ct = default)
        {
            var resp = await _http.GetAsync("/v1/time", allowRetry: true, ct: ct);
            if (!resp.IsSuccess) return null;
            var ms = MiniJsonReader.ParseObject(resp.Body).GetInt64("serverUtcMs");
            if (ms <= 0) return null;
            _timeSyncSink?.ApplyServerAnchor(ms);
            return ms;
        }

        public async UniTask<HttpResponse> GetAuthenticatedAsync(string scopeId, string path, bool allowRetry = true, CancellationToken ct = default)
        {
            var tok = await EnsureScopeTokenAsync(scopeId, ct);
            if (string.IsNullOrEmpty(tok))
                return new HttpResponse(0, string.Empty, "auth_unavailable");

            var resp = await SendAuthenticatedGetAsync(path, tok, allowRetry, ct);
            if (resp.StatusCode == 401)
            {
                tok = await RefreshTokenIfStaleAsync(scopeId, tok, ct);
                if (!string.IsNullOrEmpty(tok))
                    resp = await SendAuthenticatedGetAsync(path, tok, allowRetry, ct);
            }
            return resp;
        }

        public async UniTask<HttpResponse> PostAuthenticatedAsync(
            string scopeId,
            string path,
            string jsonBody,
            bool allowRetry = false,
            IReadOnlyDictionary<string, string> extraHeaders = null,
            CancellationToken ct = default)
        {
            var tok = await EnsureScopeTokenAsync(scopeId, ct);
            if (string.IsNullOrEmpty(tok))
                return new HttpResponse(0, string.Empty, "auth_unavailable");

            var resp = await _http.PostJsonAsync(path, jsonBody, BuildAuthHeaders(tok, extraHeaders), allowRetry: allowRetry, ct: ct);
            if (resp.StatusCode == 401)
            {
                tok = await RefreshTokenIfStaleAsync(scopeId, tok, ct);
                if (!string.IsNullOrEmpty(tok))
                    resp = await _http.PostJsonAsync(path, jsonBody, BuildAuthHeaders(tok, extraHeaders), allowRetry: allowRetry, ct: ct);
            }
            return resp;
        }

        private async UniTask<string> RefreshTokenIfStaleAsync(string scopeId, string rejectedToken, CancellationToken ct)
        {
            // Only invalidate if another concurrent caller hasn't already refreshed to a newer token
            if (_tokensByScope.TryGetValue(scopeId, out var current) && string.Equals(current, rejectedToken, StringComparison.Ordinal))
                _tokensByScope.Remove(scopeId);
            return await EnsureScopeTokenAsync(scopeId, ct);
        }

        private UniTask<HttpResponse> SendAuthenticatedGetAsync(string path, string token, bool allowRetry, CancellationToken ct)
        {
            if (_http is IPerRequestHeaderHttpService ext)
                return ext.GetAsync(path, BuildAuthHeaders(token), allowRetry, ct);
            _http.SetDefaultHeader("Authorization", "Bearer " + token);
            try { return _http.GetAsync(path, allowRetry, ct); }
            finally { _http.RemoveDefaultHeader("Authorization"); }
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
    }

    [HcgfProvider(Contract = typeof(IBffHttpClient), Id = "hcgf.online.bff.http", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp | HcgfPlatforms.MiniGame)]
    [HcgfRequiresCapability(typeof(IHttpService))]
    internal sealed class BffSessionProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<IBffHttpClient>(r =>
            {
                var http = r.Resolve<IHttpService>();
                r.TryResolve<ITrustedClock>(out var clock);
                return new BffSessionClient(http, clock);
            });
        }
    }
}
