using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;

[assembly: HcgfProviderAssembly]

namespace HCGF.Network
{
    public readonly struct HttpTransportRequest
    {
        public string Method { get; }
        public string Url { get; }
        public string JsonBody { get; }
        public IReadOnlyDictionary<string, string> Headers { get; }
        public int TimeoutSeconds { get; }
        public int RedirectLimit { get; }

        public HttpTransportRequest(string method, string url, string jsonBody, IReadOnlyDictionary<string, string> headers, int timeoutSeconds, int redirectLimit)
        {
            Method = method;
            Url = url;
            JsonBody = jsonBody;
            Headers = headers;
            TimeoutSeconds = timeoutSeconds;
            RedirectLimit = redirectLimit;
        }
    }

    public interface IHttpTransport
    {
        UniTask<HttpResponse> SendAsync(HttpTransportRequest request, CancellationToken ct);
    }

    /// <summary>
    /// Security guard enforcing WebGL/MiniGame-safe HTTP hygiene:
    /// - Rejects CR/LF header injection
    /// - Protects sensitive credential headers (Authorization / Cookie / X-Api-Key) to same-origin HTTPS (or localhost dev)
    /// - Snapshots headers synchronously before first await to prevent cross-account credential race
    /// - Forces redirectLimit = 0 so 30x redirects cannot leak Authorization headers to third-party origins
    /// </summary>
    public static class HttpSecurityPolicy
    {
        private static readonly HashSet<string> SensitiveHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Authorization", "Cookie", "X-Api-Key", "X-Auth-Token", "X-Server-Authority-Token"
        };

        public static void ValidateHeader(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("HTTP header name cannot be blank.", nameof(name));
            if (ContainsCrLf(name) || ContainsCrLf(value))
                throw new ArgumentException($"HTTP header '{name}' contains illegal CR/LF characters.");
        }

        public static string ResolveUrl(Uri baseOrigin, string urlOrPath)
            => ResolveUrlOrNull(baseOrigin, urlOrPath) ??
                throw new InvalidOperationException("Relative URL requires a configured baseOrigin.");

        internal static string ResolveUrlOrNull(Uri baseOrigin, string urlOrPath)
        {
            if (string.IsNullOrWhiteSpace(urlOrPath))
                throw new ArgumentException("URL or path cannot be empty.", nameof(urlOrPath));
            if ((urlOrPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                 urlOrPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) &&
                Uri.TryCreate(urlOrPath, UriKind.Absolute, out var abs))
            {
                return abs.AbsoluteUri;
            }
            return baseOrigin == null ? null : new Uri(baseOrigin, urlOrPath).AbsoluteUri;
        }

        public static Dictionary<string, string> BuildSafeHeaderSnapshot(
            Uri baseOrigin,
            string targetUrl,
            IReadOnlyDictionary<string, string> defaultHeaders,
            IReadOnlyDictionary<string, string> perRequestHeaders,
            bool allowHttpLocalhost = true)
        {
            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var targetUri = new Uri(targetUrl, UriKind.Absolute);
            var explicitTrusted = IsCredentialSafeTarget(baseOrigin, targetUri, allowHttpLocalhost);
            // Default credential headers require a pinned baseOrigin so they never leak to arbitrary third-party hosts!
            var defaultCredentialTrusted = baseOrigin != null && explicitTrusted;

            if (defaultHeaders != null)
            {
                foreach (var kv in defaultHeaders)
                {
                    if (SensitiveHeaders.Contains(kv.Key) && !defaultCredentialTrusted)
                        continue;
                    merged[kv.Key] = kv.Value;
                }
            }

            if (perRequestHeaders != null)
            {
                foreach (var kv in perRequestHeaders)
                {
                    ValidateHeader(kv.Key, kv.Value);
                    if (SensitiveHeaders.Contains(kv.Key) && !explicitTrusted)
                        throw new InvalidOperationException($"Refusing to transmit sensitive header '{kv.Key}' to untrusted origin '{targetUri.GetLeftPart(UriPartial.Authority)}'.");
                    merged[kv.Key] = kv.Value;
                }
            }

            return merged;
        }

