using System;
using System.Collections.Generic;
using System.Text;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;
using HCGF.Runtime.Lifecycle;

[assembly: HcgfModuleAssembly]

namespace HCGF.Analytics
{
    /// <summary>
    /// Full analytics telemetry pipeline implementing contract-layer IAnalyticsService (Ch 16.1):
    ///   Typed & String Events -> Schema Validation -> Strict Fail-Closed Consent Gating -> Event Filter ->
    ///   Substring PII Redaction -> Bounded Offline Buffer (auto-persisted on AppPause/AppQuit) ->
    ///   Batch/Single Fault-Isolated 1:N Sink Fanout (with offline fallback on total sink failure).
    /// </summary>
    public sealed class AnalyticsPipelineService : IAnalyticsService, IDisposable
    {
        private static readonly string[] SensitiveKeyFragments =
        {
            "email", "phone", "token", "password", "passwd", "secret", "receipt",
            "authorization", "id_card", "address", "openid", "unionid",
            "device_id", "idfa", "gaid", "oaid", "imei"
        };

        private const int OfflinePersistBatchThreshold = 16;
        private readonly IReadOnlyList<IAnalyticsSink> _sinks;
        private readonly IConsentService _consent;
        private readonly BoundedRingBuffer<AnalyticsEvent> _offlineBuffer;
        private readonly Action<IAnalyticsSink, Exception> _sinkErrorHandler;
        private readonly Func<string, bool> _eventFilter;
        private readonly ISaveBucketStore _optionalPersistStore;
        private readonly string _persistScopeId;
        private readonly IDisposable _pauseSub;
        private readonly IDisposable _quitSub;
        private int _unpersistedOfflineCount;

        public int BufferedCount => _offlineBuffer.Count;
        public long DroppedBufferedEvents => _offlineBuffer.DroppedCount;
        public long RejectedSchemaEvents { get; private set; }
        public long FilteredOutEvents { get; private set; }
        public long DeliveredEventCount { get; private set; }
        public bool IsOnline { get; set; } = true;

        public AnalyticsPipelineService(
            IEnumerable<IAnalyticsSink> sinks = null,
            IConsentService consent = null,
            int offlineBufferCapacity = 256,
            Action<IAnalyticsSink, Exception> sinkErrorHandler = null,
            Func<string, bool> eventFilter = null,
            ISaveBucketStore optionalPersistStore = null,
            string persistScopeId = "__hcgf_analytics__",
            IEventBus eventBus = null)
        {
            _sinks = sinks == null ? Array.Empty<IAnalyticsSink>() : new List<IAnalyticsSink>(sinks);
            _consent = consent;
            _offlineBuffer = new BoundedRingBuffer<AnalyticsEvent>(Math.Max(8, offlineBufferCapacity));
            _sinkErrorHandler = sinkErrorHandler;
            _eventFilter = eventFilter;
            _optionalPersistStore = optionalPersistStore;
            _persistScopeId = persistScopeId;
            LoadPersistedBuffer();
            if (eventBus != null)
            {
                _pauseSub = eventBus.Subscribe<AppPauseEvent>(e =>
                {
                    if (!e.IsPaused) return;
                    if (IsOnline && _offlineBuffer.Count > 0) FlushBuffered();
                    if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
                });
                _quitSub = eventBus.Subscribe<AppQuitEvent>(_ =>
                {
                    if (IsOnline && _offlineBuffer.Count > 0) FlushBuffered();
                    if (_unpersistedOfflineCount > 0) FlushBufferToDisk();
                });
            }
        }

