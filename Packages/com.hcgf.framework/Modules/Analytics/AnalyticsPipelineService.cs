using System;
using System.Collections.Generic;
using System.Text;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;

[assembly: HcgfModuleAssembly]

namespace HCGF.Analytics
{
    /// <summary>
    /// Full analytics telemetry pipeline implementing contract-layer IAnalytics (Ch 16.1):
    ///   Typed & String Events -> Schema Validation -> Strict Fail-Closed Consent Gating -> Event Filter ->
    ///   Substring PII Redaction -> Bounded Offline Buffer (auto-persisted on AppPause/AppQuit) ->
    ///   Batch/Single Fault-Isolated 1:N Sink Fanout (with offline fallback on total sink failure).
    /// </summary>
    public sealed class AnalyticsPipelineService : IAnalytics, IDisposable
    {
        private static readonly string[] SensitiveKeyFragments =
        {
            "email", "phone", "token", "password", "passwd", "secret", "receipt",
            "authorization", "id_card", "address", "openid", "unionid",
            "device_id", "idfa", "gaid", "oaid", "imei"
        };

        private const int OfflinePersistBatchThreshold = 16;
        private readonly IReadOnlyList<IAnalyticsSink> _sinks;
        private readonly IPrivacy _consent;
        private readonly INetworkStatus _networkStatus;
        private readonly BoundedRingBuffer<AnalyticsEvent> _offlineBuffer;
        private readonly Action<IAnalyticsSink, Exception> _sinkErrorHandler;
        private readonly Func<string, bool> _eventFilter;
        private readonly ISaveBucketStore _optionalPersistStore;
        private readonly string _persistScopeId;
        private readonly IDisposable _pauseSub;
        private readonly IDisposable _quitSub;
        private int _unpersistedOfflineCount;
        private bool _bufferLoaded;
        private bool _disposed;
        private bool _processing;
        private long? _bufferEpoch;
        private long? CurrentEpoch => (_consent as IConsentPersistenceStatus)?.GrantEpoch;
        private int _consentVersion;
        private bool CanReport => !_disposed && _consent != null && _consent.AllowsThirdPartySdks;
        public long StorageWriteFailures { get; private set; }
        public long StorageReadFailures { get; private set; }

        public int BufferedCount => _offlineBuffer.Count;
        public long DroppedBufferedEvents => _offlineBuffer.DroppedCount;
        public long RejectedSchemaEvents { get; private set; }
        public long FilteredOutEvents { get; private set; }
        public long DeliveredEventCount { get; private set; }
        public bool IsOnline { get; set; } = true;
        private bool EffectiveOnline => IsOnline && (_networkStatus == null || _networkStatus.IsOnline);

        public AnalyticsPipelineService(
            IEnumerable<IAnalyticsSink> sinks = null,
            IPrivacy consent = null,
            int offlineBufferCapacity = 256,
            Action<IAnalyticsSink, Exception> sinkErrorHandler = null,
            Func<string, bool> eventFilter = null,
            ISaveBucketStore optionalPersistStore = null,
            string persistScopeId = "__hcgf_analytics__",
            IEventBus eventBus = null,
            INetworkStatus networkStatus = null)
        {
            _sinks = sinks == null ? Array.Empty<IAnalyticsSink>() : new List<IAnalyticsSink>(sinks);
            _consent = consent;
            _networkStatus = networkStatus;
            _offlineBuffer = new BoundedRingBuffer<AnalyticsEvent>(Math.Max(8, offlineBufferCapacity));
            _sinkErrorHandler = sinkErrorHandler;
            _eventFilter = eventFilter;
            _optionalPersistStore = optionalPersistStore;
            _persistScopeId = persistScopeId;
            if (_consent is IConsentChangeSource changes) changes.ConsentChanged += OnConsentChanged;
            if (_networkStatus != null) _networkStatus.OnlineChanged += OnNetworkOnlineChanged;
            if (eventBus != null)
            {
                _pauseSub = eventBus.Subscribe<AppPauseEvent>(e =>
                {
                    if (!e.IsPaused) return;
                    if (EffectiveOnline) FlushBuffered();
                    if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
                });
                _quitSub = eventBus.Subscribe<AppQuitEvent>(_ =>
                {
                    if (EffectiveOnline) FlushBuffered();
                    if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
                });
            }
        }