        public static bool IsCredentialSafeTarget(Uri baseOrigin, Uri targetUri, bool allowHttpLocalhost)
        {
            if (targetUri == null) return false;
            var isHttps = string.Equals(targetUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            var isLocalDev = allowHttpLocalhost &&
                             string.Equals(targetUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                             (string.Equals(targetUri.Host, "localhost", StringComparison.OrdinalIgnoreCase) || targetUri.Host == "127.0.0.1");
            if (!isHttps && !isLocalDev) return false;
            if (baseOrigin == null) return true;
            return string.Equals(baseOrigin.Scheme, targetUri.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(baseOrigin.Host, targetUri.Host, StringComparison.OrdinalIgnoreCase)
                && baseOrigin.Port == targetUri.Port;
        }

        private static bool ContainsCrLf(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (var i = 0; i < s.Length; i++)
                if (s[i] == '\r' || s[i] == '\n') return true;
            return false;
        }
    }

    public sealed class UnityHttpService : IPerRequestHeaderHttpService
    {
        private readonly Uri _baseOrigin;
        private readonly IHttpTransport _transport;
        private readonly int _timeoutSeconds;
        private readonly int _maxGetRetries;
        private readonly Func<int, CancellationToken, UniTask> _backoffDelay;
        private readonly ISimulationFaultSource _faultSource;
        private readonly Dictionary<string, string> _defaultHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public UnityHttpService(
            string baseOriginUrl = null,
            IHttpTransport transport = null,
            int timeoutSeconds = 15,
            int maxGetRetries = 2,
            Func<int, CancellationToken, UniTask> backoffDelay = null,
            ISimulationFaultSource faultSource = null)
        {
            _baseOrigin = string.IsNullOrWhiteSpace(baseOriginUrl) ? null : new Uri(baseOriginUrl, UriKind.Absolute);
            _transport = transport ?? new UnityWebRequestTransport();
            _timeoutSeconds = Math.Max(1, timeoutSeconds);
            _maxGetRetries = Math.Max(0, maxGetRetries);
            _backoffDelay = backoffDelay;
            _faultSource = faultSource;
        }

        public void SetDefaultHeader(string name, string value)
        {
            HttpSecurityPolicy.ValidateHeader(name, value);
            _defaultHeaders[name] = value ?? string.Empty;
        }

        public void RemoveDefaultHeader(string name)
        {
            if (!string.IsNullOrEmpty(name))
                _defaultHeaders.Remove(name);
        }

        public UniTask<HttpResponse> GetAsync(string urlOrPath, bool allowRetry = true, CancellationToken ct = default)
            => SendInternalAsync("GET", urlOrPath, null, null, allowRetry ? _maxGetRetries : 0, ct);

        public UniTask<HttpResponse> GetAsync(string urlOrPath, IReadOnlyDictionary<string, string> headers, bool allowRetry = true, CancellationToken ct = default)
            => SendInternalAsync("GET", urlOrPath, null, headers, allowRetry ? _maxGetRetries : 0, ct);

        public UniTask<HttpResponse> PostJsonAsync(
            string urlOrPath,
            string jsonBody,
            IReadOnlyDictionary<string, string> headers = null,
            bool allowRetry = false,
            CancellationToken ct = default)
            => SendInternalAsync("POST", urlOrPath, jsonBody ?? "{}", headers, allowRetry ? _maxGetRetries : 0, ct);

        private async UniTask<HttpResponse> SendInternalAsync(
            string method,
            string urlOrPath,
            string jsonBody,
            IReadOnlyDictionary<string, string> headers,
            int maxRetries,
            CancellationToken ct)
        {
            // Snapshot URL and sanitized headers BEFORE first await (prevents cross-account token bleed)
            ct.ThrowIfCancellationRequested();
            var url = HttpSecurityPolicy.ResolveUrlOrNull(_baseOrigin, urlOrPath);
            // Offline installations may have no service endpoint. Never transport or retry an unresolved path.
            if (url == null)
                return new HttpResponse(0, string.Empty, "base_origin_missing");
            var headerSnapshot = HttpSecurityPolicy.BuildSafeHeaderSnapshot(_baseOrigin, url, _defaultHeaders, headers);

            // Live Dev Simulation Fault Injection (zero-cost no-op when inactive / Release)
            if (_faultSource != null && _faultSource.IsActive)
            {
                var snap = _faultSource.Current;
                if (snap.ArtificialLatencyMs > 0)
                    await UniTask.Delay(TimeSpan.FromMilliseconds(snap.ArtificialLatencyMs), ignoreTimeScale: true, cancellationToken: ct);
                if (snap.SimulateOffline)
                    return new HttpResponse(0, string.Empty, "simulated_offline");
                if (snap.SimulateNetworkTimeout)
                    return new HttpResponse(408, string.Empty, "simulated_timeout");
                if (snap.ForceBff503)
                    return new HttpResponse(503, "{\"error\":\"simulated_503\"}", "simulated_503");
            }

            var attempt = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var req = new HttpTransportRequest(method, url, jsonBody, headerSnapshot, _timeoutSeconds, redirectLimit: 0);
                var resp = await _transport.SendAsync(req, ct);

                var transient = !resp.IsSuccess && (resp.StatusCode == 0 || resp.StatusCode == 408 || resp.StatusCode == 429 || resp.StatusCode >= 500);
                if (!transient || attempt >= maxRetries)
                    return resp;

                attempt++;
                if (_backoffDelay != null)
                    await _backoffDelay(attempt, ct);
                else
                    await UniTask.Delay(TimeSpan.FromMilliseconds(200 * (1 << (attempt - 1))), ignoreTimeScale: true, cancellationToken: ct);
            }
        }

        private sealed class UnityWebRequestTransport : IHttpTransport
        {
            public async UniTask<HttpResponse> SendAsync(HttpTransportRequest req, CancellationToken ct)
            {
#if UNITY_5_3_OR_NEWER
                using (var uwr = new UnityEngine.Networking.UnityWebRequest(req.Url, req.Method))
                {
                    uwr.timeout = req.TimeoutSeconds;
                    uwr.redirectLimit = req.RedirectLimit;
                    uwr.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
                    if (req.JsonBody != null)
                    {
                        var bytes = System.Text.Encoding.UTF8.GetBytes(req.JsonBody);
                        uwr.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(bytes);
                        uwr.SetRequestHeader("Content-Type", "application/json");
                    }
                    if (req.Headers != null)
                    {
                        foreach (var kv in req.Headers)
                            uwr.SetRequestHeader(kv.Key, kv.Value);
                    }
                    // Some mini game bridges ignore UnityWebRequest.timeout. Bound each attempt
                    // independently of timeScale, including a completion first seen after the deadline.
                    var deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + req.TimeoutSeconds;
                    var op = uwr.SendWebRequest();
                    while (true)
                    {
                        if (ct.IsCancellationRequested)
                        {
                            uwr.Abort();
                            ct.ThrowIfCancellationRequested();
                        }
                        if (UnityEngine.Time.realtimeSinceStartupAsDouble >= deadline)
                        {
                            if (!op.isDone) uwr.Abort();
                            return new HttpResponse(0, string.Empty, "transport_timeout");
                        }
                        if (op.isDone) break;
                        await UniTask.Yield();
                    }
                    var code = (int)uwr.responseCode;
                    var body = uwr.downloadHandler?.text ?? string.Empty;
                    var err = uwr.result == UnityEngine.Networking.UnityWebRequest.Result.Success ? string.Empty : (uwr.error ?? "http_error");
                    return new HttpResponse(code, body, err);
                }
#else
                await UniTask.CompletedTask;
                return new HttpResponse(0, string.Empty, "no_unity_transport_in_pure_dotnet");
#endif
            }
        }
    }

    [HcgfProvider(Contract = typeof(IHttpService), Id = "hcgf.network.unity", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class UnityHttpProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<NetworkRuntimeSettings>();
            registrar.RegisterInstance(settings);
            registrar.RegisterFactory<IHttpService>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new UnityHttpService(
                    baseOriginUrl: settings.BaseOriginUrl,
                    timeoutSeconds: settings.TimeoutSeconds,
                    maxGetRetries: settings.MaxGetRetries,
                    faultSource: faults);
            });
        }
    }
}
