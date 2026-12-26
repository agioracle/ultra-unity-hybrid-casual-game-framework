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
        private readonly object _timeGate = new object();
        private long _timeRequest;
        private long _lastAppliedRequest;
        private readonly Func<string, CancellationToken, UniTask<string>> _credentialProvider;
        // Transport completions can resume concurrently outside Unity's main-thread context.
        private readonly object _authGate = new object();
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

        public UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, string credential = null, CancellationToken ct = default)
            => AuthenticateAsync(scopeId, credential, false, null, ct);

        private async UniTask<OperationResult> AuthenticateAsync(string scopeId, string credential, bool useCache,
            string rejectedToken, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(scopeId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            // Invalidation, cache lookup and reservation must form one atomic decision.
            // Never hold the lock while calling a credential provider, HTTP or a continuation.
            UniTaskCompletionSource<OperationResult> tcs = null;
            UniTaskCompletionSource<OperationResult> pending = null;
            if (string.IsNullOrEmpty(credential))
            {
                lock (_authGate)
                {
                    if (useCache && _tokensByScope.TryGetValue(scopeId, out var cached))
                    {
                        if (!string.Equals(cached, rejectedToken, StringComparison.Ordinal))
                            return OperationResult.Completed(cached);
                        _tokensByScope.Remove(scopeId);
                    }
                    if (!_inFlightAuth.TryGetValue(scopeId, out pending))
                        _inFlightAuth[scopeId] = tcs = new UniTaskCompletionSource<OperationResult>();
                }
                if (pending != null)
                {
                    var shared = await pending.Task;
                    ct.ThrowIfCancellationRequested();
                    return shared;
                }
            }

            try
            {
                var cred = credential;
                if (string.IsNullOrEmpty(cred) && _credentialProvider != null)
                    cred = await _credentialProvider(scopeId, ct);

                ct.ThrowIfCancellationRequested();
                var body = string.IsNullOrEmpty(cred)
                    ? $"{{\"scopeId\":\"{MiniJsonReader.EscapeString(scopeId)}\"}}"
                    : $"{{\"scopeId\":\"{MiniJsonReader.EscapeString(scopeId)}\",\"credential\":\"{MiniJsonReader.EscapeString(cred)}\"}}";
                var resp = await _http.PostJsonAsync("/v1/auth/session", body, allowRetry: true, ct: ct);
                ct.ThrowIfCancellationRequested();
                OperationResult result;
                if (!resp.IsSuccess)
                {
                    result = OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                }
                else
                {
                    // A verified platform identity may differ from the current local player.
                    // Never bind that session to the requested player's cache or retry their write.
                    var session = MiniJsonReader.ParseObject(resp.Body);
                    if (!session.TryGetString("scopeId", out var owner) ||
                        !string.Equals(scopeId, owner, StringComparison.Ordinal) ||
                        !session.TryGetString("token", out var tok) || string.IsNullOrWhiteSpace(tok))
                    {
                        result = OperationResult.Rejected(ErrorCode.VerificationFailed);
                    }
                    else
                    {
                        lock (_authGate)
                        {
                            ct.ThrowIfCancellationRequested();
                            _tokensByScope[scopeId] = tok;
                        }
                        result = OperationResult.Completed(tok);
                    }
                }

                ReleaseReservation(scopeId, tcs);
                tcs?.TrySetResult(result);
                return result;
            }
            catch (Exception ex)
            {
                ReleaseReservation(scopeId, tcs);
                tcs?.TrySetException(ex);
                throw;
            }
        }

        private void ReleaseReservation(string scopeId, UniTaskCompletionSource<OperationResult> tcs)
        {
            if (tcs == null) return;
            lock (_authGate)
            {
                if (_inFlightAuth.TryGetValue(scopeId, out var current) && ReferenceEquals(current, tcs))
                    _inFlightAuth.Remove(scopeId);
            }
        }

        public UniTask<string> EnsureScopeTokenAsync(string scopeId, CancellationToken ct = default)
            => RefreshTokenIfStaleAsync(scopeId, null, ct);

        public async UniTask<long?> FetchServerTimeUtcMsAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var request = Interlocked.Increment(ref _timeRequest);
            var resp = await _http.GetAsync("/v1/time", allowRetry: true, ct: ct);
            ct.ThrowIfCancellationRequested();
            if (!resp.IsSuccess) return null;
            var ms = MiniJsonReader.ParseObject(resp.Body).GetInt64("serverUtcMs");
            if (ms <= 0) return null;
            if (_timeSyncSink == null) return ms;
            // Network completions may arrive out of order. A failed refresh does not
            // supersede a still useful result from an earlier request.
            lock (_timeGate)
            {
                ct.ThrowIfCancellationRequested();
                if (request <= _lastAppliedRequest) return null;
                _lastAppliedRequest = request;
                _timeSyncSink.ApplyServerAnchor(ms);
                return ms;
            }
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
            ct.ThrowIfCancellationRequested();
            // Bind caller metadata before authentication can suspend. A retry changes only the bearer.
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (extraHeaders != null)
            {
                foreach (var pair in extraHeaders)
                {
                    if (string.Equals(pair.Key.Trim(), "Authorization", StringComparison.OrdinalIgnoreCase))
                        return new HttpResponse(0, string.Empty, "reserved_authorization_header");
                    headers[pair.Key] = pair.Value;
                }
            }
            var tok = await EnsureScopeTokenAsync(scopeId, ct);
            if (string.IsNullOrEmpty(tok))
                return new HttpResponse(0, string.Empty, "auth_unavailable");

            headers["Authorization"] = "Bearer " + tok;
            var resp = await _http.PostJsonAsync(path, jsonBody, headers, allowRetry: allowRetry, ct: ct);
            // A rejected secondary proof cannot be repaired by rotating the bearer.
            if (resp.StatusCode == 401 && !(path == "/v1/account/migrate-guest" &&
                MiniJsonReader.ParseObject(resp.Body).GetString("error") == "guest_session_proof_required"))
            {
                tok = await RefreshTokenIfStaleAsync(scopeId, tok, ct);
                if (!string.IsNullOrEmpty(tok))
                {
                    var retry = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase)
                    {
                        ["Authorization"] = "Bearer " + tok
                    };
                    resp = await _http.PostJsonAsync(path, jsonBody, retry, allowRetry: allowRetry, ct: ct);
                }
            }
            return resp;
        }

        private async UniTask<string> RefreshTokenIfStaleAsync(string scopeId, string rejectedToken, CancellationToken ct)
        {
            var result = await AuthenticateAsync(scopeId, null, true, rejectedToken, ct);
            return result.Succeeded ? result.Receipt : null;
        }

        private UniTask<HttpResponse> SendAuthenticatedGetAsync(string path, string token, bool allowRetry, CancellationToken ct)
        {
            if (_http is IPerRequestHeaderHttpService ext)
                return ext.GetAsync(path, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Authorization"] = "Bearer " + token }, allowRetry, ct);
            _http.SetDefaultHeader("Authorization", "Bearer " + token);
            try { return _http.GetAsync(path, allowRetry, ct); }
            finally { _http.RemoveDefaultHeader("Authorization"); }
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
