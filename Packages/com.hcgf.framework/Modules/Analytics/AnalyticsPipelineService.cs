using System;
using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Collections;
using HCGF.Runtime.Lifecycle;

[assembly: HcgfModuleAssembly]

namespace HCGF.Analytics
{
    /// <summary>
    /// Full analytics telemetry pipeline:
    ///   Schema Validation -> Consent Gating -> PII Redaction -> Bounded Offline Buffer -> Fault-Isolated 1:N Sink Fanout.
    /// </summary>
    public sealed class AnalyticsPipelineService
    {
        private static readonly HashSet<string> SensitiveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "email", "phone", "token", "password", "receipt", "authorization", "id_card", "address"
        };

        private readonly IReadOnlyList<IAnalyticsSink> _sinks;
        private readonly IConsentService _consent;
        private readonly BoundedRingBuffer<AnalyticsEvent> _offlineBuffer;
        private readonly Action<IAnalyticsSink, Exception> _sinkErrorHandler;

        public int BufferedCount => _offlineBuffer.Count;
        public long DroppedBufferedEvents => _offlineBuffer.DroppedCount;
        public long RejectedSchemaEvents { get; private set; }
        public long DeliveredEventCount { get; private set; }
        public bool IsOnline { get; set; } = true;

        public AnalyticsPipelineService(
            IEnumerable<IAnalyticsSink> sinks = null,
            IConsentService consent = null,
            int offlineBufferCapacity = 256,
            Action<IAnalyticsSink, Exception> sinkErrorHandler = null)
        {
            _sinks = sinks == null ? Array.Empty<IAnalyticsSink>() : new List<IAnalyticsSink>(sinks);
            _consent = consent;
            _offlineBuffer = new BoundedRingBuffer<AnalyticsEvent>(Math.Max(8, offlineBufferCapacity));
            _sinkErrorHandler = sinkErrorHandler;
        }

        public bool Track(string eventName, params AnalyticsProperty[] properties)
        {
            if (!IsValidEventName(eventName))
            {
                RejectedSchemaEvents++;
                return false;
            }

            if (_consent != null && !_consent.AllowsThirdPartySdks)
                return false;

            var sanitized = SanitizeProperties(properties);
            var evt = new AnalyticsEvent(eventName.Trim(), sanitized);

            if (!IsOnline)
            {
                _offlineBuffer.Push(in evt);
                return true;
            }

            FlushBuffered();
            Dispatch(in evt);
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

            for (var i = 0; i < batch.Length; i++)
                Dispatch(in batch[i]);
            return batch.Length;
        }

        private void Dispatch(in AnalyticsEvent evt)
        {
            var copy = evt;
            var ok = MultiProviderFanout.InvokeEach(_sinks, s => s.Track(in copy), _sinkErrorHandler);
            if (ok > 0) DeliveredEventCount++;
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

        private static AnalyticsProperty[] SanitizeProperties(AnalyticsProperty[] raw)
        {
            if (raw == null || raw.Length == 0) return Array.Empty<AnalyticsProperty>();
            var list = new List<AnalyticsProperty>(Math.Min(raw.Length, 32));
            for (var i = 0; i < raw.Length && list.Count < 32; i++)
            {
                var k = raw[i].Key?.Trim();
                if (string.IsNullOrEmpty(k)) continue;
                var v = SensitiveKeys.Contains(k) ? "[REDACTED]" : (raw[i].Value ?? string.Empty);
                list.Add(new AnalyticsProperty(k, v));
            }
            return list.ToArray();
        }
    }

    [HcgfModule(Id = "hcgf.analytics", DisplayName = "HCGF Analytics Pipeline", Order = 90, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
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
        }
    }
}
