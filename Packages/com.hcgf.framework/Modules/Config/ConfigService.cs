using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;

[assembly: HcgfModuleAssembly]

namespace HCGF.Config
{
    internal interface IValidatedTableEnvelope
    {
        object TableObject { get; }
        Action<Func<Type, object>> ValidateAction { get; }
    }

    public interface IConfigTableLoader
    {
        Type TableType { get; }
        UniTask<object> LoadTableAsync(CancellationToken ct);
    }

    /// <summary>
    /// Reusable runtime JSON table loader bridging exported Assets/Game/Configs/Tables/*.json
    /// (loaded via file I/O, IAssets, or TextAsset delegate) to generated TTable.ParseJson(json).
    /// </summary>
    public sealed class JsonConfigTableLoader<TTable> : IConfigTableLoader where TTable : class
    {
        private readonly Func<CancellationToken, UniTask<string>> _readJsonAsync;
        private readonly Func<string, TTable> _parser;
        private readonly Action<TTable, Func<Type, object>> _validateReferences;

        public Type TableType => typeof(TTable);

        public JsonConfigTableLoader(
            Func<CancellationToken, UniTask<string>> readJsonAsync,
            Func<string, TTable> parser,
            Action<TTable, Func<Type, object>> validateReferences = null)
        {
            _readJsonAsync = readJsonAsync ?? throw new ArgumentNullException(nameof(readJsonAsync));
            _parser = parser ?? throw new ArgumentNullException(nameof(parser));
            _validateReferences = validateReferences;
        }

        public static JsonConfigTableLoader<TTable> FromAssetService<TAsset>(
            IAssets assets,
            string assetAddress,
            Func<TAsset, string> extractJson,
            Func<string, TTable> parser,
            Action<TTable, Func<Type, object>> validateReferences = null) where TAsset : class
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            if (string.IsNullOrWhiteSpace(assetAddress)) throw new ArgumentException("Asset address required.", nameof(assetAddress));
            if (extractJson == null) throw new ArgumentNullException(nameof(extractJson));
            return new JsonConfigTableLoader<TTable>(
                async ct =>
                {
                    using (var lease = await assets.LoadAsync<TAsset>(assetAddress, ct))
                        return lease.Asset != null ? (extractJson(lease.Asset) ?? string.Empty) : string.Empty;
                },
                parser,
                validateReferences);
        }

        public static JsonConfigTableLoader<TTable> FromAssetService(
            IAssets assets,
            string assetAddress,
            Func<string, TTable> parser,
            Action<TTable, Func<Type, object>> validateReferences = null)
            => FromAssetService<string>(assets, assetAddress, s => s, parser, validateReferences);

