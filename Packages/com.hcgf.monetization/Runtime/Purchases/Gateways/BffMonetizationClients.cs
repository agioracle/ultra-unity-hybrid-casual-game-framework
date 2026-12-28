using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;

namespace HCGF.Monetization.Purchases.Gateways
{
    /// <summary>
    /// High-priority (Priority = 100) IProductCatalogSource fetching the redacted client-facing catalog
    /// from BFF GET /v1/monetization/catalog. When offline or when IHttpService is unavailable, ProductCatalog's
    /// per-source fault isolation preserves lower-priority local config table definitions cleanly.
    /// </summary>
    public sealed class BffProductCatalogSource : IProductCatalogSource
    {
        private readonly IHttpService _http;
        public int Priority { get; }

        public BffProductCatalogSource(IHttpService http, int priority = 100)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            Priority = priority;
        }

        public async UniTask<IReadOnlyList<ProductDefinition>> LoadProductsAsync(CancellationToken ct = default)
        {
            var resp = await _http.GetAsync("/v1/monetization/catalog", allowRetry: true, ct: ct);
            if (!resp.IsSuccess)
                throw new InvalidOperationException("bff_catalog_http_" + resp.StatusCode);

            var root = MiniJsonReader.ParseObject(resp.Body);
            var productObjs = root.GetObjects("products");
            var list = new List<ProductDefinition>(productObjs.Count);
            for (var i = 0; i < productObjs.Count; i++)
            {
                var p = productObjs[i];
                var pid = p.GetString("productId");
                if (string.IsNullOrWhiteSpace(pid)) continue;
                var kind = Enum.TryParse<ProductKind>(p.GetString("kind"), true, out var parsed)
                    ? parsed
                    : ProductKind.Consumable;
                var skus = p.GetStringMap("storeSkus");
                var price = p.GetDouble("fallbackPriceUsd");
                var cur = p.GetString("currency", "USD");
                list.Add(new ProductDefinition(pid, kind, skus, price, cur));
            }
            return list;
        }
    }

    /// <summary>
    /// Synchronizes server-side refund revocations (GET /v1/monetization/state) back into the local
    /// PurchaseService so offline App Store / Google Play refunds reliably revoke local entitlements
    /// (e.g., restoring Banner ads) and run local revocation handlers idempotently.
    /// </summary>
    public sealed class BffRevocationSyncService
    {
        private readonly IBffHttpClient _bff;
        private readonly IPlayerSession _session;
        private readonly IPurchaseService _purchases;

        public BffRevocationSyncService(IBffHttpClient bff, IPlayerSession session, IPurchaseService purchases)
        {
            _bff = bff ?? throw new ArgumentNullException(nameof(bff));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _purchases = purchases ?? throw new ArgumentNullException(nameof(purchases));
        }

        public async UniTask<OperationResult<int>> SyncServerRevocationsAsync(CancellationToken ct = default)
        {
            var owner = _session.Current;
            if (!owner.IsReady)
                return OperationResult<int>.Unavailable(ErrorCode.NotReady);

            var service = _purchases as Services.PurchaseService;
            var generation = service?.PurchaseGeneration;
            var resp = await _bff.GetAuthenticatedAsync(owner.Scope.StorageId, "/v1/monetization/state", allowRetry: true, ct: ct);
            if (resp.StatusCode == 409 &&
                string.Equals(MiniJsonReader.ParseObject(resp.Body).GetString("error"), "guest_already_migrated", StringComparison.Ordinal))
                return OperationResult<int>.Rejected(ErrorCode.OwnerChanged);
            if (!resp.IsSuccess)
                return OperationResult<int>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.IsCurrent(owner))
                return OperationResult<int>.PendingRecovery(ErrorCode.OwnerChanged);

            if (generation != service?.PurchaseGeneration)
                return OperationResult<int>.PendingRecovery(ErrorCode.Busy);
            var root = MiniJsonReader.ParseObject(resp.Body);
            if (!string.Equals(root.GetString("scopeId"), owner.Scope.StorageId, StringComparison.Ordinal) ||
                !root.TryGetStringArray("entitlements", out var active) ||
                !root.TryGetObjectArray("revocations", out var revObjs))
                return OperationResult<int>.Rejected(ErrorCode.VerificationFailed);
            var retained = new HashSet<string>(active, StringComparer.Ordinal);
            var applied = 0;
            for (var i = 0; i < revObjs.Count; i++)
            {
                if (ct.IsCancellationRequested) return OperationResult<int>.Cancelled();
                if (!_session.IsCurrent(owner))
                    return OperationResult<int>.PendingRecovery(ErrorCode.OwnerChanged, applied);
                if (generation != service?.PurchaseGeneration)
                    return OperationResult<int>.PendingRecovery(ErrorCode.Busy, applied);
                var r = revObjs[i];
                var revId = r.GetString("revocationId");
                // Receipt-pull orders keep their client ID. Push orders use the server ID.
                var orderId = r.GetString("clientOrderId");
                if (string.IsNullOrWhiteSpace(orderId)) orderId = r.GetString("orderId");
                var entId = r.GetString("entitlementId");
                if (string.IsNullOrWhiteSpace(revId) ||
                    (string.IsNullOrWhiteSpace(entId) && string.IsNullOrWhiteSpace(orderId)))
                    return OperationResult<int>.Rejected(ErrorCode.InvalidArgument);
                if (!OperationId.TryParse(revId, out var opId))
                    return OperationResult<int>.Rejected(ErrorCode.InvalidArgument);

                // Never infer cancellation from an empty grant list.
                var status = r.GetString("orderStatus");
                var cancelled = status == "CANCELLED";
                if (!cancelled && status != "REFUNDED")
                    return OperationResult<int>.Rejected(ErrorCode.VerificationFailed);
                if (cancelled && (r.ContainsKey("clientOrderId") || r.ContainsKey("entitlementId") || r.ContainsKey("localPaid")))
                    return OperationResult<int>.Rejected(ErrorCode.VerificationFailed);

                RewardSpec localPaid = null;
                if (r.ContainsKey("localPaid"))
                {
                    if (!r.TryGetObjectArray("localPaid", out var grants) || grants.Count == 0)
                        return OperationResult<int>.Rejected(ErrorCode.InvalidArgument);
                    var items = new ItemAmount[grants.Count];
                    for (int j = 0; j < grants.Count; j++)
                    {
                        var grant = grants[j];
                        var item = grant.GetString("itemId");
                        if (string.IsNullOrWhiteSpace(item) || !grant.TryGetInt64("amount", out var amount) || amount <= 0 ||
                            !string.Equals(grant.GetString("authority"), "Local", StringComparison.OrdinalIgnoreCase) ||
                            !string.Equals(grant.GetString("origin"), "Paid", StringComparison.OrdinalIgnoreCase))
                            return OperationResult<int>.Rejected(ErrorCode.InvalidArgument);
                        items[j] = new ItemAmount(item, amount, AssetAuthority.Local, CurrencyOrigin.Paid);
                    }
                    localPaid = new RewardSpec(items);
                }

                // Historical refunds still reverse that order's paid items. They must not
                // revoke the same entitlement held by a later paid order in this snapshot.
                if (retained.Contains(entId)) entId = null;
                var context = cancelled
                    ? EntitlementRevocationContext.UnpaidCancellation(opId, orderId)
                    : new EntitlementRevocationContext(entId, opId, orderId, localPaid);
                var res = await _purchases.ProcessRefundAsync(context, ct);
                if (!_session.IsCurrent(owner))
                    return OperationResult<int>.PendingRecovery(ErrorCode.OwnerChanged, applied);
                if (!res.Succeeded)
                    return new OperationResult<int>(res.Status, applied, res.Reason, res.Receipt);
                applied++;
            }
            return OperationResult<int>.Completed(applied);
        }
    }

    /// <summary>
    /// Stage2 CommercialReady boot step that pulls server refund revocations when IBffHttpClient is installed.
    /// Degrades gracefully when offline or when running without a BFF.
    /// </summary>
    public sealed class BffRevocationSyncBootStep : IDependentBootStep
    {
        private readonly BffRevocationSyncService _sync;

        public string StepId => "hcgf.monetization.revocations";
        public IReadOnlyList<string> DependsOn { get; } = new[] { "hcgf.monetization.catalog" };
        public string Description => "Sync Server Refund Revocations";
        public BootStage Stage => BootStage.Stage2_CommercialReady;
        public int Order => 20;
        public bool RequiresPrivacyConsent => false;
        public bool AllowDegradedFailure => true;

        public BffRevocationSyncBootStep(BffRevocationSyncService sync) => _sync = sync;

        public async UniTask ExecuteAsync(CancellationToken ct)
        {
            if (_sync != null)
                await _sync.SyncServerRevocationsAsync(ct);
        }
    }
}
