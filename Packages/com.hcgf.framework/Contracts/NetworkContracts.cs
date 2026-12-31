using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Network
{
    public enum NetworkReachabilityKind : byte
    {
        Unknown = 0,
        Offline = 1,
        Cellular = 2,
        Wifi = 3
    }

    /// <summary>
    /// Lightweight runtime device network reachability contract (pure C#).
    /// Powers production offline gating for AdPolicyPipeline, AnalyticsPipelineService, and CloudSave
    /// without coupling pure assemblies to UnityEngine.Application.internetReachability.
    /// </summary>
    public interface INetworkStatus
    {
        bool IsOnline { get; }
        NetworkReachabilityKind Reachability { get; }
        event Action<bool> OnlineChanged;
    }

    public readonly struct HttpResponse
    {
        public int StatusCode { get; }
        public string Body { get; }
        public string Error { get; }
        public bool IsSuccess => StatusCode >= 200 && StatusCode < 300 && string.IsNullOrEmpty(Error);

        public HttpResponse(int statusCode, string body, string error = null)
        {
            StatusCode = statusCode;
            Body = body ?? string.Empty;
            Error = error ?? string.Empty;
        }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IHttpService
    {
        void SetDefaultHeader(string name, string value);
        void RemoveDefaultHeader(string name);
        UniTask<HttpResponse> GetAsync(string urlOrPath, bool allowRetry = true, CancellationToken ct = default);
        UniTask<HttpResponse> PostJsonAsync(string urlOrPath, string jsonBody, IReadOnlyDictionary<string, string> headers = null, bool allowRetry = false, CancellationToken ct = default);
    }

    /// <summary>
    /// Optional additive extension allowing per-request headers on GET requests (prevents shared Authorization header races).
    /// </summary>
    public interface IPerRequestHeaderHttpService : IHttpService
    {
        UniTask<HttpResponse> GetAsync(string urlOrPath, IReadOnlyDictionary<string, string> headers, bool allowRetry = true, CancellationToken ct = default);
    }

    /// <summary>
    /// Authenticated per-scope BFF HTTP session transport (Bearer token cache + 401 refresh + server clock anchor).
    /// Consumed by CloudSave transports and Monetization IAP verification gateways without cross-domain coupling.
    /// </summary>
    [HcgfCapability(ProviderCardinality.Single)]
    public interface IBffHttpClient
    {
        UniTask<OperationResult> AuthenticateScopeAsync(string scopeId, string credential = null, CancellationToken ct = default);
        UniTask<string> EnsureScopeTokenAsync(string scopeId, CancellationToken ct = default);
        UniTask<long?> FetchServerTimeUtcMsAsync(CancellationToken ct = default);
        UniTask<HttpResponse> GetAuthenticatedAsync(string scopeId, string path, bool allowRetry = true, CancellationToken ct = default);
        UniTask<HttpResponse> PostAuthenticatedAsync(
            string scopeId,
            string path,
            string jsonBody,
            bool allowRetry = false,
            IReadOnlyDictionary<string, string> extraHeaders = null,
            CancellationToken ct = default);
    }
}