        public static JsonConfigTableLoader<TTable> FromFile(
            string absoluteFilePath,
            Func<string, TTable> parser,
            Action<TTable, Func<Type, object>> validateReferences = null)
        {
            if (string.IsNullOrWhiteSpace(absoluteFilePath)) throw new ArgumentException("File path required.", nameof(absoluteFilePath));
            return new JsonConfigTableLoader<TTable>(
                ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    return UniTask.FromResult(File.ReadAllText(absoluteFilePath, Encoding.UTF8));
                },
                parser,
                validateReferences);
        }

        public async UniTask<object> LoadTableAsync(CancellationToken ct)
        {
            var json = await _readJsonAsync(ct);
            var table = _parser(json ?? string.Empty);
            if (_validateReferences != null && table != null)
                return new ValidatedTableEnvelope(table, resolver => _validateReferences(table, resolver));
            return table;
        }

        internal sealed class ValidatedTableEnvelope : IValidatedTableEnvelope
        {
            public readonly TTable Table;
            public readonly Action<Func<Type, object>> Validate;
            public object TableObject => Table;
            public Action<Func<Type, object>> ValidateAction => Validate;
            public ValidatedTableEnvelope(TTable table, Action<Func<Type, object>> validate)
            {
                Table = table;
                Validate = validate;
            }
        }
    }

    /// <summary>
    /// Adapter wrapping a generated table's ValidateReferences delegate as IConfigReferenceValidator.
    /// </summary>
    public sealed class DelegateConfigReferenceValidator : IConfigReferenceValidator
    {
        private readonly Action<Func<Type, object>> _validator;
        public DelegateConfigReferenceValidator(Action<Func<Type, object>> validator)
            => _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        public void ValidateReferences(Func<Type, object> resolveTable) => _validator(resolveTable);
    }

    /// <summary>
    /// Atomic table config loader with cross-table reference validation (IConfigReferenceValidator).
    /// All tables load into a staging map first and swap atomically so partial failures never corrupt live state.
    /// </summary>
    public sealed class ConfigService : IConfigService
    {
        private readonly IReadOnlyList<IConfigTableLoader> _loaders;
        private readonly IReadOnlyList<IConfigReferenceValidator> _validators;
        private Dictionary<Type, object> _tables = new Dictionary<Type, object>();

        public bool IsLoaded { get; private set; }

        public ConfigService(
            IEnumerable<IConfigTableLoader> loaders = null,
            IEnumerable<IConfigReferenceValidator> validators = null)
        {
            _loaders = loaders == null ? Array.Empty<IConfigTableLoader>() : new List<IConfigTableLoader>(loaders);
            _validators = validators == null ? Array.Empty<IConfigReferenceValidator>() : new List<IConfigReferenceValidator>(validators);
        }

        public TTable Get<TTable>() where TTable : class
        {
            if (!_tables.TryGetValue(typeof(TTable), out var raw))
                throw new KeyNotFoundException($"Config table '{typeof(TTable).Name}' is not loaded.");
            return (TTable)raw;
        }

        public async UniTask LoadAllAsync(CancellationToken ct = default)
        {
            var staged = new Dictionary<Type, object>(_loaders.Count);
            var envelopeValidators = new List<Action<Func<Type, object>>>();

            for (var i = 0; i < _loaders.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var loader = _loaders[i];
                var table = await loader.LoadTableAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (table == null)
                    throw new InvalidOperationException($"Config loader for '{loader.TableType.Name}' returned null.");

                if (table is IValidatedTableEnvelope envelope)
                {
                    staged[loader.TableType] = envelope.TableObject;
                    if (envelope.ValidateAction != null) envelopeValidators.Add(envelope.ValidateAction);
                }
                else
                {
                    staged[loader.TableType] = table;
                }
            }

            object ResolveStaged(Type t)
            {
                if (!staged.TryGetValue(t, out var obj))
                    throw new KeyNotFoundException($"Referenced config table '{t.Name}' not found during cross-table validation.");
                return obj;
            }

            for (var i = 0; i < _validators.Count; i++)
                _validators[i].ValidateReferences(ResolveStaged);

            for (var i = 0; i < envelopeValidators.Count; i++)
                envelopeValidators[i](ResolveStaged);

            foreach (var kv in staged)
            {
                if (kv.Value is IConfigReferenceValidator selfValidator)
                    selfValidator.ValidateReferences(ResolveStaged);
            }

            ct.ThrowIfCancellationRequested();
            _tables = staged;
            IsLoaded = true;
        }
    }

    [HcgfModule(Id = "hcgf.config", DisplayName = "HCGF Config & Localization", Order = 30, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfModuleSave(ExperimentSaveModel.Key, 1)]
    [HcgfProvidesCapability(typeof(IConfig))]
    [HcgfProvidesCapability(typeof(IConfigService))]
    [HcgfProvidesCapability(typeof(ILocalization))]
    [HcgfProvidesCapability(typeof(IRemoteConfigService))]
    [HcgfProvidesCapability(typeof(IExperimentService))]
    internal sealed class ConfigModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<ExperimentSaveModel, ISaveableModel>();
            registrar.RegisterFactory<IConfigService>(r =>
            {
                r.TryResolve<IEnumerable<IConfigTableLoader>>(out var loaders);
                r.TryResolve<IEnumerable<IConfigReferenceValidator>>(out var validators);
                return new ConfigService(loaders, validators);
            });
            registrar.RegisterFactory<ILocalization>(r =>
            {
                r.TryResolve<IEventBus>(out var bus);
                return new LocalizationService(bus);
            });
            registrar.RegisterFactory<FiveLayerRemoteConfigService>(r =>
            {
                var expStore = r.Resolve<ExperimentSaveModel>();
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                r.TryResolve<IAnalytics>(out var analytics);
                Action<string, string, string> onExposure = analytics == null
                    ? (Action<string, string, string>)null
                    : (expKey, variant, policyVer) => analytics.Track(
                        "experiment_exposure",
                        new AnalyticsProperty("experiment_key", expKey),
                        new AnalyticsProperty("variant", variant),
                        new AnalyticsProperty("policy_version", policyVer));
                r.TryResolve<IRemoteConfigSource>(out var source);
                return new FiveLayerRemoteConfigService(
                    remoteFetcher: source == null ? null : source.LoadAsync,
                    onExposure: onExposure,
                    experimentStore: expStore,
                    save: save,
                    faults: faults);
            });
            registrar.RegisterFactory<IRemoteConfigService>(r => r.Resolve<FiveLayerRemoteConfigService>());
            registrar.RegisterFactory<IExperimentService>(r => r.Resolve<FiveLayerRemoteConfigService>());
            registrar.RegisterFactory<IConfig>(r => new ConfigFacade(
                r.Resolve<IConfigService>(),
                r.Resolve<IRemoteConfigService>(),
                r.Resolve<IExperimentService>()));
        }
    }
}
