using System;
using System.Buffers;
using HCGF.Contracts.Save;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Monetization
{
    // ── Entitlements ────────────────────────────────────────────────────────

    /// <summary>Read-only entitlement query contract decoupling Ads, UI, and Gameplay from Purchase ledgers.</summary>
    public interface IEntitlementQuery
    {
        bool HasEntitlement(string entitlementId);
        IReadOnlyCollection<string> ActiveEntitlements { get; }
        event Action<string, bool> EntitlementChanged;
        event Action EntitlementsReloaded;
    }

    public readonly struct EntitlementRevocationContext
    {
        public string EntitlementId { get; }
        public string OrderId { get; }
        public OperationId RevocationId { get; }

        public RewardSpec LocalPaid { get; }

        public EntitlementRevocationContext(string entitlementId, OperationId revocationId, string orderId = null)
            : this(entitlementId, revocationId, orderId, null) { }

        public EntitlementRevocationContext(string entitlementId, OperationId revocationId, string orderId, RewardSpec localPaid)
            : this(entitlementId, revocationId, orderId, localPaid, false) { }

        public bool IsUnpaidCancellation { get; }

        public static EntitlementRevocationContext UnpaidCancellation(OperationId revocationId, string orderId)
            => new EntitlementRevocationContext(null, revocationId, orderId, null, true);

        private EntitlementRevocationContext(string entitlementId, OperationId revocationId, string orderId, RewardSpec localPaid, bool cancelled)
        {
            IsUnpaidCancellation = cancelled;
            LocalPaid = localPaid;
            EntitlementId = entitlementId ?? string.Empty;
            RevocationId = revocationId;
            OrderId = orderId ?? string.Empty;
        }
    }

    public interface IEntitlementRevocationHandler
    {
        UniTask HandleRevocationAsync(EntitlementRevocationContext context, CancellationToken ct = default);
    }

    // ── Advertising (IAA) ───────────────────────────────────────────────────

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

    public readonly struct AdPlacementContext
    {
        public string Opportunity { get; }
        public string Placement { get; }
        public int? PlayerLevel { get; }
        public bool? TutorialCompleted { get; }

        public AdPlacementContext(string opportunity, string placement, int? playerLevel = null, bool? tutorialCompleted = null)
        {
            Opportunity = opportunity ?? string.Empty;
            Placement = placement ?? string.Empty;
            PlayerLevel = playerLevel;
            TutorialCompleted = tutorialCompleted;
        }
    }

    /// <summary>Pull-based gameplay progression context for ad policy evaluation (replaces mutable fields on AdService).</summary>
    public interface IAdContextProvider
    {
        int PlayerLevel { get; }
        bool TutorialCompleted { get; }
    }

    public readonly struct AdPolicyEvaluationInput
    {
        public AdPlacementContext Placement { get; }
        public string PolicyVersion { get; }
        public int PlayerLevel { get; }
        public bool TutorialCompleted { get; }
        public bool IsShowingAd { get; }
        public long MonotonicNowMs { get; }
        public long UtcNowMs { get; }

        public AdPolicyEvaluationInput(
            AdPlacementContext placement,
            string policyVersion,
            int playerLevel,
            bool tutorialCompleted,
            bool isShowingAd,
            long monotonicNowMs,
            long utcNowMs)
        {
            Placement = placement;
            PolicyVersion = policyVersion ?? "policy-v1";
            PlayerLevel = playerLevel;
            TutorialCompleted = tutorialCompleted;
            IsShowingAd = isShowingAd;
            MonotonicNowMs = monotonicNowMs;
            UtcNowMs = utcNowMs;
        }
    }

    public interface IAdPolicyRule
    {
        string RuleName { get; }
        int Order { get; }
        AdDecisionStep Evaluate(in AdPolicyEvaluationInput input);
    }

    public readonly struct RewardedAdRequest
    {
        public string Placement { get; }
        public OperationId OperationId { get; }
        public RewardSpec BaseReward { get; }
        public int MultiplierPercent { get; }
        public RewardSpec BonusReward { get; }

        public RewardedAdRequest(
            string placement,
            OperationId operationId,
            RewardSpec baseReward,
            int multiplierPercent = 100,
            RewardSpec bonusReward = null)
        {
            Placement = placement ?? string.Empty;
            OperationId = operationId;
            BaseReward = baseReward;
            MultiplierPercent = multiplierPercent <= 0 ? 100 : multiplierPercent;
            BonusReward = bonusReward;
        }

        public static RewardedAdRequest Single(
            string placement,
            OperationId operationId,
            string itemId,
            long baseAmount,
            int multiplierPercent = 100,
            long extraAmount = 0)
        {
            var baseReward = !string.IsNullOrWhiteSpace(itemId) && baseAmount > 0
                ? RewardSpec.Local(itemId, baseAmount)
                : null;
            var bonusReward = !string.IsNullOrWhiteSpace(itemId) && extraAmount > 0
                ? RewardSpec.Local(itemId, extraAmount)
                : null;
            return new RewardedAdRequest(placement, operationId, baseReward, multiplierPercent, bonusReward);
        }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IAdMediationProvider : ICapabilityReadiness
    {
        event Action<AdRevenueInfo> RevenueObserved;
        UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default);
        UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default);
    }

    /// <summary>Optional banner hook implemented by ad mediation providers supporting banner ads.</summary>
    public interface IBannerAdProvider
    {
        bool ShowBanner(string placement);
        void HideBanner();
    }

    public interface IInterstitialAdService : ICapabilityReadiness
    {
        AdDecisionTrace LastDecisionTrace { get; }
        AdDecisionTrace Evaluate(in AdPlacementContext context);
        UniTask<OperationResult> TryShowAsync(AdPlacementContext context, CancellationToken ct = default);
    }

    public interface IRewardedAdService : ICapabilityReadiness
    {
        UniTask<OperationResult> ShowQuotedAsync(RewardedAdRequest request, CancellationToken ct = default);
        int RecoverPendingQuotes();
    }

    public interface IBannerAdService
    {
        bool IsVisible { get; }
        bool TryShow(string placement = "banner_default");
        void Hide();
    }

    /// <summary>Unified thin ad facade delegating to Interstitial, Rewarded, and Banner services.</summary>
    public interface IAdService : ICapabilityReadiness
    {
        IInterstitialAdService Interstitial { get; }
        IRewardedAdService Rewarded { get; }
        IBannerAdService Banner { get; }
    }

    /// <summary>
    /// L0 business-facing advertising facade covering 80% of IAA scenarios with 1-line calls
    /// while automatically enforcing frozen quotes, two-phase idempotent fulfillment,
    /// fail-closed privacy consent, and the 12-rule AdPolicyPipeline.
    /// </summary>
    public interface IAds
    {
        bool IsRewardedReady { get; }
        bool IsInterstitialReady { get; }
        bool IsBannerVisible { get; }
        UniTask<OperationResult> ShowRewardedAsync(string placement, RewardSpec reward = null, CancellationToken ct = default);
        UniTask<OperationResult> TryShowInterstitialAsync(string placement, string opportunity = null, CancellationToken ct = default);
        bool ShowBanner(string placement = "banner_default");
        void HideBanner();
        IAdService Advanced { get; }
    }

    // ── Purchases (IAP) ─────────────────────────────────────────────────────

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

    public enum ProductKind : byte
    {
        Consumable = 0,
        NonConsumable = 1,
        Subscription = 2
    }

    public enum PurchaseOrderState : byte
    {
        Created = 0,
        IntentPersisted = 1,
        Dispatched = 2,
        StorePending = 3,
        Verified = 4,
        Fulfilled = 5,
        Confirmed = 6,
        Completed = 7,
        Cancelled = 8,
        Refunded = 9
    }

    public sealed class ProductDefinition
    {
        public string ProductId { get; }
        public ProductKind Kind { get; }
        public IReadOnlyDictionary<string, string> StoreSkus { get; }
        public double FallbackPriceUsd { get; }
        public string CurrencyCode { get; }

        public ProductDefinition(
            string productId,
            ProductKind kind = ProductKind.Consumable,
            IReadOnlyDictionary<string, string> storeSkus = null,
            double fallbackPriceUsd = 0.0,
            string currencyCode = "USD")
        {
            ProductId = productId ?? string.Empty;
            Kind = kind;
            StoreSkus = storeSkus ?? new Dictionary<string, string>(StringComparer.Ordinal);
            FallbackPriceUsd = fallbackPriceUsd;
            CurrencyCode = string.IsNullOrWhiteSpace(currencyCode) ? "USD" : currencyCode;
        }

        public string ResolveStoreSku(string storeId)
        {
            if (!string.IsNullOrWhiteSpace(storeId) &&
                StoreSkus != null &&
                StoreSkus.TryGetValue(storeId, out var sku) &&
                !string.IsNullOrWhiteSpace(sku))
            {
                return sku;
            }
            return ProductId;
        }
    }

    /// <summary>
    /// Store-native product metadata queried from App Store / Google Play (localized price, currency, availability).
    /// MiniGame channels without a client store metadata API do not need to supply this; ProductCatalog falls back cleanly.
    /// </summary>
    public readonly struct StoreProductMetadata
    {
        public string StoreSku { get; }
        public string LocalizedPriceString { get; }
        public double PriceAmount { get; }
        public string CurrencyCode { get; }
        public string LocalizedTitle { get; }
        public string LocalizedDescription { get; }
        public bool IsAvailable { get; }

        public StoreProductMetadata(
            string storeSku,
            string localizedPriceString,
            double priceAmount,
            string currencyCode,
            string localizedTitle = null,
            string localizedDescription = null,
            bool isAvailable = true)
        {
            StoreSku = storeSku ?? string.Empty;
            LocalizedPriceString = localizedPriceString ?? string.Empty;
            PriceAmount = priceAmount;
            CurrencyCode = string.IsNullOrWhiteSpace(currencyCode) ? "USD" : currencyCode;
            LocalizedTitle = localizedTitle ?? string.Empty;
            LocalizedDescription = localizedDescription ?? string.Empty;
            IsAvailable = isAvailable;
        }
    }

    /// <summary>
    /// Unified UI display model merging ProductDefinition with optional store-hydrated metadata.
    /// Guarantees zero platform #if branches in game UI across App Store, Google Play, WeChat, and Douyin.
    /// </summary>
    public readonly struct ProductDisplayInfo
    {
        public string ProductId { get; }
        public string StoreSku { get; }
        public ProductKind Kind { get; }
        public string DisplayPrice { get; }
        public double PriceAmount { get; }
        public string CurrencyCode { get; }
        public string LocalizedTitle { get; }
        public string LocalizedDescription { get; }
        public bool IsStoreHydrated { get; }
        public bool IsAvailable { get; }

        public ProductDisplayInfo(
            string productId,
            string storeSku,
            ProductKind kind,
            string displayPrice,
            double priceAmount,
            string currencyCode,
            string localizedTitle,
            string localizedDescription,
            bool isStoreHydrated,
            bool isAvailable)
        {
            ProductId = productId ?? string.Empty;
            StoreSku = storeSku ?? string.Empty;
            Kind = kind;
            DisplayPrice = displayPrice ?? string.Empty;
            PriceAmount = priceAmount;
            CurrencyCode = string.IsNullOrWhiteSpace(currencyCode) ? "USD" : currencyCode;
            LocalizedTitle = localizedTitle ?? string.Empty;
            LocalizedDescription = localizedDescription ?? string.Empty;
            IsStoreHydrated = isStoreHydrated;
            IsAvailable = isAvailable;
        }
    }

    /// <summary>
    /// Pluggable product catalog data source (e.g., exported config table, BFF /v1/shop/catalog, or remote offers).
    /// Multiple sources are applied in ascending Priority order so higher-priority dynamic sources override static fallbacks.
    /// </summary>
    [HcgfCapability(ProviderCardinality.Multiple)]
    public interface IProductCatalogSource
    {
        int Priority { get; }
        UniTask<IReadOnlyList<ProductDefinition>> LoadProductsAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Optional store-native product metadata query capability (Apple StoreKit / Google Play Billing).
    /// MiniGame channels (WeChat Midas / Douyin) do not need to implement this.
    /// </summary>
    public interface IStoreProductMetadataProvider
    {
        string StoreId { get; }
        UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>> FetchProductsAsync(
            IReadOnlyList<string> storeSkus,
            CancellationToken ct = default);
    }

    public interface IProductCatalog
    {
        bool RequireRegisteredProducts { get; }
        event Action CatalogUpdated;
        bool TryGetProduct(string productId, out ProductDefinition definition);
        IReadOnlyCollection<ProductDefinition> AllProducts { get; }
        bool TryGetStoreMetadata(string productId, out StoreProductMetadata metadata);
        ProductDisplayInfo GetDisplayInfo(string productId);
        UniTask<OperationResult> SyncFromSourcesAsync(CancellationToken ct = default);
        UniTask<OperationResult> RefreshStoreMetadataAsync(CancellationToken ct = default);
    }

    /// <summary>Paid orders carry the full frozen receipt. The verifier must have already
    /// settled Authoritative items. Purchase processing delivers only Local items.</summary>
    public sealed class VerifiedOrderGrant
    {
        public string OrderId { get; set; }
        public string EntitlementId { get; set; }
        public RewardSpec Rewards { get; set; }
        public bool IsPendingServerPush { get; set; }
        public double PriceUsd { get; set; }
        public string CurrencyCode { get; set; } = "USD";
    }

    /// <summary>Optional side-effect-free SKU check before reserving an order. Never gates recovery.</summary>
    public interface IStoreCheckoutPreflight
    {
        CapabilityReadiness CheckCheckout(string storeSku);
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

    /// <summary>
    /// Optional additive store query interface allowing Family A (ReceiptPull) channels to reconcile
    /// interrupted orders that lack a persisted StoreToken.
    /// Return Completed(storeToken) when found, Completed(null/empty) when the store confirms no pending
    /// transaction exists, or Unavailable/PendingRecovery when the store cannot be reached.
    /// </summary>
    public interface IStorePendingTransactionQuery
    {
        UniTask<OperationResult<string>> TryQueryPendingReceiptAsync(string productId, string storeSku, string orderId, CancellationToken ct = default);
    }

    /// <summary>
    /// Optional additive gateway interface allowing Family B (OrderPrecreatePushPoll) recovery to query
    /// whether a local idempotency reservation key actually created a server order.
    /// Return Completed(orderId) when created, Rejected(NotFound) when confirmed never created,
    /// or Unavailable/PendingRecovery on transient failures.
    /// </summary>
    public interface IOrderReservationQuery
    {
        UniTask<OperationResult<string>> LookupReservationAsync(string ownerStorageId, string idempotencyKey, string productId, string storeId, CancellationToken ct = default);
    }

    /// <summary>
    /// Optional additive recovery surface implemented by PurchaseService so interrupted Family A orders
    /// can attach late receipts and unverified/abandoned orders can converge cleanly without wedging migration.
    /// </summary>
    public interface IPurchaseOrderRecoveryService
    {
        UniTask<OperationResult> AttachRecoveredReceiptAsync(string orderId, string storeTransactionToken, CancellationToken ct = default);
        UniTask<OperationResult> AbandonUnverifiedOrderAsync(string orderId, CancellationToken ct = default);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IPurchaseVerificationGateway
    {
        /// <summary>Replay the same owner/store/product/request key without creating a second order. Only return an undispatched PENDING order.</summary>
        UniTask<OperationResult<string>> PrecreateOrderAsync(string ownerStorageId, string productId, string storeId, string idempotencyKey, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string ownerStorageId, string orderId, string productId, string storeId, string storeToken, CancellationToken ct);
        UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string ownerStorageId, string orderId, CancellationToken ct);
    }

    public sealed class PendingPurchaseOrder
    {
        public string OrderId { get; set; }
        public string ProductId { get; set; }
        public string StoreId { get; set; }
        public string OwnerStorageId { get; set; }
        public PurchaseProtocolFamily ProtocolFamily { get; set; }
        public string StoreToken { get; set; }
        public PurchaseOrderState State { get; set; } = PurchaseOrderState.Created;
        public bool Verified { get; set; }
        public bool Acknowledged { get; set; }
        public double PriceUsd { get; set; }
        public string CurrencyCode { get; set; } = "USD";

        public PendingPurchaseOrder Copy() => (PendingPurchaseOrder)MemberwiseClone();

        public PurchaseOrderSnapshot ToSnapshot()
            => new PurchaseOrderSnapshot(OrderId, ProductId, StoreId, State, Verified, Acknowledged);

        public const string LedgerKey = "hcgf.monetization.pending_orders";
        public bool IsTerminal => Acknowledged || State == PurchaseOrderState.Completed ||
            State == PurchaseOrderState.Cancelled || State == PurchaseOrderState.Refunded;

        public void WriteTo(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteString(w, OrderId);
            SaveBinaryIO.WriteString(w, ProductId);
            SaveBinaryIO.WriteString(w, OwnerStorageId);
            SaveBinaryIO.WriteByte(w, (byte)ProtocolFamily);
            SaveBinaryIO.WriteString(w, StoreToken);
            SaveBinaryIO.WriteBool(w, Verified);
            SaveBinaryIO.WriteBool(w, Acknowledged);
            SaveBinaryIO.WriteByte(w, (byte)State);
            SaveBinaryIO.WriteString(w, StoreId ?? string.Empty);
            SaveBinaryIO.WriteString(w, CurrencyCode ?? "USD");
            SaveBinaryIO.WriteInt64(w, BitConverter.DoubleToInt64Bits(PriceUsd));
        }

        /// <summary>Shared lossless ledger reader for purchase recovery and guest migration preflight.</summary>
        public static bool TryReadLedger(ReadOnlySpan<byte> p, int schemaVersion, List<PendingPurchaseOrder> orders)
        {
            if (orders == null || schemaVersion != 1) return false;
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return false;
            var parsed = new List<PendingPurchaseOrder>(count);
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var oid)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var pid)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var owner)) return false;
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var fam)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var tok)) return false;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var ver)) return false;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var ack)) return false;
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var stByte)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var sid)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var cur)) return false;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var bits)) return false;

                if (fam > (byte)PurchaseProtocolFamily.OrderPrecreatePushPoll) return false;
                if (stByte > (byte)PurchaseOrderState.Refunded) return false;
                parsed.Add(new PendingPurchaseOrder
                {
                    OrderId = oid,
                    ProductId = pid,
                    StoreId = sid,
                    OwnerStorageId = owner,
                    ProtocolFamily = (PurchaseProtocolFamily)fam,
                    StoreToken = tok,
                    Verified = ver,
                    Acknowledged = ack,
                    State = (PurchaseOrderState)stByte,
                    PriceUsd = BitConverter.Int64BitsToDouble(bits),
                    CurrencyCode = string.IsNullOrEmpty(cur) ? "USD" : cur
                });
            }
            if (off != p.Length) return false;
            orders.AddRange(parsed);
            return true;
        }
    }

    public readonly struct PurchaseOrderSnapshot
    {
        public string OrderId { get; }
        public string ProductId { get; }
        public string StoreId { get; }
        public PurchaseOrderState State { get; }
        public bool Verified { get; }
        public bool Acknowledged { get; }

        public PurchaseOrderSnapshot(string orderId, string productId, string storeId, PurchaseOrderState state, bool verified, bool acknowledged)
        {
            OrderId = orderId ?? string.Empty;
            ProductId = productId ?? string.Empty;
            StoreId = storeId ?? string.Empty;
            State = state;
            Verified = verified;
            Acknowledged = acknowledged;
        }
    }

    public interface IPurchaseOrderQuery
    {
        bool TryGetOrder(string orderId, out PurchaseOrderSnapshot snapshot);
        IReadOnlyList<PurchaseOrderSnapshot> GetPendingOrders();
    }

    public interface IPurchaseService : ICapabilityReadiness
    {
        StorePaymentCapability PaymentCapability { get; }
        UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default);
        UniTask<OperationResult> RecoverPendingAsync(CancellationToken ct = default);
        UniTask<OperationResult> ProcessRefundAsync(EntitlementRevocationContext revocation, CancellationToken ct = default);
    }

    /// <summary>
    /// L0 business-facing IAP &amp; entitlement facade unifying catalog queries, checkout,
    /// restore/recovery, and entitlement checks behind a single intuitive contract.
    /// </summary>
    public interface IStore
    {
        bool CanPurchase { get; }
        StorePaymentCapability PaymentCapability { get; }
        IReadOnlyCollection<ProductDefinition> AllProducts { get; }
        ProductDisplayInfo GetProduct(string productId);
        bool HasEntitlement(string entitlementId);
        event Action<string, bool> EntitlementChanged;
        UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default);
        UniTask<OperationResult> RestoreAsync(CancellationToken ct = default);
        IPurchaseService Advanced { get; }
    }

    // ── Monetization Opportunities ──────────────────────────────────────────

    public enum OfferOptionKind : byte
    {
        Free = 0,
        RewardedAd = 1,
        SoftCurrency = 2,
        HardCurrency = 3,
        IapProduct = 4
    }

    public sealed class OpportunityOption
    {
        public string OptionId { get; }
        public OfferOptionKind Kind { get; }
        public string PlacementOrProductId { get; }
        public string CostItemId { get; }
        public long CostAmount { get; }
        public SpendOrder CostSpendOrder { get; }
        public RewardSpec Reward { get; }

        public OpportunityOption(
            string optionId,
            OfferOptionKind kind,
            string placementOrProductId,
            RewardSpec reward = null,
            string costItemId = null,
            long costAmount = 0,
            SpendOrder costSpendOrder = SpendOrder.FreeFirst)
        {
            OptionId = optionId ?? string.Empty;
            Kind = kind;
            PlacementOrProductId = placementOrProductId ?? string.Empty;
            Reward = reward;
            CostItemId = costItemId ?? string.Empty;
            CostAmount = costAmount;
            CostSpendOrder = costSpendOrder;
        }
    }

    public readonly struct OpportunityRequest
    {
        public string OpportunityId { get; }
        public int PlayerLevel { get; }

        public OpportunityRequest(string opportunityId, int playerLevel = 1)
        {
            OpportunityId = opportunityId ?? string.Empty;
            PlayerLevel = playerLevel;
        }
    }

    public sealed class OpportunityContext
    {
        public string OpportunityId { get; set; }
        public int PlayerLevel { get; set; }
        public bool HasNoAdsEntitlement { get; set; }
        public bool AdReady { get; set; }
        public bool IapReady { get; set; }
        public Func<string, long> GetBalance { get; set; }
        public Func<string, DualBalance> GetDualBalance { get; set; }
    }

    public readonly struct EvaluatedOption
    {
        public OpportunityOption Option { get; }
        public bool Eligible { get; }
        public string Reason { get; }

        public EvaluatedOption(OpportunityOption option, bool eligible, string reason)
        {
            Option = option;
            Eligible = eligible;
            Reason = reason ?? string.Empty;
        }
    }

    public interface IOpportunityEligibilityRule
    {
        string RuleName { get; }
        bool IsEligible(OpportunityContext ctx, OpportunityOption option, out string reason);
    }

    public interface IOpportunityExecutionStrategy
    {
        OfferOptionKind SupportedKind { get; }
        UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default);
    }

    public interface IMonetizationOpportunityService
    {
        IReadOnlyList<EvaluatedOption> Evaluate(OpportunityRequest request, IReadOnlyList<OpportunityOption> candidates);
        IReadOnlyList<EvaluatedOption> Evaluate(OpportunityContext context, IReadOnlyList<OpportunityOption> candidates);
        UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default);
    }
}
