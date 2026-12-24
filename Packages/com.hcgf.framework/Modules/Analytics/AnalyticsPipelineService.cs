using System;
using System.Collections.Generic;
using System.Text;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;
using HCGF.Runtime.Lifecycle;

[assembly: HcgfModuleAssembly]

namespace HCGF.Analytics
{
    /// <summary>
    /// Full analytics telemetry pipeline implementing contract-layer IAnalyticsService (Ch 16.1):
    ///   Typed & String Events -> Schema Validation -> Consent Gating -> Event Filter ->
    ///   Substring PII Redaction -> Bounded Offline Buffer (with optional disk persistence) ->
    ///   Batch/Single Fault-Isolated 1:N Sink Fanout.
    /// </summary>
    public sealed class AnalyticsPipelineService : IAnalyticsService
    {
        private static readonly string[] SensitiveKeyFragments =
        {
            "email", "phone", "token", "password", "passwd", "secret", "receipt",
            "authorization", "id_card", "address", "openid", "unionid"
        };

        private readonly IReadOnlyList<IAnalyticsSink> _sinks;
        private readonly IConsentService _consent;
        private readonly BoundedRingBuffer<AnalyticsEvent> _offlineBuffer;
        private readonly Action<IAnalyticsSink, Exception> _sinkErrorHandler;
        private readonly Func<string, bool> _eventFilter;
        private readonly ISaveBucketStore _optionalPersistStore;
        private readonly string _persistScopeId;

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
            string persistScopeId = "__hcgf_analytics__")
        {
            _sinks = sinks == null ? Array.Empty<IAnalyticsSink>() : new List<IAnalyticsSink>(sinks);
            _consent = consent;
            _offlineBuffer = new BoundedRingBuffer<AnalyticsEvent>(Math.Max(8, offlineBufferCapacity));
            _sinkErrorHandler = sinkErrorHandler;
            _eventFilter = eventFilter;
            _optionalPersistStore = optionalPersistStore;
            _persistScopeId = persistScopeId;
            LoadPersistedBuffer();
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

            if (_consent != null && !_consent.AllowsThirdPartySdks)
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
                PersistBuffer();
                return true;
            }

            FlushBuffered();
            DispatchSingle(in evt);
            return true;
        }

        public int FlushBuffered()
        {
            if (!IsOnline || (_consent != null && !_consent.AllowsThirdPartySdks)) return 0;
            var count = _offlineBuffer.Count;
            if (count == 0) return 0;

            var batch = new AnalyticsEvent[count];
            for (var i = 0; i < count; i++) batch[i] = _offlineBuffer[i];
            _offlineBuffer.Clear();
            PersistBuffer();

            var batchCopy = (IReadOnlyList<AnalyticsEvent>)batch;
            MultiProviderFanout.InvokeEach(_sinks, s =>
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

            DeliveredEventCount += batch.Length;
            return batch.Length;
        }

        private void DispatchSingle(in AnalyticsEvent evt)
        {
            var copy = evt;
            var ok = MultiProviderFanout.InvokeEach(_sinks, s => s.Track(in copy), _sinkErrorHandler);
            if (ok > 0) DeliveredEventCount++;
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
                        sb.Append('\t').Append(e.Properties[p].Key).Append('=').Append(e.Properties[p].Value.Replace('\n', ' ').Replace('\t', ' '));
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
                var k = raw[i].Key?.Trim();
                if (string.IsNullOrEmpty(k)) continue;
                var v = IsSensitiveKey(k) ? "[REDACTED]" : (raw[i].Value ?? string.Empty);
                list.Add(new AnalyticsProperty(k, v));
            }
            return list.ToArray();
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
                return new AnalyticsPipelineService(sinks, consent);
            });
            registrar.RegisterFactory<IAnalyticsService>(r => r.Resolve<AnalyticsPipelineService>());
        }
    }
}
