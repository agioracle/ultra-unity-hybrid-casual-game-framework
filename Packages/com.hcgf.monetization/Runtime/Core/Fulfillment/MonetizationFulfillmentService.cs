using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Core.Fulfillment
{
    /// <summary>
    /// Crash-safe two-phase idempotent fulfillment coordinator bridging CommercialLedger -> HotProgress
    /// and optional authoritative remote fulfillment. Shared by both Rewarded Ads and IAP.
    /// Step 1: Stage verified local rewards in CommercialLedger.
    /// Step 2: Atomically reserve OperationId in HotProgress LocalClaimLedger + prepare local grants.
    /// Step 3: Mark entry Applied in CommercialLedger.
    /// </summary>
    public sealed class MonetizationFulfillmentService
    {
        private readonly ISaveService _save;
        private readonly PendingFulfillmentLedgerModel _pending;
        private readonly ILocalClaimLedger _localClaims;
        private readonly IRewardFulfillmentPort _localFulfillment;
        private readonly IRemoteRewardFulfillmentPort _remoteFulfillment;

        private readonly IPlayerSession _session;

        public MonetizationFulfillmentService(
            ISaveService save,
            PendingFulfillmentLedgerModel pending,
            ILocalClaimLedger localClaims,
            IRewardFulfillmentPort localFulfillment,
            IRemoteRewardFulfillmentPort remoteFulfillment = null,
            IPlayerSession session = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _pending = pending ?? throw new ArgumentNullException(nameof(pending));
            _localClaims = localClaims ?? throw new ArgumentNullException(nameof(localClaims));
            _localFulfillment = localFulfillment;
            _remoteFulfillment = remoteFulfillment;
            _session = session;
        }

        public OperationResult ReversePaidOrder(string orderId, RewardSpec localPaid)
        {
            if (string.IsNullOrWhiteSpace(orderId) || localPaid == null || localPaid.Items.Count == 0 ||
                !OperationId.TryParse("iap:" + orderId, out var purchase) ||
                !OperationId.TryParse("refund:" + orderId, out var refund))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            if (_localClaims.HasClaimed(refund)) return OperationResult.Completed(refund.Value);
            using var batch = _save.BeginBatch(SaveBucket.HotProgress);
            if (!_localClaims.TryReserveOnce(batch, refund)) return OperationResult.Unavailable(ErrorCode.Busy);
            if (_localClaims.HasClaimed(purchase))
            {
                if (!(_localFulfillment is ILocalRefundPort refunds))
                    return OperationResult.Unavailable(ErrorCode.NotReady);
                var prepared = refunds.PrepareRefund(batch, localPaid, refund);
                if (!prepared.Succeeded) return prepared;
            }
            // Refund before delivery: block a later pending grant without debiting another purchase.
            else if (!_localClaims.TryReserveOnce(batch, purchase))
                return OperationResult.Unavailable(ErrorCode.Busy);

            return _save.Commit(batch).ToOperationResult(refund.Value);
        }

        public OperationResult StageLocalRewards(OperationId opId, string source, RewardSpec reward)
        {
            using var batch = _save.BeginBatch(SaveBucket.CommercialLedger);
            _pending.Stage(batch, opId, source, reward);
            return _save.Commit(batch).ToOperationResult(opId.Value);
        }

        public OperationResult ReconcileAllPending(
            Action afterStep2BeforeStep3Hook = null,
            Action<ISaveBatch> onHotProgressBatch = null,
            Action<ISaveBatch> onMarkAppliedBatch = null)
        {
            return Reconcile(null, afterStep2BeforeStep3Hook, onHotProgressBatch, onMarkAppliedBatch);
        }

        public bool HasPending(string operationId)
        {
            if (string.IsNullOrWhiteSpace(operationId)) return false;
            for (var i = 0; i < _pending.Entries.Count; i++)
                if (!_pending.Entries[i].Applied && string.Equals(_pending.Entries[i].OperationId, operationId, StringComparison.Ordinal))
                    return true;
            return false;
        }

        private OperationResult Reconcile(string onlyOperation, Action afterStep2BeforeStep3Hook,
            Action<ISaveBatch> onHotProgressBatch, Action<ISaveBatch> onMarkAppliedBatch)
        {
            var pendingOpIds = new List<string>();
            for (var i = 0; i < _pending.Entries.Count; i++)
                if (!_pending.Entries[i].Applied && (onlyOperation == null || _pending.Entries[i].OperationId == onlyOperation))
                    pendingOpIds.Add(_pending.Entries[i].OperationId);

            for (var p = 0; p < pendingOpIds.Count; p++)
            {
                PendingFulfillmentEntry entry = null;
                for (var i = 0; i < _pending.Entries.Count; i++)
                {
                    if (string.Equals(_pending.Entries[i].OperationId, pendingOpIds[p], StringComparison.Ordinal))
                    {
                        entry = _pending.Entries[i];
                        break;
                    }
                }
                if (entry == null || entry.Applied) continue;

                var opId = OperationId.Parse(entry.OperationId);
                if (!_localClaims.HasClaimed(opId) && entry.LocalItems.Count > 0)
                {
                    if (_localFulfillment == null)
                        return OperationResult.Unavailable(ErrorCode.NotReady);

                    using var hotBatch = _save.BeginBatch(SaveBucket.HotProgress);
                    if (_localClaims.TryReserveOnce(hotBatch, opId))
                    {
                        var grant = _localFulfillment.PrepareGrantLocal(hotBatch, new RewardSpec(entry.LocalItems.ToArray()), entry.Source, opId);
                        if (!grant.Succeeded) return grant;
                        onHotProgressBatch?.Invoke(hotBatch);
                        var commit = _save.Commit(hotBatch);
                        if (!commit.Succeeded) return commit.ToOperationResult(opId.Value);
                    }
                }

                afterStep2BeforeStep3Hook?.Invoke();

                using var ledBatch = _save.BeginBatch(SaveBucket.CommercialLedger);
                _pending.MarkApplied(ledBatch, entry.OperationId);
                onMarkAppliedBatch?.Invoke(ledBatch);
                var markCommit = _save.Commit(ledBatch);
                if (!markCommit.Succeeded) return markCommit.ToOperationResult(opId.Value);
            }

            return OperationResult.Completed();
        }

        public UniTask<OperationResult> FulfillAuthoritativeIfNeededAsync(
            OperationId opId,
            string source,
            RewardSpec reward,
            CancellationToken ct = default)
        {
            if (reward == null)
                return UniTask.FromResult(OperationResult.Completed(opId.Value));

            var authItems = new List<ItemAmount>();
            for (var i = 0; i < reward.Items.Count; i++)
                if (reward.Items[i].Authority == AssetAuthority.Authoritative)
                    authItems.Add(reward.Items[i]);

            if (authItems.Count == 0)
                return UniTask.FromResult(OperationResult.Completed(opId.Value));

            if (_remoteFulfillment == null) return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
            return _remoteFulfillment.FulfillAuthoritativeAsync(new RewardSpec(authItems.ToArray()), source, opId, ct);
        }

        public async UniTask<OperationResult> FulfillRewardAsync(
            OperationId opId,
            string source,
            RewardSpec reward,
            CancellationToken ct = default,
            Action<ISaveBatch> onHotProgressBatch = null,
            Action<ISaveBatch> onMarkAppliedBatch = null)
        {
            if (reward == null || reward.Items.Count == 0)
                return OperationResult.Completed(opId.Value);

            if (!opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            bool hasLocal = false, hasRemote = false;
            foreach (var item in reward.Items)
            {
                if (item.Authority == AssetAuthority.Local) hasLocal = true;
                else if (item.Authority == AssetAuthority.Authoritative) hasRemote = true;
                else return OperationResult.Rejected(ErrorCode.InvalidArgument);
            }
            if (hasLocal && _localFulfillment == null) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (hasRemote)
            {
                // An applied local claim can finalize a quote during restart. Require remote confirmation first.
                if (hasLocal && _session == null) return OperationResult.Unavailable(ErrorCode.NotReady);
                var owner = _session != null ? _session.Current : default;
                if (_session != null && !owner.IsReady) return OperationResult.Unavailable(ErrorCode.NotReady);
                var remote = await FulfillAuthoritativeIfNeededAsync(opId, source, reward, ct);
                if (_session != null && !_session.IsCurrent(owner))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, opId.Value);
                if (!remote.Succeeded || !hasLocal) return remote;
            }

            var staged = StageLocalRewards(opId, source, reward);
            if (!staged.Succeeded) return staged;
            // The callbacks close over this operation's quote. Other staged entries belong to recovery.
            var result = Reconcile(opId.Value, null, onHotProgressBatch, onMarkAppliedBatch);
            return result.Succeeded ? OperationResult.Completed(opId.Value) : result;
        }
    }
}