        private void OnNetworkOnlineChanged(bool online)
        {
            if (online && EffectiveOnline && CanReport)
                FlushBuffered();
        }

        private void OnConsentChanged()
        {
            if (_disposed || (CanReport && (!_bufferLoaded || _bufferEpoch == CurrentEpoch))) return;
            _bufferEpoch = CurrentEpoch;
            _consentVersion++;
            _offlineBuffer.Clear();
            // Explicit withdrawal invalidates even a queue that hasn't been read yet.
            _bufferLoaded = true;
            FlushBufferToDisk();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_consent is IConsentChangeSource changes) changes.ConsentChanged -= OnConsentChanged;
            if (_networkStatus != null) _networkStatus.OnlineChanged -= OnNetworkOnlineChanged;
            if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
            _pauseSub?.Dispose();
            _quitSub?.Dispose();
        }

        public bool Track<TEvent>(in TEvent typedEvent) where TEvent : struct, ITypedAnalyticsEvent
            => Track(typedEvent.EventName, typedEvent.ToProperties());

        public bool Track(string eventName, params AnalyticsProperty[] properties)
        {
            if (!IsValidEventName(eventName))
            {
                RejectedSchemaEvents++;
                return false;
            }

            // Strict Fail-Closed privacy gate (Ch 10 / Ch 16.1): missing or ungranted consent NEVER transmits telemetry!
            if (_processing || !CanReport) return false;
            _processing = true;
            try { return TrackCore(eventName, properties); }
            finally { _processing = false; }
        }

        private bool TrackCore(string eventName, AnalyticsProperty[] properties)
        {
            var version = _consentVersion;

            var trimmed = eventName.Trim();
            if (_eventFilter != null && !_eventFilter(trimmed))
            {
                FilteredOutEvents++;
                return false;
            }

            if (!EnsureBufferLoaded() || !CanReport || version != _consentVersion) return false;
            var sanitized = SanitizeProperties(properties);
            var evt = new AnalyticsEvent(trimmed, sanitized);

            if (!EffectiveOnline)
            {
                _offlineBuffer.Push(in evt);
                _unpersistedOfflineCount++;
                if (_unpersistedOfflineCount >= OfflinePersistBatchThreshold || _offlineBuffer.Count == _offlineBuffer.Capacity)
                    FlushBufferToDisk();
                return true;
            }

            FlushBufferedCore();
            if (!CanReport || version != _consentVersion) return false;
            DispatchSingle(in evt);
            return true;
        }

        public void FlushBufferToDisk()
        {
            // A flush before the platform is ready must not overwrite a previous session.
            if (!_bufferLoaded) return;
            try
            {
                if (PersistBuffer())
                {
                    _unpersistedOfflineCount = 0;
                    return;
                }
            }
            catch (System.IO.IOException) { }
            StorageWriteFailures++;
            _unpersistedOfflineCount = Math.Max(1, _unpersistedOfflineCount);
        }

        public int FlushBuffered()
        {
            if (_processing || !EffectiveOnline || !CanReport) return 0;
            _processing = true;
            try { return FlushBufferedCore(); }
            finally { _processing = false; }
        }

        private int FlushBufferedCore()
        {
            var version = _consentVersion;
            if (!EnsureBufferLoaded() || !CanReport || version != _consentVersion || !EffectiveOnline) return 0;
            var count = _offlineBuffer.Count;
            if (count == 0)
            {
                if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
                return 0;
            }

            var batch = new AnalyticsEvent[count];
            for (var i = 0; i < count; i++) batch[i] = _offlineBuffer[i];

            var ok = Dispatch(version, batch, default);
            if (version != _consentVersion || !CanReport) return 0;

            // Only clear offline buffer & credit DeliveredEventCount when at least one sink delivered (or zero sinks configured)
            if (_sinks.Count > 0 && ok == 0)
                return 0;

            _offlineBuffer.Clear();
            FlushBufferToDisk();
            if (ok > 0) DeliveredEventCount += batch.Length;
            return batch.Length;
        }

