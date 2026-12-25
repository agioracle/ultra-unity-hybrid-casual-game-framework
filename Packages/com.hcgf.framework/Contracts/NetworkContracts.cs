using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Contracts.Network
{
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
}
