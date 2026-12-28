using System;
using System.Collections.Generic;
using Game.Features.OrbitMerge;
using HCGF.Analytics;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Monetization.Core.Revenue;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Runtime.Events;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    // Two local observers only. No external SDK or player data.
    internal sealed class EventLab : IEventLab
    {
        private readonly Func<EventLab, AnalyticsPipelineService> _create;
        private AnalyticsPipelineService _pipe;
        private readonly InMemoryBucketStore _memory = new InMemoryBucketStore();
        internal readonly StructEventBus Bus = new StructEventBus();
        private readonly LocalConsentService _memoryConsent;
        private readonly LocalConsentService _hostConsent;
        internal LocalConsentService Consent => _useHost ? _hostConsent : _memoryConsent;
        private readonly ISaveBucketStore _host;
        private bool _useHost;
        internal ISaveBucketStore Store => _useHost ? _host : _memory;
        internal string Scope => _useHost ? "sample.events.host.v1" : "sample.events";
        private int _attempts, _received, _batches, _fault;
        private bool _withdraw, _safe;
        private readonly IOperationTracer _trace;
        private readonly Func<EventLab, RevenueAttributionBridge> _bridge;
        private RevenueAttributionBridge _revenue;
        private int _ads, _purchases, _traceId;

        internal sealed class Attribution : IAttributionProvider
        {
            private readonly EventLab _lab;
            private readonly bool _first;
            public Attribution(EventLab lab, bool first) { _lab = lab; _first = first; }
            public void ReportAdRevenue(in AdRevenueInfo info)
            {
                if (!_first) _lab._ads++;
                else if (_lab._fault == 1) _lab.Consent.ApplyDecision(ConsentState.Denied);
            }
            public void ReportPurchaseRevenue(string productId, double amountUsd, string currencyCode, string transactionId)
            {
                if (!_first) _lab._purchases++;
                else if (_lab._fault == 2) _lab.Consent.ApplyDecision(ConsentState.Denied);
            }
        }

        public EventLab(ISaveBucketStore host, Func<LocalConsentService> consent, IOperationTracer trace,
            Func<EventLab, RevenueAttributionBridge> bridge, Func<EventLab, AnalyticsPipelineService> create)
        {
            _host = host;
            _memoryConsent = consent();
            _hostConsent = consent();
            _trace = trace;
            _bridge = bridge;
            _create = create;
        }

        private readonly struct RunEnd : ITypedAnalyticsEvent
        {
            public string EventName => "run_end";
            public AnalyticsProperty[] ToProperties() => new[]
            {
                new AnalyticsProperty("player_email", "synthetic"),
                new AnalyticsProperty("note", "sample@example.invalid"),
                new AnalyticsProperty("mode", "summit")
            };
        }

        internal sealed class First : IAnalyticsSink
        {
            private readonly EventLab _lab;
            public First(EventLab lab) => _lab = lab;
            public void Track(in AnalyticsEvent evt)
            {
                _lab._attempts++;
                if (_lab._withdraw) _lab.Consent.ApplyDecision(ConsentState.Denied);
                if (_lab._fault > 0) throw new InvalidOperationException("sample_first_unavailable");
            }
        }

        internal sealed class Second : IAnalyticsBatchSink
        {
            private readonly EventLab _lab;
            public Second(EventLab lab) => _lab = lab;
            public void Track(in AnalyticsEvent evt)
            {
                if (_lab._fault == 2) throw new InvalidOperationException("sample_second_unavailable");
                _lab._received++;
                _lab._safe &= evt.Properties.Count == 3 && evt.Properties[0].Value == "[REDACTED]" &&
                    evt.Properties[1].Value == "[REDACTED]" && evt.Properties[2].Value == "summit";
            }
            public void TrackBatch(IReadOnlyList<AnalyticsEvent> batch)
            {
                for (int i = 0; i < batch.Count; i++) Track(batch[i]);
                _lab._batches++;
            }
        }

        public string Stats => (_useHost ? "Host " : "") + $"Consent {(Consent.AllowsThirdPartySdks ? "On" : "Off")}   Queue {_pipe.BufferedCount}   A {_attempts}   B {_received}";
        public string Open() => Start(false);

        private string Start(bool host)
        {
            Dispose();
            _useHost = host;
            Consent.ApplyDecision(ConsentState.Unknown);
            _revenue = _bridge(this);
            if (!host) _memory.DeleteScope(Scope);
            _attempts = _received = _batches = _fault = 0;
            _safe = true;
            _pipe = _create(this);
            if (host) return Store.GetType().Name + "   Consent off";
            return "Local sinks A and B. Try Track, then Allow.";
        }

        private string Snapshot()
        {
            try
            {
                var data = Store.ReadSlotBytes(Scope, SaveBucket.ColdArchive, 0);
                int bytes = data?.Length ?? 0;
                if (_useHost && bytes > 0)
                {
                    const string expected = "run_end\tplayer_email=[REDACTED]\tnote=[REDACTED]\tmode=summit\n";
                    var raw = System.Text.Encoding.UTF8.GetString(data);
                    int headerEnd = raw.IndexOf('\n');
                    bool valid = headerEnd > 0 && raw.StartsWith("#consent=", StringComparison.Ordinal)
                        && long.TryParse(raw.Substring(9, headerEnd - 9), out long epoch) && epoch > 0
                        && raw.Length > headerEnd + 1 && raw.Substring(headerEnd + 1).Replace(expected, "").Length == 0;
                    return $"Stored {bytes} B   {(valid ? "Masked" : "Unexpected data")}   Errors {_pipe.StorageWriteFailures}";
                }
                return $"Stored {bytes} B   Write errors {_pipe.StorageWriteFailures}   Batches {_batches}";
            }
            catch (Exception) { return "Storage read failed"; }
        }

        public string Tap(int index)
        {
            switch (index)
            {
                case 0: Consent.ApplyDecision(ConsentState.GrantedNonPersonalized); return "Lab consent on";
                case 1: Consent.ApplyDecision(ConsentState.Denied); return Snapshot();
                case 2:
                    _pipe.IsOnline = true;
                    return _pipe.Track(new RunEnd()) ? "Typed event accepted" : "Track blocked";
                case 3: return _received == 0 ? "No event at B" : _safe ? "B: both masked, mode preserved" : "Check failed";
                case 4: _pipe.Track("Bad Name"); return "Schema rejected " + _pipe.RejectedSchemaEvents;
                case 5: _pipe.Track("retired"); return "Filtered " + _pipe.FilteredOutEvents;
                case 6:
                case 7:
                    _pipe.IsOnline = false;
                    for (int i = 0; i < (index == 6 ? 1 : 10); i++)
                        if (!_pipe.Track(new RunEnd())) return "Queue blocked";
                    return $"Offline   Dropped {_pipe.DroppedBufferedEvents}";
                case 8: Bus.Publish(new AppPauseEvent(true)); return Snapshot();
                case 9:
                    _pipe.Dispose();
                    _pipe = _create(this);
                    return "Cold queue. Send to load and flush.";
                case 10:
                    if (_useHost) return "FailIO requires memory mode";
                    _memory.NextWriteOutcome = BucketWriteOutcome.Failed;
                    try { Bus.Publish(new AppPauseEvent(true)); }
                    finally { _memory.NextWriteOutcome = BucketWriteOutcome.Succeeded; }
                    return Snapshot();
                case 11: Bus.Publish(new AppQuitEvent()); return Snapshot();
                case 12:
                    _fault = (_fault + 1) % 3;
                    return _fault == 1 ? "A fails" : _fault == 2 ? "A and B fail" : "Sinks healthy";
                case 13:
                    _pipe.IsOnline = true;
                    return $"Flushed {_pipe.FlushBuffered()}   Batches {_batches}";
                case 14:
                    if (!Consent.AllowsThirdPartySdks) return "Allow first";
                    _pipe.IsOnline = true;
                    int before = _received;
                    _withdraw = true;
                    try { _pipe.Track(new RunEnd()); }
                    finally { _withdraw = false; }
                    return $"A revoked consent. B received {_received - before}";
                case 16:
                    var id = OperationId.Compose("lab", (++_traceId).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    _trace.Record(id, "start");
                    _trace.Record(id, "finish", "Authorization: Bearer sampleOne, receiptToken=sampleTwo, stage=verified");
                    var entries = _trace.GetEntries(id);
                    bool safe = entries.Count == 2 && !entries[1].Detail.Contains("sample") && entries[1].Detail.Contains("stage=verified");
                    return safe ? "Trace 2 stages. Masked. Stage retained." : "Trace check failed";
                case 17:
                    _ads = _purchases = 0;
                    _revenue.ReportAdRevenue(new AdRevenueInfo("local", "demo", "lab", "reward", 0.01, "test"));
                    _revenue.ReportPurchaseRevenue("demo", 1, "USD", "synthetic");
                    return $"Revenue B: Ads {_ads}   IAP {_purchases}";
                case 15:
                    if (!_useHost) return Open();
                    Consent.ApplyDecision(ConsentState.Denied);
                    if (_pipe.StorageWriteFailures > 0) return Snapshot();
                    Start(true);
                    return Snapshot();
                case 18: return _host == null ? "Development only" : Start(!_useHost);
                case 19: return Snapshot();
                default: return "Unknown action";
            }
        }

        public void Dispose()
        {
            _pipe?.Dispose();
            _pipe = null;
        }
    }
}
