using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

namespace HCGF.Config
{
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
    [HCGF.Contracts.Modules.Preserve]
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

        // Keep each registered contribution separate so removing an experiment can
        // reveal the previous owner's value without changing the frozen snapshot.
        private readonly List<(string Key, Dictionary<string, string> Values)> _contributions =
            new List<(string, Dictionary<string, string>)>();
        private readonly Dictionary<string, string> _assignedVariants = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _recordedExposures = new HashSet<string>(StringComparer.Ordinal);
        private readonly Func<CancellationToken, UniTask<(string Version, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, bool> Switches)>> _remoteFetcher;
        private readonly Action<string, string, string> _onExposure;
        private readonly ExperimentSaveModel _experimentStore;
        private readonly ISaveService _save;
        private readonly ISimulationFaultSource _faults;

        private long _revision;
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
            // Even a replay supersedes older in-flight fetches.
            ++_revision;
            var nextVersion = string.IsNullOrWhiteSpace(version) ? ActiveVersion : version.Trim();

            var nextRemote = new Dictionary<string, string>(StringComparer.Ordinal);
            if (values != null)
            {
                foreach (var kv in values)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key)) continue;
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
                    if (IsValidKeyAndValue(k, kv.Value)) nextRemote[k] = kv.Value;
                }
            }
            var nextSwitches = _emergencySwitches;
            if (emergencySwitches != null)
            {
                nextSwitches = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var kv in emergencySwitches)
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                        nextSwitches[kv.Key.Trim()] = kv.Value;
            }
            if (IsFetched)
            {
                // Compare normalized payloads before consuming the single rollback slot.
                if (nextVersion == ActiveVersion && SameEntries(_remoteLayer, nextRemote) &&
                    SameEntries(_emergencySwitches, nextSwitches)) return;
                _previousRemoteLayer = _remoteLayer;
                // SetEmergencySwitch can mutate the active dictionary after a fetch.
                _previousEmergencySwitches = new Dictionary<string, bool>(_emergencySwitches, StringComparer.Ordinal);
                _previousVersion = ActiveVersion;
            }
            _remoteLayer = nextRemote;
            _emergencySwitches = nextSwitches;
            ActiveVersion = nextVersion;
            IsFetched = true;
        }

        private static bool SameEntries<T>(Dictionary<string, T> current, Dictionary<string, T> next)
        {
            if (ReferenceEquals(current, next)) return true;
            if (current.Count != next.Count) return false;
            foreach (var entry in current)
                if (!next.TryGetValue(entry.Key, out var value) ||
                    !EqualityComparer<T>.Default.Equals(entry.Value, value)) return false;
            return true;
        }

        public bool RollbackToPreviousVersion()
        {
            if (_previousRemoteLayer == null) return false;
            ++_revision;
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
            ++_revision;
            _remoteLayer.Clear();
            _previousRemoteLayer = null;
            _previousEmergencySwitches = null;
            _previousVersion = null;
            ActiveVersion = "static-v0";
            IsFetched = false;
            // Emergency stops are global and remain in force until explicitly replaced.
            _assignedVariants.Clear();
            _contributions.Clear();
            _experimentLayer.Clear();
            _recordedExposures.Clear();
            _sessionSnapshot.Clear();
            IsSessionSnapshotFrozen = false;
        }

        public void RegisterExperiment(ExperimentDefinition definition, PlayerId playerId)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));

            if (definition.EligibilityPredicate != null && !definition.EligibilityPredicate(playerId))
            {
                _assignedVariants[definition.Key] = definition.Variants[0];
                ReplaceContribution(definition.Key, null);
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

            definition.VariantParameters.TryGetValue(variant, out var overrides);
            ReplaceContribution(definition.Key, overrides);
        }

        private void ReplaceContribution(string key, Dictionary<string, string> values)
        {
            for (var i = 0; i < _contributions.Count; i++)
            {
                if (_contributions[i].Key != key) continue;
                _contributions.RemoveAt(i);
                break;
            }
            if (values != null && values.Count > 0)
            {
                var copy = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in values)
                    if (IsValidKeyAndValue(kv.Key, kv.Value))
                        copy[kv.Key.Trim()] = kv.Value;
                _contributions.Add((key, copy));
            }
            _experimentLayer.Clear();
            foreach (var entry in _contributions)
                foreach (var kv in entry.Values)
                    _experimentLayer[kv.Key] = kv.Value;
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
            {
                // The operator decision supersedes all outstanding payloads, including the same value.
                ++_revision;
                _emergencySwitches[switchKey.Trim()] = stopped;
            }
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

            ct.ThrowIfCancellationRequested();
            if (_remoteFetcher == null) return false;
            var revision = ++_revision;
            try
            {
                var (ver, vals, switches) = await _remoteFetcher(ct);
                ct.ThrowIfCancellationRequested();
                if (revision != _revision || string.IsNullOrWhiteSpace(ver) || vals == null) return false;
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
                string.Equals(trimmed, "+Infinity", StringComparison.OrdinalIgnoreCase) ||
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
}
