using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Economy
{
    public enum AssetAuthority : byte
    {
        Local = 0,
        Authoritative = 1
    }

    public readonly struct ItemAmount : IEquatable<ItemAmount>
    {
        public string ItemId { get; }
        public long Amount { get; }
        public AssetAuthority Authority { get; }

        public ItemAmount(string itemId, long amount, AssetAuthority authority = AssetAuthority.Local)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("ItemId is required.", nameof(itemId));
            if (amount <= 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive.");
            ItemId = itemId;
            Amount = amount;
            Authority = authority;
        }

        public bool Equals(ItemAmount other)
            => Amount == other.Amount && Authority == other.Authority &&
               string.Equals(ItemId ?? string.Empty, other.ItemId ?? string.Empty, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is ItemAmount other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ItemId ?? string.Empty, Amount, (int)Authority);
        public static bool operator ==(ItemAmount left, ItemAmount right) => left.Equals(right);
        public static bool operator !=(ItemAmount left, ItemAmount right) => !left.Equals(right);
    }

    public sealed class RewardSpec
    {
        public IReadOnlyList<ItemAmount> Items { get; }

        public RewardSpec(params ItemAmount[] items)
        {
            Items = items ?? Array.Empty<ItemAmount>();
        }

        public static RewardSpec Local(string itemId, long amount)
            => new RewardSpec(new ItemAmount(itemId, amount, AssetAuthority.Local));
    }

    public interface IRewardFulfillmentPort
    {
        OperationResult PrepareGrantLocal(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId);
    }

    /// <summary>
    /// Authoritative remote fulfillment port for server-owned assets (AssetAuthority.Authoritative, Ch 12.1).
    /// </summary>
    public interface IRemoteRewardFulfillmentPort
    {
        UniTask<OperationResult> FulfillAuthoritativeAsync(RewardSpec reward, string source, OperationId operationId, CancellationToken ct = default);
    }
}

namespace HCGF.Contracts.Commerce
{
    public enum ConsentState : byte
    {
        Unknown = 0,
        GrantedPersonalized = 1,
        GrantedNonPersonalized = 2,
        Denied = 3
    }

    public interface IConsentService
    {
        ConsentState CurrentState { get; }
        bool AllowsThirdPartySdks { get; }
        UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default);
    }

    public readonly struct AdRevenueInfo
    {
        public string MediationNetwork { get; }
        public string AdUnitId { get; }
        public string Placement { get; }
        public string Format { get; }
        public double RevenueUsd { get; }
        public string Precision { get; }

        public AdRevenueInfo(string mediationNetwork, string adUnitId, string placement, string format, double revenueUsd, string precision)
        {
            MediationNetwork = mediationNetwork ?? string.Empty;
            AdUnitId = adUnitId ?? string.Empty;
            Placement = placement ?? string.Empty;
            Format = format ?? string.Empty;
            RevenueUsd = revenueUsd;
            Precision = precision ?? string.Empty;
        }
    }

    public readonly struct AdDecisionStep
    {
        public string RuleName { get; }
        public bool Passed { get; }
        public string Detail { get; }

        public AdDecisionStep(string ruleName, bool passed, string detail)
        {
            RuleName = ruleName ?? string.Empty;
            Passed = passed;
            Detail = detail ?? string.Empty;
        }
    }

    public sealed class AdDecisionTrace
    {
        public string Opportunity { get; }
        public string Placement { get; }
        public string PolicyVersion { get; }
        public bool Allowed { get; }
        public IReadOnlyList<AdDecisionStep> Steps { get; }

        public AdDecisionTrace(string opportunity, string placement, string policyVersion, bool allowed, IReadOnlyList<AdDecisionStep> steps)
        {
            Opportunity = opportunity ?? string.Empty;
            Placement = placement ?? string.Empty;
            PolicyVersion = policyVersion ?? string.Empty;
            Allowed = allowed;
            Steps = steps ?? Array.Empty<AdDecisionStep>();
        }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IAdMediationProvider : ICapabilityReadiness
    {
        event Action<AdRevenueInfo> RevenueObserved;
        UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default);
        UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default);
    }

    public interface IAdService : ICapabilityReadiness
    {
        AdDecisionTrace EvaluateInterstitial(string opportunity, string placement);
        UniTask<OperationResult> TryShowInterstitialAsync(string opportunity, string placement, CancellationToken ct = default);
        UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, Func<ISaveBatch, bool> prepareLocalReward, CancellationToken ct = default);
    }

    /// <summary>Optional banner hook implemented by ad mediation providers supporting banner ads.</summary>
    public interface IBannerAdProvider
    {
        bool ShowBanner(string placement);
        void HideBanner();
    }

    /// <summary>Extended commercial ad contract exposing FrozenQuote, Banner, Recovery, and LastTrace without breaking M1 IAdService.</summary>
    public interface ICommercialAdService : IAdService
    {
        bool IsBannerVisible { get; }
        AdDecisionTrace LastDecisionTrace { get; }
        bool TryShowBanner(string placement = "banner_default");
        void HideBanner();
        UniTask<OperationResult> ShowQuotedRewardedAsync(
            string placement, OperationId operationId, string baseItemId, long baseAmount,
            int multiplierPercent = 100, long extraAmount = 0, CancellationToken ct = default);
        int RecoverPendingQuotes();
    }

    public enum PurchaseProtocolFamily : byte
    {
        ReceiptPull = 0,
        OrderPrecreatePushPoll = 1
    }

    public enum StorePaymentCapability : byte
    {
        DirectIap = 0,
        CustomerServiceRedirect = 1,
        Disabled = 2
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IPurchaseChannel : ICapabilityReadiness
    {
        string StoreId { get; }
        PurchaseProtocolFamily ProtocolFamily { get; }
        StorePaymentCapability PaymentCapability { get; }
        UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default);
        UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default);
    }

    public interface IEntitlementRevocationHandler
    {
        UniTask HandleRevocationAsync(string entitlementId, OperationId revocationId, CancellationToken ct = default);
    }

    public interface IPurchaseService : ICapabilityReadiness
    {
        StorePaymentCapability PaymentCapability { get; }
        UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default);
        UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default);
    }
}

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
        void ReportAdRevenue(in Commerce.AdRevenueInfo revenue);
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
