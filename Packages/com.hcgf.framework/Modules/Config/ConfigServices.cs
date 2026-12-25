using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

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
    /// (loaded via file I/O, IAssetService, or TextAsset delegate) to generated TTable.ParseJson(json).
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
    /// Runtime loader for exported Assets/Game/Configs/Localization/{lang}.json string maps.
    /// </summary>
    public static class LocalizationJsonLoader
    {
        public static void LoadJsonInto(LocalizationService service, string languageCode, string jsonText)
        {
            if (service == null || string.IsNullOrWhiteSpace(languageCode)) return;
            service.RegisterLanguageTable(languageCode, ParseFlatStringMap(jsonText));
        }

        public static int LoadDirectoryInto(LocalizationService service, string directoryPath)
        {
            if (service == null || string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
                return 0;
            var loaded = 0;
            var files = Directory.GetFiles(directoryPath, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            for (var i = 0; i < files.Length; i++)
            {
                var lang = Path.GetFileNameWithoutExtension(files[i]);
                LoadJsonInto(service, lang, File.ReadAllText(files[i], Encoding.UTF8));
                loaded++;
            }
            return loaded;
        }

        internal static Dictionary<string, string> ParseFlatStringMap(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(json)) return map;
            var i = json.IndexOf('{');
            if (i < 0) return map;
            i++;
            while (i < json.Length)
            {
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] == '}') break;
                if (json[i] == ',') { i++; continue; }
                if (json[i] != '"') { i++; continue; }
                var key = ReadQuoted(json, ref i);
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i < json.Length && json[i] == ':') i++;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                var val = i < json.Length && json[i] == '"' ? ReadQuoted(json, ref i) : string.Empty;
                map[key] = val;
            }
            return map;
        }

        private static string ReadQuoted(string json, ref int i)
        {
            i++;
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                var c = json[i++];
                if (c == '"') break;
                if (c == '\\' && i < json.Length)
                {
                    var esc = json[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 <= json.Length &&
                                ushort.TryParse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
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

            _tables = staged;
            IsLoaded = true;
        }
    }

    /// <summary>
    /// Multi-language localization service with deterministic fallback chain (current -> fallback -> key)
    /// and post-switch LanguageChangedEvent publication.
    /// </summary>
    public sealed class LocalizationService : ILocalizationService
    {
        private readonly Dictionary<string, Dictionary<string, string>> _dictionaries =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly IEventBus _eventBus;
        private string _fallbackLanguage = "en";
        private string _currentLanguage = "en";

        public string CurrentLanguage => _currentLanguage;

        public LocalizationService(IEventBus eventBus = null)
        {
            _eventBus = eventBus;
        }

        public void SetFallbackLanguage(string languageCode)
        {
            if (!string.IsNullOrWhiteSpace(languageCode))
                _fallbackLanguage = languageCode.Trim();
        }

        public void RegisterLanguageTable(string languageCode, IReadOnlyDictionary<string, string> entries)
        {
            if (string.IsNullOrWhiteSpace(languageCode) || entries == null) return;
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in entries)
                if (!string.IsNullOrWhiteSpace(kv.Key))
                    map[kv.Key] = kv.Value ?? string.Empty;
            _dictionaries[languageCode.Trim()] = map;
        }

        public void SetLanguage(string languageCode)
        {
            if (string.IsNullOrWhiteSpace(languageCode)) return;
            var trimmed = languageCode.Trim();
            if (string.Equals(_currentLanguage, trimmed, StringComparison.OrdinalIgnoreCase)) return;
            _currentLanguage = trimmed;
            _eventBus?.Publish(new LanguageChangedEvent(_currentLanguage));
        }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (_dictionaries.TryGetValue(_currentLanguage, out var cur) && cur.TryGetValue(key, out var val))
                return val;
            if (_dictionaries.TryGetValue(_fallbackLanguage, out var fb) && fb.TryGetValue(key, out var fbVal))
                return fbVal;
            return key;
        }

        public string Format(string key, params object[] args)
        {
            var template = Get(key);
            if (args == null || args.Length == 0) return template;
            try { return string.Format(CultureInfo.InvariantCulture, template, args); }
            catch (FormatException) { return template; }
        }
    }

    public sealed class ExperimentAssignmentRecord
    {
        public string ExperimentKey { get; set; }
        public string Variant { get; set; }
        public string PolicyVersion { get; set; }
        public bool Exposed { get; set; }
        public int FirstExposureLevel { get; set; }
        public long FirstExposureUtcMs { get; set; }
    }

    /// <summary>
    /// Persists A/B experiment assignments and first-exposure records across restarts in HotProgress.
    /// </summary>
    public sealed class ExperimentSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.config.experiments";
        private readonly Dictionary<string, ExperimentAssignmentRecord> _records =
            new Dictionary<string, ExperimentAssignmentRecord>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public IReadOnlyDictionary<string, ExperimentAssignmentRecord> Records => _records;

        public void Upsert(ISaveBatch batch, ExperimentAssignmentRecord rec)
        {
            if (batch == null || batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("ExperimentSaveModel must mutate inside HotProgress.");
            _records[rec.ExperimentKey] = rec;
            batch.MarkDirty(this);
        }

        public void ResetToDefault() => _records.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _records.Count);
            foreach (var kv in _records)
            {
                var r = kv.Value;
                SaveBinaryIO.WriteString(w, r.ExperimentKey);
                SaveBinaryIO.WriteString(w, r.Variant);
                SaveBinaryIO.WriteString(w, r.PolicyVersion);
                SaveBinaryIO.WriteBool(w, r.Exposed);
                SaveBinaryIO.WriteInt32(w, r.FirstExposureLevel);
                SaveBinaryIO.WriteInt64(w, r.FirstExposureUtcMs);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var k)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var v)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var pv)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var ex)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var lv)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var ts)) break;
                _records[k] = new ExperimentAssignmentRecord
                {
                    ExperimentKey = k, Variant = v, PolicyVersion = pv,
                    Exposed = ex, FirstExposureLevel = lv, FirstExposureUtcMs = ts
                };
            }
        }
    }

    public sealed class ExperimentDefinition
    {
        public string Key { get; }
        public IReadOnlyList<string> Variants { get; }
        public IReadOnlyList<int> Weights { get; }
        public Func<PlayerId, bool> EligibilityPredicate { get; set; }
        public Dictionary<string, Dictionary<string, string>> VariantParameters { get; } =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        public ExperimentDefinition(string key, IReadOnlyList<string> variants, IReadOnlyList<int> weights = null)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Experiment key required.", nameof(key));
            if (variants == null || variants.Count == 0) throw new ArgumentException("At least one variant required.", nameof(variants));
            Key = key.Trim();
            Variants = variants;
            if (weights != null && weights.Count == variants.Count)
            {
                Weights = weights;
            }
            else
            {
                var eq = new int[variants.Count];
                for (var i = 0; i < eq.Length; i++) eq[i] = 1;
                Weights = eq;
            }
        }
    }

    /// <summary>
    /// Five-layer remote configuration & A/B experimentation engine:
    ///   Layer 1 (lowest): Static defaults
    ///   Layer 2: Remote config values (with numeric range validation and version rollback)
    ///   Layer 3: Experiment variant overrides (deterministic FNV-1a bucketing + eligibility predicate)
    ///   Layer 4: Session snapshot (frozen for current session consistency)
    ///   Layer 5 (highest): Emergency kill-switches (+ Simulation Center fault overrides)
    /// Rejects NaN/Infinity floats and blank keys; falls back safely on type/range mismatch.
    /// </summary>
    public sealed class FiveLayerRemoteConfigService : IRemoteConfigService, IExperimentService
    {
        private readonly Dictionary<string, string> _staticLayer = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, string> _remoteLayer = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, string> _previousRemoteLayer;
        private Dictionary<string, bool> _previousEmergencySwitches;
        private string _previousVersion;
        private readonly Dictionary<string, string> _experimentLayer = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _sessionSnapshot = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, bool> _emergencySwitches = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, (float Min, float Max)> _numericRanges = new Dictionary<string, (float, float)>(StringComparer.Ordinal);

        private readonly Dictionary<string, ExperimentDefinition> _experiments = new Dictionary<string, ExperimentDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _assignedVariants = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _recordedExposures = new HashSet<string>(StringComparer.Ordinal);
        private readonly Func<CancellationToken, UniTask<(string Version, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, bool> Switches)>> _remoteFetcher;
        private readonly Action<string, string, string> _onExposure;
        private readonly ExperimentSaveModel _experimentStore;
        private readonly ISaveService _save;
        private readonly ISimulationFaultSource _faults;

        public bool IsFetched { get; private set; }
        public string ActiveVersion { get; private set; } = "static-v0";
        public bool IsSessionSnapshotFrozen { get; private set; }
        public bool CanRollback => _previousRemoteLayer != null;

        public FiveLayerRemoteConfigService(
            Func<CancellationToken, UniTask<(string, IReadOnlyDictionary<string, string>, IReadOnlyDictionary<string, bool>)>> remoteFetcher = null,
            Action<string, string, string> onExposure = null,
            ExperimentSaveModel experimentStore = null,
            ISaveService save = null,
            ISimulationFaultSource faults = null)
        {
            _remoteFetcher = remoteFetcher;
            _onExposure = onExposure;
            _experimentStore = experimentStore;
            _save = save;
            _faults = faults;
        }

        public void SetNumericRange(string key, float min, float max)
        {
            if (string.IsNullOrWhiteSpace(key) || min > max) return;
            _numericRanges[key.Trim()] = (min, max);
        }

        public void SetStaticDefault(string key, string value)
        {
            if (IsValidKeyAndValue(key, value)) _staticLayer[key.Trim()] = value;
        }

        public void ApplyRemotePayload(string version, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, bool> emergencySwitches = null)
        {
            if (IsFetched)
            {
                _previousRemoteLayer = new Dictionary<string, string>(_remoteLayer, StringComparer.Ordinal);
                _previousEmergencySwitches = new Dictionary<string, bool>(_emergencySwitches, StringComparer.Ordinal);
                _previousVersion = ActiveVersion;
            }
            if (!string.IsNullOrWhiteSpace(version)) ActiveVersion = version.Trim();

            var nextRemote = new Dictionary<string, string>(StringComparer.Ordinal);
            if (values != null)
            {
                foreach (var kv in values)
                {
                    if (!IsValidKeyAndValue(kv.Key, kv.Value)) continue;
                    var k = kv.Key.Trim();
                    if (_numericRanges.TryGetValue(k, out var range))
                    {
                        if (!float.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ||
                            float.IsNaN(num) || float.IsInfinity(num) || num < range.Min || num > range.Max)
                        {
                            // Preserve last known-good remote value on out-of-range typo while still pruning absent keys
                            if (_remoteLayer.TryGetValue(k, out var lastGood))
                                nextRemote[k] = lastGood;
                            continue;
                        }
                    }
                    nextRemote[k] = kv.Value;
                }
            }
            _remoteLayer = nextRemote;

            if (emergencySwitches != null)
            {
                foreach (var kv in emergencySwitches)
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                        _emergencySwitches[kv.Key.Trim()] = kv.Value;
            }
            IsFetched = true;
        }

        public bool RollbackToPreviousVersion()
        {
            if (_previousRemoteLayer == null) return false;
            _remoteLayer = _previousRemoteLayer;
            if (_previousEmergencySwitches != null)
                _emergencySwitches = _previousEmergencySwitches;
            ActiveVersion = _previousVersion ?? "static-v0";
            _previousRemoteLayer = null;
            _previousEmergencySwitches = null;
            _previousVersion = null;
            return true;
        }

        public void ResetForPlayerSwitch()
        {
            _assignedVariants.Clear();
            _experimentLayer.Clear();
            _recordedExposures.Clear();
            _sessionSnapshot.Clear();
            IsSessionSnapshotFrozen = false;
        }

        public void RegisterExperiment(ExperimentDefinition definition, PlayerId playerId)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            _experiments[definition.Key] = definition;

            if (definition.EligibilityPredicate != null && !definition.EligibilityPredicate(playerId))
            {
                _assignedVariants[definition.Key] = definition.Variants[0];
                return;
            }

            string variant;
            if (_experimentStore != null && _experimentStore.Records.TryGetValue(definition.Key, out var persisted) && !string.IsNullOrEmpty(persisted.Variant))
            {
                variant = persisted.Variant;
                if (persisted.Exposed) _recordedExposures.Add(definition.Key);
            }
            else
            {
                variant = AssignDeterministicVariant(definition, playerId.IsValid ? playerId.Value : "anon");
                PersistExperimentRecord(definition.Key, variant, exposed: false, level: 0, utcMs: 0);
            }

            _assignedVariants[definition.Key] = variant;

            if (definition.VariantParameters.TryGetValue(variant, out var overrides))
            {
                foreach (var kv in overrides)
                    if (IsValidKeyAndValue(kv.Key, kv.Value))
                        _experimentLayer[kv.Key.Trim()] = kv.Value;
            }
        }

        public void FreezeSessionSnapshot()
        {
            _sessionSnapshot.Clear();
            foreach (var kv in _staticLayer) _sessionSnapshot[kv.Key] = kv.Value;
            foreach (var kv in _remoteLayer) _sessionSnapshot[kv.Key] = kv.Value;
            foreach (var kv in _experimentLayer) _sessionSnapshot[kv.Key] = kv.Value;
            IsSessionSnapshotFrozen = true;
        }

        public void UnfreezeSessionSnapshot()
        {
            _sessionSnapshot.Clear();
            IsSessionSnapshotFrozen = false;
        }

        public void SetEmergencySwitch(string switchKey, bool stopped)
        {
            if (!string.IsNullOrWhiteSpace(switchKey))
                _emergencySwitches[switchKey.Trim()] = stopped;
        }

        public bool IsEmergencyStopped(string switchKey)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.RemoteConfigMode == SimulatedRemoteConfigMode.EmergencyStopAll)
                return true;
            return !string.IsNullOrWhiteSpace(switchKey) && _emergencySwitches.TryGetValue(switchKey.Trim(), out var v) && v;
        }

        public string GetString(string key, string defaultValue = "")
        {
            if (string.IsNullOrWhiteSpace(key)) return defaultValue;
            var k = key.Trim();
            if (IsSessionSnapshotFrozen)
                return _sessionSnapshot.TryGetValue(k, out var snap) ? snap : defaultValue;
            if (_experimentLayer.TryGetValue(k, out var exp)) return exp;
            if (_remoteLayer.TryGetValue(k, out var rem)) return rem;
            if (_staticLayer.TryGetValue(k, out var stat)) return stat;
            return defaultValue;
        }

        public int GetInt(string key, int defaultValue = 0)
        {
            var raw = GetString(key, null);
            if (raw != null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                if (_numericRanges.TryGetValue(key.Trim(), out var r) && (parsed < r.Min || parsed > r.Max))
                    return defaultValue;
                return parsed;
            }
            return defaultValue;
        }

        public float GetFloat(string key, float defaultValue = 0f)
        {
            var raw = GetString(key, null);
            if (raw != null &&
                float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
                !float.IsNaN(parsed) && !float.IsInfinity(parsed))
            {
                if (_numericRanges.TryGetValue(key.Trim(), out var r) && (parsed < r.Min || parsed > r.Max))
                    return defaultValue;
                return parsed;
            }
            return defaultValue;
        }

        public bool GetBool(string key, bool defaultValue = false)
        {
            var raw = GetString(key, null);
            return raw != null && bool.TryParse(raw, out var parsed) ? parsed : defaultValue;
        }

        public async UniTask<bool> FetchAsync(CancellationToken ct = default)
        {
            if (_faults != null && _faults.IsActive &&
                (_faults.Current.SimulateOffline || _faults.Current.SimulateNetworkTimeout))
                return false;

            if (_remoteFetcher == null)
            {
                IsFetched = true;
                return true;
            }
            try
            {
                var (ver, vals, switches) = await _remoteFetcher(ct);
                ApplyRemotePayload(ver, vals, switches);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public string GetVariant(string experimentKey, string defaultVariant = "control")
        {
            if (string.IsNullOrWhiteSpace(experimentKey)) return defaultVariant;
            if (_faults != null && _faults.IsActive &&
                _faults.Current.RemoteConfigMode == SimulatedRemoteConfigMode.ForceExperimentVariant &&
                !string.IsNullOrWhiteSpace(_faults.Current.ForcedExperimentVariant))
                return _faults.Current.ForcedExperimentVariant;
            return _assignedVariants.TryGetValue(experimentKey.Trim(), out var v) ? v : defaultVariant;
        }

        public IReadOnlyList<ExperimentAssignmentRecord> GetExperimentDiagnostics()
        {
            var list = new List<ExperimentAssignmentRecord>(_assignedVariants.Count);
            foreach (var kv in _assignedVariants)
            {
                if (_experimentStore != null && _experimentStore.Records.TryGetValue(kv.Key, out var stored))
                {
                    list.Add(stored);
                }
                else
                {
                    list.Add(new ExperimentAssignmentRecord
                    {
                        ExperimentKey = kv.Key,
                        Variant = kv.Value,
                        PolicyVersion = ActiveVersion,
                        Exposed = _recordedExposures.Contains(kv.Key)
                    });
                }
            }
            return list;
        }

        public void RecordExposure(string experimentKey) => RecordExposure(experimentKey, currentLevel: 0, utcMs: 0);

        public void RecordExposure(string experimentKey, int currentLevel, long utcMs)
        {
            if (string.IsNullOrWhiteSpace(experimentKey)) return;
            var k = experimentKey.Trim();
            if (!_recordedExposures.Add(k)) return;
            var assignedVariant = _assignedVariants.TryGetValue(k, out var real) ? real : "control";
            // Never persist a dev-simulated forced variant into real player ExperimentSaveModel
            PersistExperimentRecord(k, assignedVariant, exposed: true, level: currentLevel, utcMs: utcMs);
            _onExposure?.Invoke(k, GetVariant(k), ActiveVersion);
        }

        private void PersistExperimentRecord(string key, string variant, bool exposed, int level, long utcMs)
        {
            if (_experimentStore == null || _save == null || !_save.IsLoaded) return;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _experimentStore.Upsert(batch, new ExperimentAssignmentRecord
                {
                    ExperimentKey = key,
                    Variant = variant,
                    PolicyVersion = ActiveVersion,
                    Exposed = exposed,
                    FirstExposureLevel = level,
                    FirstExposureUtcMs = utcMs
                });
                _save.Commit(batch);
            }
        }

        private static bool IsValidKeyAndValue(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key) || value == null) return false;
            var trimmed = value.Trim();
            if (string.Equals(trimmed, "NaN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Infinity", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "-Infinity", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }

        private static string AssignDeterministicVariant(ExperimentDefinition def, string seed)
        {
            var total = 0;
            for (var i = 0; i < def.Weights.Count; i++)
                total += Math.Max(0, def.Weights[i]);
            if (total <= 0) return def.Variants[0];

            var hash = ComputeFnv1a32(def.Key + ":" + seed);
            var bucket = (int)(hash % (uint)total);
            var acc = 0;
            for (var i = 0; i < def.Variants.Count; i++)
            {
                acc += Math.Max(0, def.Weights[i]);
                if (bucket < acc) return def.Variants[i];
            }
            return def.Variants[def.Variants.Count - 1];
        }

        private static uint ComputeFnv1a32(string s)
        {
            const uint offsetBasis = 2166136261u;
            const uint prime = 16777619u;
            var hash = offsetBasis;
            for (var i = 0; i < s.Length; i++)
            {
                hash ^= (byte)(s[i] & 0xFF);
                hash *= prime;
                hash ^= (byte)((s[i] >> 8) & 0xFF);
                hash *= prime;
            }
            return hash;
        }
    }

    [HcgfModule(Id = "hcgf.config", DisplayName = "HCGF Config & Localization", Order = 30, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfModuleSave(ExperimentSaveModel.Key, 1)]
    [HcgfProvidesCapability(typeof(IConfigService))]
    [HcgfProvidesCapability(typeof(ILocalizationService))]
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
            registrar.RegisterFactory<ILocalizationService>(r =>
            {
                r.TryResolve<IEventBus>(out var bus);
                return new LocalizationService(bus);
            });
            registrar.RegisterFactory<FiveLayerRemoteConfigService>(r =>
            {
                var expStore = r.Resolve<ExperimentSaveModel>();
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new FiveLayerRemoteConfigService(experimentStore: expStore, save: save, faults: faults);
            });
            registrar.RegisterFactory<IRemoteConfigService>(r => r.Resolve<FiveLayerRemoteConfigService>());
            registrar.RegisterFactory<IExperimentService>(r => r.Resolve<FiveLayerRemoteConfigService>());
        }
    }
}