        private int Dispatch(int version, AnalyticsEvent[] batch, in AnalyticsEvent single)
        {
            int completed = 0;
            foreach (var sink in _sinks)
            {
                if (!CanReport || version != _consentVersion) break;
                if (sink == null) continue;
                try
                {
                    if (batch == null) sink.Track(in single);
                    else if (sink is IAnalyticsBatchSink bulk) bulk.TrackBatch(batch);
                    else
                    {
                        for (int i = 0; i < batch.Length; i++)
                        {
                            if (!CanReport || version != _consentVersion) return completed;
                            sink.Track(in batch[i]);
                        }
                    }
                    completed++;
                }
                catch (Exception ex) { _sinkErrorHandler?.Invoke(sink, ex); }
            }
            return completed;
        }

        private void DispatchSingle(in AnalyticsEvent evt)
        {
            var version = _consentVersion;
            var ok = Dispatch(version, null, in evt);
            if (!CanReport || version != _consentVersion) return;
            if (ok > 0)
            {
                DeliveredEventCount++;
            }
            else if (_sinks.Count > 0)
            {
                // Preserve event in offline buffer if all configured sinks threw while online
                _offlineBuffer.Push(in evt);
                _unpersistedOfflineCount++;
                if (_unpersistedOfflineCount >= OfflinePersistBatchThreshold || _offlineBuffer.Count == _offlineBuffer.Capacity)
                    FlushBufferToDisk();
            }
        }

