using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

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

    /// <summary>Extended commercial ad contract exposing FrozenQuote, Banner, Recovery, and LastTrace without breaking v1 IAdService.</summary>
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
