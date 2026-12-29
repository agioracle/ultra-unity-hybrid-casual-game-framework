using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;

namespace HCGF.Config
{
    /// <summary>
    /// L0 configuration facade combining static table lookup, 5-layer remote config/emergency switches,
    /// and deterministic A/B experiments behind a single cohesive IConfig contract.
    /// </summary>
    public sealed class ConfigFacade : IConfig
    {
        public IConfigService Tables { get; }
        public IRemoteConfigService Remote { get; }
        public IExperimentService Experiments { get; }

        public bool IsLoaded => Tables.IsLoaded;
        public bool IsRemoteFetched => Remote != null && Remote.IsFetched;
        public string ActiveRemoteVersion => Remote != null ? Remote.ActiveVersion : string.Empty;

        public ConfigFacade(
            IConfigService tables,
            IRemoteConfigService remote = null,
            IExperimentService experiments = null)
        {
            Tables = tables ?? throw new ArgumentNullException(nameof(tables));
            Remote = remote;
            Experiments = experiments;
        }

        public TTable Get<TTable>() where TTable : class => Tables.Get<TTable>();
        public UniTask LoadAllAsync(CancellationToken ct = default) => Tables.LoadAllAsync(ct);

        public bool IsEmergencyStopped(string switchKey)
            => Remote != null && Remote.IsEmergencyStopped(switchKey);

        public string GetString(string key, string defaultValue = "")
            => Remote != null ? Remote.GetString(key, defaultValue) : defaultValue;

        public int GetInt(string key, int defaultValue = 0)
            => Remote != null ? Remote.GetInt(key, defaultValue) : defaultValue;

        public float GetFloat(string key, float defaultValue = 0f)
            => Remote != null ? Remote.GetFloat(key, defaultValue) : defaultValue;

        public bool GetBool(string key, bool defaultValue = false)
            => Remote != null ? Remote.GetBool(key, defaultValue) : defaultValue;

        public UniTask<bool> FetchRemoteAsync(CancellationToken ct = default)
            => Remote != null ? Remote.FetchAsync(ct) : UniTask.FromResult(false);

        public string GetVariant(string experimentKey, string defaultVariant = "control")
            => Experiments != null ? Experiments.GetVariant(experimentKey, defaultVariant) : defaultVariant;

        public void RecordExposure(string experimentKey)
            => Experiments?.RecordExposure(experimentKey);
    }
}
