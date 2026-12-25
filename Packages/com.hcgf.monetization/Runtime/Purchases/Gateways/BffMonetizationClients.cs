using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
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

            var resp = await _bff.GetAuthenticatedAsync(owner.Scope.StorageId, "/v1/monetization/state", allowRetry: true, ct: ct);
            if (!resp.IsSuccess)
                return OperationResult<int>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.IsCurrent(owner))
                return OperationResult<int>.PendingRecovery(ErrorCode.OwnerChanged);

            var root = MiniJsonReader.ParseObject(resp.Body);
            var revObjs = root.GetObjects("revocations");
            var applied = 0;
            for (var i = 0; i < revObjs.Count; i++)
            {
                var r = revObjs[i];
                var revId = r.GetString("revocationId");
                var orderId = r.GetString("orderId");
                var entId = r.GetString("entitlementId");
                if (string.IsNullOrWhiteSpace(revId) ||
                    (string.IsNullOrWhiteSpace(entId) && string.IsNullOrWhiteSpace(orderId)))
                    continue;

                if (!OperationId.TryParse(revId, out var opId))
                    opId = OperationId.Compose("srv_rev", revId);

                var res = await _purchases.ProcessRefundAsync(new EntitlementRevocationContext(entId, opId, orderId), ct);
                if (res.Succeeded) applied++;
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
