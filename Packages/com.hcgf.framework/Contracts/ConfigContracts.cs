using System;
using System.Threading;
using Cysharp.Threading.Tasks;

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
