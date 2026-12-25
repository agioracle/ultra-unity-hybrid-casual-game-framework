using System.Collections.Generic;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;

namespace HCGF.Contracts.Analytics
{
    public readonly struct AnalyticsProperty
    {
        public string Key { get; }
        public string Value { get; }

        public AnalyticsProperty(string key, string value)
        {
            Key = key ?? string.Empty;
            Value = value ?? string.Empty;
        }
    }

    public readonly struct AnalyticsEvent
    {
        public string Name { get; }
        public IReadOnlyList<AnalyticsProperty> Properties { get; }

        public AnalyticsEvent(string name, IReadOnlyList<AnalyticsProperty> properties = null)
        {
            Name = name ?? string.Empty;
            Properties = properties;
        }
    }

    [HcgfCapability(ProviderCardinality.Multiple)]
    public interface IAnalyticsSink
    {
        void Track(in AnalyticsEvent evt);
    }

    /// <summary>Optional batch submission sink for high-throughput or offline-flushed analytics.</summary>
    public interface IAnalyticsBatchSink : IAnalyticsSink
    {
        void TrackBatch(IReadOnlyList<AnalyticsEvent> batch);
    }

    /// <summary>Typed game analytics event (Ch 16.1: _analytics.Track(in myEvent)).</summary>
    public interface ITypedAnalyticsEvent
    {
        string EventName { get; }
        AnalyticsProperty[] ToProperties();
    }

    /// <summary>Contract-layer analytics service injectable into L1 Game.Features.</summary>
    public interface IAnalyticsService
    {
        bool Track(string eventName, params AnalyticsProperty[] properties);
        bool Track<TEvent>(in TEvent typedEvent) where TEvent : struct, ITypedAnalyticsEvent;
        int FlushBuffered();
    }

    [HcgfCapability(ProviderCardinality.Multiple)]
    public interface IAttributionProvider
    {
        void ReportAdRevenue(in Monetization.AdRevenueInfo revenue);
        void ReportPurchaseRevenue(string productId, double amountUsd, string currencyCode, string transactionId);
    }

    public readonly struct OperationTraceEntry
    {
        public string OperationId { get; }
        public string Stage { get; }
        public string Detail { get; }
        public long TimestampUtcMs { get; }

        public OperationTraceEntry(string operationId, string stage, string detail, long timestampUtcMs)
        {
            OperationId = operationId ?? string.Empty;
            Stage = stage ?? string.Empty;
            Detail = detail ?? string.Empty;
            TimestampUtcMs = timestampUtcMs;
        }
    }

    /// <summary>
    /// Bounded, PII-free operation-level timeline tracer correlating save, ad, IAP, and UI phases by OperationId.
    /// </summary>
    public interface IOperationTracer
    {
        void Record(OperationId operationId, string stage, string detail = null);
        IReadOnlyList<OperationTraceEntry> GetEntries(OperationId operationId);
        IReadOnlyList<OperationTraceEntry> GetRecent(int maxCount = 64);
    }
}