        public void Dispose()
        {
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
            if (_consent == null || !_consent.AllowsThirdPartySdks)
                return false;

            var trimmed = eventName.Trim();
            if (_eventFilter != null && !_eventFilter(trimmed))
            {
                FilteredOutEvents++;
                return false;
            }

            var sanitized = SanitizeProperties(properties);
            var evt = new AnalyticsEvent(trimmed, sanitized);

            if (!IsOnline)
            {
                _offlineBuffer.Push(in evt);
                _unpersistedOfflineCount++;
                if (_unpersistedOfflineCount >= OfflinePersistBatchThreshold || _offlineBuffer.Count == _offlineBuffer.Capacity)
                    FlushBufferToDisk();
                return true;
            }

            FlushBuffered();
            DispatchSingle(in evt);
            return true;
        }

        public void FlushBufferToDisk()
        {
            _unpersistedOfflineCount = 0;
            PersistBuffer();
        }

        public int FlushBuffered()
        {
            if (!IsOnline || _consent == null || !_consent.AllowsThirdPartySdks) return 0;
            var count = _offlineBuffer.Count;
            if (count == 0) return 0;

            var batch = new AnalyticsEvent[count];
            for (var i = 0; i < count; i++) batch[i] = _offlineBuffer[i];

            var batchCopy = (IReadOnlyList<AnalyticsEvent>)batch;
            var ok = MultiProviderFanout.InvokeEach(_sinks, s =>
            {
                if (s is IAnalyticsBatchSink batchSink)
                {
                    batchSink.TrackBatch(batchCopy);
                }
                else
                {
                    for (var i = 0; i < batch.Length; i++)
                        s.Track(in batch[i]);
                }
            }, _sinkErrorHandler);

            // Only clear offline buffer & credit DeliveredEventCount when at least one sink delivered (or zero sinks configured)
            if (_sinks.Count > 0 && ok == 0)
                return 0;

            _offlineBuffer.Clear();
            FlushBufferToDisk();
            if (ok > 0) DeliveredEventCount += batch.Length;
            return batch.Length;
        }

        private void DispatchSingle(in AnalyticsEvent evt)
        {
            var copy = evt;
            var ok = MultiProviderFanout.InvokeEach(_sinks, s => s.Track(in copy), _sinkErrorHandler);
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

        private void PersistBuffer()
        {
            if (_optionalPersistStore == null) return;
            var sb = new StringBuilder(256);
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
            _optionalPersistStore.WriteSlotBytes(_persistScopeId, SaveBucket.ColdArchive, 0, bytes);
        }

        private void LoadPersistedBuffer()
        {
            if (_optionalPersistStore == null) return;
            var bytes = _optionalPersistStore.ReadSlotBytes(_persistScopeId, SaveBucket.ColdArchive, 0);
            if (bytes == null || bytes.Length == 0) return;
            var lines = Encoding.UTF8.GetString(bytes).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < lines.Length; i++)
            {
                var parts = lines[i].Split('\t');
                if (parts.Length == 0 || !IsValidEventName(parts[0])) continue;
                var props = new List<AnalyticsProperty>(Math.Max(0, parts.Length - 1));
                for (var p = 1; p < parts.Length; p++)
                {
                    var eq = parts[p].IndexOf('=');
                    if (eq > 0)
                        props.Add(new AnalyticsProperty(parts[p].Substring(0, eq), parts[p].Substring(eq + 1)));
                }
                var evt = new AnalyticsEvent(parts[0], props.ToArray());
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
    [HcgfProvidesCapability(typeof(IAnalyticsService))]
    [HcgfProvidesCapability(typeof(AnalyticsPipelineService))]
    internal sealed class AnalyticsModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<AnalyticsPipelineService>(r =>
            {
                r.TryResolve<IEnumerable<IAnalyticsSink>>(out var sinks);
                r.TryResolve<IConsentService>(out var consent);
                r.TryResolve<ISaveBucketStore>(out var store);
                r.TryResolve<IEventBus>(out var bus);
                return new AnalyticsPipelineService(sinks, consent, optionalPersistStore: store, eventBus: bus);
            });
            registrar.RegisterFactory<IAnalyticsService>(r => r.Resolve<AnalyticsPipelineService>());
        }
    }
}
