using System;
using System.Collections.Generic;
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

    public interface ILocalization
    {
        string CurrentLanguage { get; }
        void SetLanguage(string languageCode);
        string Get(string key);
        string Format(string key, params object[] args);
    }

    /// <summary>Optional game-owned transport. Return a full validated payload or throw on failure.</summary>
    public interface IRemoteConfigSource
    {
        UniTask<(string Version, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, bool> Switches)>
            LoadAsync(CancellationToken ct);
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

    /// <summary>
    /// L0 business-facing configuration facade unifying static tables, remote config/emergency switches,
    /// and deterministic A/B experiments while keeping localization strictly separate (ILocalization).
    /// </summary>
    public interface IConfig
    {
        bool IsLoaded { get; }
        bool IsRemoteFetched { get; }
        string ActiveRemoteVersion { get; }
        TTable Get<TTable>() where TTable : class;
        UniTask LoadAllAsync(CancellationToken ct = default);
        bool IsEmergencyStopped(string switchKey);
        string GetString(string key, string defaultValue = "");
        int GetInt(string key, int defaultValue = 0);
        float GetFloat(string key, float defaultValue = 0f);
        bool GetBool(string key, bool defaultValue = false);
        UniTask<bool> FetchRemoteAsync(CancellationToken ct = default);
        string GetVariant(string experimentKey, string defaultVariant = "control");
        void RecordExposure(string experimentKey);
        IConfigService Tables { get; }
        IRemoteConfigService Remote { get; }
        IExperimentService Experiments { get; }
    }
}