        private bool PersistBuffer()
        {
            if (_optionalPersistStore == null) return true;
            var sb = new StringBuilder(256);
            if (_offlineBuffer.Count > 0 && _bufferEpoch.HasValue)
                sb.Append(EpochHeader(_bufferEpoch.Value)).Append('\n');
            for (var i = 0; i < _offlineBuffer.Count; i++)
            {
                ref readonly var e = ref _offlineBuffer[i];
                sb.Append(e.Name);
                if (e.Properties != null)
                {
                    for (var p = 0; p < e.Properties.Count; p++)
                        sb.Append('\t').Append(e.Properties[p].Key).Append('=').Append(
                            e.Properties[p].Value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));
                }
                sb.Append('\n');
            }
            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return _optionalPersistStore.WriteSlotBytes(_persistScopeId, SaveBucket.ColdArchive, 0, bytes) == BucketWriteOutcome.Succeeded;
        }

        private static string EpochHeader(long epoch)
            => "#consent=" + epoch.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // The platform SDK (notably TT.PlayerPrefs) may not exist during DI construction.
        private bool EnsureBufferLoaded()
        {
            if (_bufferLoaded)
            {
                // A preceding consent observer can flush before our notification runs.
                if (_bufferEpoch != CurrentEpoch) OnConsentChanged();
                return true;
            }
            try
            {
                _bufferEpoch = CurrentEpoch;
                LoadPersistedBuffer();
                _bufferLoaded = true;
                return true;
            }
            catch (System.IO.IOException)
            {
                StorageReadFailures++;
                return false;
            }
            finally
            {
                // An interrupted filter leaves the full source on disk. Retrying must
                // not append a second copy of the prefix already parsed in memory.
                if (!_bufferLoaded)
                {
                    _offlineBuffer.Clear();
                    _unpersistedOfflineCount = 0;
                }
            }
        }

        private void LoadPersistedBuffer()
        {
            if (_optionalPersistStore == null) return;
            var version = _consentVersion;
            var bytes = _optionalPersistStore.ReadSlotBytes(_persistScopeId, SaveBucket.ColdArchive, 0);
            if (bytes == null || bytes.Length == 0) return;
            if (!CanReport || version != _consentVersion) return;
            var lines = Encoding.UTF8.GetString(bytes).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            // A grant after withdrawal cannot revive an old queue, even if no pipeline
            // existed to observe the withdrawal or the previous purge failed.
            var hasHeader = lines.Length > 0 && lines[0].StartsWith("#consent=", StringComparison.Ordinal);
            if (_bufferEpoch.HasValue ? !hasHeader || lines[0] != EpochHeader(_bufferEpoch.Value) : hasHeader)
            {
                _unpersistedOfflineCount++;
                return;
            }
            for (var i = hasHeader ? 1 : 0; i < lines.Length; i++)
            {
                var parts = lines[i].Split('\t');
                if (parts.Length == 0 || !IsValidEventName(parts[0])) continue;
                var name = parts[0].Trim();
                if (_eventFilter != null && !_eventFilter(name))
                {
                    FilteredOutEvents++;
                    _unpersistedOfflineCount++;
                    continue;
                }
                if (!CanReport || version != _consentVersion) return;
                var props = new List<AnalyticsProperty>(Math.Max(0, parts.Length - 1));
                for (var p = 1; p < parts.Length; p++)
                {
                    var eq = parts[p].IndexOf('=');
                    if (eq > 0)
                        props.Add(new AnalyticsProperty(parts[p].Substring(0, eq), parts[p].Substring(eq + 1)));
                }
                var evt = new AnalyticsEvent(name, SanitizeProperties(props.ToArray()));
                _offlineBuffer.Push(in evt);
            }
        }

        private static bool IsValidEventName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 64) return false;
            var trimmed = name.Trim();
            for (var i = 0; i < trimmed.Length; i++)
            {
                var c = trimmed[i];
                var valid = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!valid) return false;
            }
            return true;
        }

        private static bool IsSensitiveKey(string key)
        {
            for (var i = 0; i < SensitiveKeyFragments.Length; i++)
                if (key.IndexOf(SensitiveKeyFragments[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static AnalyticsProperty[] SanitizeProperties(AnalyticsProperty[] raw)
        {
            if (raw == null || raw.Length == 0) return Array.Empty<AnalyticsProperty>();
            var list = new List<AnalyticsProperty>(Math.Min(raw.Length, 32));
            for (var i = 0; i < raw.Length && list.Count < 32; i++)
            {
                var k = raw[i].Key?.Trim().Replace('\t', '_').Replace('\n', '_').Replace('\r', '_').Replace('=', '_');
                if (string.IsNullOrEmpty(k)) continue;
                var rawVal = raw[i].Value ?? string.Empty;
                var v = IsSensitiveKey(k) || LooksLikeSensitiveValue(rawVal) ? "[REDACTED]" : rawVal;
                list.Add(new AnalyticsProperty(k, v));
            }
            return list.ToArray();
        }

        private static bool LooksLikeSensitiveValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            if (value.IndexOf("Bearer ", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var at = value.IndexOf('@');
            if (at > 0 && at < value.Length - 3 && value.IndexOf('.', at + 1) > at + 1 && value.IndexOf(' ') < 0)
                return true;
            return false;
        }
    }

    [HcgfModule(Id = "hcgf.analytics", DisplayName = "HCGF Analytics Pipeline", Order = 90, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfProvidesCapability(typeof(IAnalytics))]
    [HcgfProvidesCapability(typeof(AnalyticsPipelineService))]
    internal sealed class AnalyticsModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<AnalyticsPipelineService>(r =>
            {
                r.TryResolve<IEnumerable<IAnalyticsSink>>(out var sinks);
                r.TryResolve<IPrivacy>(out var consent);
                r.TryResolve<ISaveBucketStore>(out var store);
                r.TryResolve<IEventBus>(out var bus);
                r.TryResolve<INetworkStatus>(out var netStatus);
                return new AnalyticsPipelineService(sinks, consent, optionalPersistStore: store, eventBus: bus, networkStatus: netStatus);
            });
            registrar.RegisterFactory<IAnalytics>(r => r.Resolve<AnalyticsPipelineService>());
        }
    }
}
