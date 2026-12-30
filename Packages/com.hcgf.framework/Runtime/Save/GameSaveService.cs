using System;
using System.Collections.Generic;
using System.Threading;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Runtime.Save
{
    /// <summary>
    /// L0 business-facing save facade built directly over ISaveService, ILocalClaimLedger,
    /// and an optional ISaveEconomyParticipant. Guarantees single-bucket atomicity, automatic
    /// rollback on failure, idempotency via LocalClaimLedger, transparent recovery retry,
    /// and optional write-coalescing for high-frequency hybrid-casual interactions.
    /// </summary>
    public sealed class GameSaveService : IGameSave
    {
        private readonly ISaveService _save;
        private readonly ICoalescedSaveService _coalesced;
        private readonly ILocalClaimLedger _claims;
        private readonly ISaveEconomyParticipant _economy;
        private readonly Dictionary<Type, ISaveableModel> _modelsByType = new Dictionary<Type, ISaveableModel>();
        private long _txCounter;

        public bool IsLoaded => _save.IsLoaded;
        public bool NeedsRecovery => _save.RecoveryRequired;
        public bool HasPendingFlush => _coalesced != null && _coalesced.HasPendingFlush;

        public GameSaveService(
            ISaveService save,
            IEnumerable<ISaveableModel> models,
            ILocalClaimLedger claims = null,
            ISaveEconomyParticipant economy = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _coalesced = save as ICoalescedSaveService;
            _claims = claims;
            _economy = economy;

            if (models != null)
            {
                foreach (var model in models)
                {
                    if (model != null)
                        _modelsByType[model.GetType()] = model;
                }
            }
        }

        public T Read<T>() where T : class, ISaveableModel
        {
            if (_modelsByType.TryGetValue(typeof(T), out var model))
                return (T)model;
            throw new InvalidOperationException(
                $"Save model '{typeof(T).Name}' is not registered. Annotate it with [HcgfSave] or register it as ISaveableModel.");
        }

        public SaveCommitResult TryRecover()
        {
            if (!_save.RecoveryRequired)
                return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None);
            return _save.RetryPendingRecovery();
        }

        public SaveCommitResult Update<T>(Action<T> edit) where T : class, ISaveableModel
            => Update(edit, SaveFlushMode.Immediate);

        public SaveCommitResult Update<T>(Action<T> edit, SaveFlushMode flushMode) where T : class, ISaveableModel
        {
            if (edit == null) throw new ArgumentNullException(nameof(edit));
            if (!_save.IsLoaded)
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.NotReady);

            if (_save.RecoveryRequired)
            {
                var recovered = _save.RetryPendingRecovery();
                if (!recovered.Succeeded)
                    return recovered;
            }

            var model = Read<T>();
            using (var batch = _save.BeginBatch(model.Bucket))
            {
                batch.MarkDirty(model);
                edit(model);
                return CommitBatch(batch, flushMode);
            }
        }

        public OperationResult Commit(
            Action<ISaveTransaction> edit,
            string idempotencyKey = null,
            SaveBucket bucket = SaveBucket.HotProgress)
            => Commit(edit, SaveFlushMode.Immediate, idempotencyKey, bucket);

        public OperationResult Commit(
            Action<ISaveTransaction> edit,
            SaveFlushMode flushMode,
            string idempotencyKey = null,
            SaveBucket bucket = SaveBucket.HotProgress)
        {
            if (edit == null) throw new ArgumentNullException(nameof(edit));
            if (!_save.IsLoaded)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            OperationId opId = default;
            var hasKey = !string.IsNullOrWhiteSpace(idempotencyKey);
            if (hasKey)
            {
                if (bucket != SaveBucket.HotProgress || !OperationId.TryParse(idempotencyKey, out opId))
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);
                if (_claims == null)
                    return OperationResult.Unavailable(ErrorCode.NotReady);
            }

            if (_save.RecoveryRequired)
            {
                var recovered = _save.RetryPendingRecovery();
                if (!recovered.Succeeded)
                    return recovered.ToOperationResult(hasKey ? opId.Value : null);
            }

            using (var batch = _save.BeginBatch(bucket))
            {
                // A pending frame already contains its in-memory reservation. Only trust it after recovery.
                if (hasKey && !_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);

                var txOpId = hasKey
                    ? opId
                    : OperationId.Compose("save_tx", Interlocked.Increment(ref _txCounter).ToString(System.Globalization.CultureInfo.InvariantCulture));
                var tx = new SaveTransaction(this, batch, _economy, txOpId);
                edit(tx);

                if (tx.Failed)
                    return OperationResult.Rejected(tx.FailureReason, hasKey ? opId.Value : null);

                return CommitBatch(batch, flushMode).ToOperationResult(hasKey ? opId.Value : null);
            }
        }

        public SaveCommitResult FlushPending(SaveBucket? bucket = null)
        {
            if (_coalesced == null)
                return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None);
            return _coalesced.FlushPending(bucket);
        }

        public SaveCommitResult ResetProgress(bool preserveCommercialLedger = true)
            => _save.ResetProgress(preserveCommercialLedger);

        private SaveCommitResult CommitBatch(ISaveBatch batch, SaveFlushMode flushMode)
        {
            if (flushMode == SaveFlushMode.Coalesced && _coalesced != null)
                return _coalesced.CommitCoalesced(batch);
            return _save.Commit(batch);
        }

        private sealed class SaveTransaction : ISaveTransaction
        {
            private readonly GameSaveService _owner;
            private readonly ISaveEconomyParticipant _economy;
            private readonly OperationId _opId;
            private ItemAmount[] _singleCostScratch;

            public SaveBucket Bucket => RawBatch.Bucket;
            public ISaveBatch RawBatch { get; }
            public bool Failed { get; private set; }
            public ErrorCode FailureReason { get; private set; }

            public SaveTransaction(GameSaveService owner, ISaveBatch batch, ISaveEconomyParticipant economy, OperationId opId)
            {
                _owner = owner;
                RawBatch = batch;
                _economy = economy;
                _opId = opId;
            }

            public T Edit<T>() where T : class, ISaveableModel
            {
                var model = _owner.Read<T>();
                RawBatch.MarkDirty(model);
                return model;
            }

            public bool Grant(string itemId, long amount, string reason = null)
            {
                if (string.IsNullOrWhiteSpace(itemId) || amount <= 0)
                    return Fail(ErrorCode.InvalidArgument);
                return Grant(RewardSpec.Local(itemId, amount), reason);
            }

            public bool Grant(RewardSpec reward, string reason = null)
            {
                if (Failed) return false;
                if (Bucket != SaveBucket.HotProgress)
                    return Fail(ErrorCode.InvalidArgument);
                if (_economy == null)
                    return Fail(ErrorCode.NotReady);
                if (reward == null || reward.Items.Count == 0)
                    return Fail(ErrorCode.InvalidArgument);

                if (!_economy.TryPrepareGrant(RawBatch, reward, string.IsNullOrWhiteSpace(reason) ? "save.grant" : reason, _opId))
                    return Fail(ErrorCode.InvalidArgument);
                return true;
            }

            public bool Spend(string itemId, long amount, SpendOrder order = SpendOrder.FreeFirst, string reason = null)
            {
                if (string.IsNullOrWhiteSpace(itemId) || amount <= 0)
                    return Fail(ErrorCode.InvalidArgument);
                if (_singleCostScratch == null) _singleCostScratch = new ItemAmount[1];
                _singleCostScratch[0] = new ItemAmount(itemId, amount);
                return Spend(_singleCostScratch, order, reason);
            }

            public bool Spend(IReadOnlyList<ItemAmount> costs, SpendOrder order = SpendOrder.FreeFirst, string reason = null)
            {
                if (Failed) return false;
                if (Bucket != SaveBucket.HotProgress)
                    return Fail(ErrorCode.InvalidArgument);
                if (_economy == null)
                    return Fail(ErrorCode.NotReady);
                if (costs == null || costs.Count == 0)
                    return Fail(ErrorCode.InvalidArgument);

                if (!_economy.TryPrepareSpend(RawBatch, costs, order, string.IsNullOrWhiteSpace(reason) ? "save.spend" : reason, _opId))
                    return Fail(ErrorCode.InsufficientBalance);
                return true;
            }

            private bool Fail(ErrorCode reason)
            {
                Failed = true;
                FailureReason = reason;
                return false;
            }
        }
    }
}
