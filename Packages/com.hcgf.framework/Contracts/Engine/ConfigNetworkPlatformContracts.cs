using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Config
{
    public interface IConfigReferenceValidator
    {
        void ValidateReferences(Func<Type, object> resolveTable);
    }

    public interface IConfigService
    {
        bool IsLoaded { get; }
        TTable Get<TTable>() where TTable : class;
        UniTask LoadAllAsync(CancellationToken ct = default);
    }

    public interface ILocalizationService
    {
        string CurrentLanguage { get; }
        void SetLanguage(string languageCode);
        string Get(string key);
        string Format(string key, params object[] args);
    }

    public interface IRemoteConfigService
    {
        bool IsFetched { get; }
        string ActiveVersion { get; }
        bool IsEmergencyStopped(string switchKey);
        string GetString(string key, string defaultValue = "");
        int GetInt(string key, int defaultValue = 0);
        float GetFloat(string key, float defaultValue = 0f);
        bool GetBool(string key, bool defaultValue = false);
        UniTask<bool> FetchAsync(CancellationToken ct = default);
    }

    public interface IExperimentService
    {
        string GetVariant(string experimentKey, string defaultVariant = "control");
        void RecordExposure(string experimentKey);
    }
}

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
}

namespace HCGF.Contracts.Platform
{
    public enum PlatformKind : byte
    {
        Editor = 0,
        Android = 1,
        Ios = 2,
        WeChatMiniGame = 3,
        DouyinMiniGame = 4,
        WebGl = 5,
        Standalone = 6
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IPlatformService
    {
        PlatformKind Kind { get; }
        bool IsMiniGame { get; }
        SafeAreaRect GetSafeArea();
        UniTask InitializeAsync(CancellationToken ct = default);
        UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default);
        UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default);
        void TriggerGC();
        void SetTargetFrameRate(int fps);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IHapticsService
    {
        bool Enabled { get; set; }
        void Play(HapticIntensity intensity);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IGameRecorderService
    {
        bool IsSupported { get; }
        bool IsRecording { get; }
        void StartRecording();
        void StopRecording();
        UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface ISidebarService
    {
        bool IsSupported { get; }
        UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default);
        UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default);
    }
}
