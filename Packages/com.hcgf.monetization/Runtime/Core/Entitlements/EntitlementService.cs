using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Core.Entitlements
{
    /// <summary>
    /// Transactional coordinator for entitlement grants, idempotent revocations, change notifications,
    /// and revocation handler fanout.
    /// </summary>
    public sealed class EntitlementService
    {
        private readonly ISaveService _save;
        private readonly EntitlementLedgerModel _ledger;
        private readonly IReadOnlyList<IEntitlementRevocationHandler> _revocationHandlers;
        private readonly HashSet<string> _pendingSideEffectRevocations = new HashSet<string>(StringComparer.Ordinal);

        public IEntitlementQuery Query => _ledger;

        public EntitlementService(
            ISaveService save,
            EntitlementLedgerModel ledger,
            IEnumerable<IEntitlementRevocationHandler> revocationHandlers = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _revocationHandlers = revocationHandlers == null
                ? Array.Empty<IEntitlementRevocationHandler>()
                : new List<IEntitlementRevocationHandler>(revocationHandlers);
        }

        public bool HasEntitlement(string entitlementId) => _ledger.HasEntitlement(entitlementId);

        public OperationResult Grant(string entitlementId)
        {
            if (string.IsNullOrWhiteSpace(entitlementId))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            bool newlyGranted;
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                newlyGranted = _ledger.Grant(batch, entitlementId);
                if (!newlyGranted)
                    return OperationResult.Completed(entitlementId);
                var commit = _save.Commit(batch);
                if (!commit.Succeeded)
                    return commit.ToOperationResult(entitlementId);
            }

            _ledger.NotifyChanged(entitlementId, true);
            return OperationResult.Completed(entitlementId);
        }

        /// <summary>
        /// Mutates the entitlement revocation ledger inside an existing SaveBucket.CommercialLedger batch
        /// so callers (such as PurchaseService.ProcessRefundAsync) can commit order + entitlement changes atomically.
        /// Call DispatchRevocationSideEffectsAsync after the batch commits.
        /// </summary>
        public bool RevokeInBatch(ISaveBatch commercialBatch, EntitlementRevocationContext context)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (!context.RevocationId.IsValid) return false;
            return _ledger.Revoke(commercialBatch, context.EntitlementId, context.RevocationId);
        }

        public async UniTask DispatchRevocationSideEffectsAsync(EntitlementRevocationContext context, CancellationToken ct = default,
            Func<bool> ownerStillCurrent = null)
        {
            if (context.RevocationId.IsValid)
                _pendingSideEffectRevocations.Remove(context.RevocationId.Value);
            if (!string.IsNullOrWhiteSpace(context.EntitlementId))
                _ledger.NotifyChanged(context.EntitlementId, false);
            for (var i = 0; i < _revocationHandlers.Count; i++)
            {
                if (ownerStillCurrent != null && !ownerStillCurrent()) return;
                await _revocationHandlers[i].HandleRevocationAsync(context, ct);
            }
        }

        public void MarkPendingSideEffects(OperationId revocationId)
        {
            if (revocationId.IsValid)
                _pendingSideEffectRevocations.Add(revocationId.Value);
        }

        public bool HasPendingSideEffects(OperationId revocationId)
            => revocationId.IsValid && _pendingSideEffectRevocations.Contains(revocationId.Value);

        public async UniTask<OperationResult<bool>> RevokeAsync(EntitlementRevocationContext context, CancellationToken ct = default)
        {
            if (!context.RevocationId.IsValid)
                return OperationResult<bool>.Rejected(ErrorCode.InvalidArgument);

            bool newlyRevoked;
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                newlyRevoked = RevokeInBatch(batch, context);
                if (newlyRevoked)
                {
                    var commit = _save.Commit(batch);
                    if (!commit.Succeeded)
                    {
                        if (commit.Status == SaveCommitStatus.Indeterminate)
                        {
                            MarkPendingSideEffects(context.RevocationId);
                            return OperationResult<bool>.PendingRecovery(ErrorCode.SaveRecoveryRequired, false, context.RevocationId.Value);
                        }
                        return OperationResult<bool>.Rejected(commit.Reason, context.RevocationId.Value);
                    }
                }
            }

            if (newlyRevoked || HasPendingSideEffects(context.RevocationId))
                await DispatchRevocationSideEffectsAsync(context, ct);

            return OperationResult<bool>.Completed(newlyRevoked, context.RevocationId.Value);
        }
    }
}
