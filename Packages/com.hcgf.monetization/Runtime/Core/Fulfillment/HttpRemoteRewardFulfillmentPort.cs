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

            if (resp.StatusCode == 400 || resp.StatusCode == 403 || resp.StatusCode == 404 || resp.StatusCode == 409 || resp.StatusCode == 422)
                return OperationResult.Rejected(ErrorCode.VerificationFailed, operationId.Value);
            if (!resp.IsSuccess)
                return OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable, operationId.Value);

            return OperationResult.Completed(operationId.Value);
        }
    }
}
