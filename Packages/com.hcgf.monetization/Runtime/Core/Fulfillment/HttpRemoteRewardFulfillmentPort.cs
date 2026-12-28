using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Network;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;

namespace HCGF.Monetization.Core.Fulfillment
{
    /// <summary>
    /// HTTP implementation of IRemoteRewardFulfillmentPort targeting POST /v1/monetization/rewards/fulfill
    /// over IBffHttpClient. Idempotent by operationId and fault-classified (terminal 4xx vs retryable 5xx/network).
    /// </summary>
    public sealed class HttpRemoteRewardFulfillmentPort : IRemoteRewardFulfillmentPort
    {
        private readonly IBffHttpClient _bff;
        private readonly IPlayerSession _session;
        private readonly Func<OperationId, string, string> _proofProvider;

        public HttpRemoteRewardFulfillmentPort(
            IBffHttpClient bff,
            IPlayerSession session,
            Func<OperationId, string, string> proofProvider = null)
        {
            _bff = bff ?? throw new ArgumentNullException(nameof(bff));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _proofProvider = proofProvider;
        }

        public async UniTask<OperationResult> FulfillAuthoritativeAsync(
            RewardSpec authoritativeItems,
            string source,
            OperationId operationId,
            CancellationToken ct = default)
        {
            if (!operationId.IsValid || authoritativeItems == null || authoritativeItems.Items.Count == 0)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            var snap = _session.Current;
            if (!snap.IsReady)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var proof = _proofProvider != null ? _proofProvider(operationId, source) : string.Empty;
            var sb = new StringBuilder(192);
            sb.Append("{\"operationId\":\"").Append(MiniJsonReader.EscapeString(operationId.Value))
              .Append("\",\"source\":\"").Append(MiniJsonReader.EscapeString(source ?? string.Empty))
              .Append("\",\"verificationProof\":\"").Append(MiniJsonReader.EscapeString(proof ?? string.Empty))
              .Append("\",\"grants\":[");
            for (var i = 0; i < authoritativeItems.Items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var it = authoritativeItems.Items[i];
                if (it.Authority != AssetAuthority.Authoritative || string.IsNullOrWhiteSpace(it.ItemId) || it.Amount <= 0 ||
                    (it.Origin != CurrencyOrigin.Free && it.Origin != CurrencyOrigin.Paid))
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);
                sb.Append("{\"itemId\":\"").Append(MiniJsonReader.EscapeString(it.ItemId))
                  .Append("\",\"amount\":").Append(it.Amount)
                  .Append(",\"origin\":\"").Append(it.Origin == CurrencyOrigin.Paid ? "Paid" : "Free")
                  .Append("\",\"authority\":\"Authoritative\"}");
            }
            sb.Append("]}");

            var resp = await _bff.PostAuthenticatedAsync(
                snap.Scope.StorageId,
                "/v1/monetization/rewards/fulfill",
                sb.ToString(),
                allowRetry: true,
                ct: ct);

            if (resp.StatusCode == 409)
            {
                var err = MiniJsonReader.ParseObject(resp.Body).GetString("error");
                if (err == "guest_already_migrated")
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, operationId.Value);
                if (err == "wallet_overflow")
                    return OperationResult.PendingRecovery(new ErrorCode("wallet_overflow"), operationId.Value);
            }
            if (resp.StatusCode == 400 || resp.StatusCode == 403 || resp.StatusCode == 404 || resp.StatusCode == 409 || resp.StatusCode == 422)
                return OperationResult.Rejected(ErrorCode.VerificationFailed, operationId.Value);
            if (!resp.IsSuccess)
                return OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable, operationId.Value);

            // An empty, stale or partial 2xx may follow a committed grant. Retry the same
            // operation instead of allowing its local half to commit without confirmation.
            if (resp.StatusCode != 200 || !MatchesReceipt(resp.Body, snap.Scope.StorageId, operationId.Value,
                    source, authoritativeItems.Items))
                return OperationResult.PendingRecovery(ErrorCode.VerificationFailed, operationId.Value);

            return OperationResult.Completed(operationId.Value);
        }

        private static bool MatchesReceipt(string body, string owner, string operation, string source,
            IReadOnlyList<ItemAmount> expected)
        {
            var receipt = MiniJsonReader.ParseObject(body);
            if (!receipt.TryGetString("scopeId", out var scope) || scope != owner ||
                !receipt.TryGetString("operationId", out var id) || id != operation ||
                !receipt.TryGetString("source", out var label) || label != (source ?? string.Empty).Trim() ||
                !receipt.TryGetBool("newlyGranted", out _) || !receipt.TryGetInt64("createdAtMs", out _) ||
                !receipt.TryGetObjectArray("grants", out var grants) || grants.Count != expected.Count)
                return false;

            for (var i = 0; i < grants.Count; i++)
            {
                var grant = grants[i];
                var item = expected[i];
                if (!grant.TryGetString("itemId", out var key) || key != item.ItemId.Trim() ||
                    !grant.TryGetInt64("amount", out var amount) || amount != item.Amount ||
                    !grant.TryGetString("origin", out var origin) || origin != item.Origin.ToString() ||
                    !grant.TryGetString("authority", out var authority) || authority != "Authoritative")
                    return false;
            }
            return true;
        }
    }
}
