using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Runtime.Save
{
    public sealed class PendingCommercialLocalGrant
    {
        public string OperationId { get; set; }
        public string Source { get; set; }
        public List<ItemAmount> LocalItems { get; set; } = new List<ItemAmount>();
        public bool Applied { get; set; }
    }

    public sealed class CommercialPendingGrantsModel : ISaveableModel
    {
        public const string Key = "hcgf.runtime.commercial_pending_grants";
        private readonly List<PendingCommercialLocalGrant> _entries = new List<PendingCommercialLocalGrant>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<PendingCommercialLocalGrant> Entries => _entries;

        public void Stage(ISaveBatch commercialBatch, OperationId opId, string source, RewardSpec reward)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("CommercialPendingGrantsModel must be staged in CommercialLedger.");

            for (var i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].OperationId, opId.Value, StringComparison.Ordinal))
                    return;

            var entry = new PendingCommercialLocalGrant
            {
                OperationId = opId.Value,
                Source = source ?? "commercial",
                Applied = false
            };

            if (reward != null)
            {
                for (var i = 0; i < reward.Items.Count; i++)
                {
                    if (reward.Items[i].Authority == AssetAuthority.Local)
                        entry.LocalItems.Add(reward.Items[i]);
                }
            }

            commercialBatch.MarkDirty(this);
            _entries.Add(entry);
        }

        public void MarkApplied(ISaveBatch commercialBatch, string operationId)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("CommercialPendingGrantsModel must be updated in CommercialLedger.");

            for (var i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].OperationId, operationId, StringComparison.Ordinal))
                {
                    commercialBatch.MarkDirty(this);
                    _entries[i].Applied = true;
                    PruneOldAppliedEntries();
                    return;
                }
            }
        }

        private void PruneOldAppliedEntries()
        {
            const int maxAppliedAudit = 64;
            var appliedCount = 0;
            for (var i = 0; i < _entries.Count; i++)
                if (_entries[i].Applied) appliedCount++;

            var excess = appliedCount - maxAppliedAudit;
            for (var i = 0; i < _entries.Count && excess > 0;)
            {
                if (_entries[i].Applied)
                {
                    _entries.RemoveAt(i);
                    excess--;
                }
                else i++;
            }
        }

        public void ResetToDefault() => _entries.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _entries.Count);
            for (var i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                SaveBinaryIO.WriteString(w, e.OperationId);
                SaveBinaryIO.WriteString(w, e.Source);
                SaveBinaryIO.WriteBool(w, e.Applied);
                SaveBinaryIO.WriteInt32(w, e.LocalItems.Count);
                for (var j = 0; j < e.LocalItems.Count; j++)
                {
                    SaveBinaryIO.WriteString(w, e.LocalItems[j].ItemId);
                    SaveBinaryIO.WriteInt64(w, e.LocalItems[j].Amount);
                }
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var opId)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var src)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var applied)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var ic)) break;

                var entry = new PendingCommercialLocalGrant { OperationId = opId, Source = src, Applied = applied };
                for (var j = 0; j < ic; j++)
                {
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var itemId)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var amt)) break;
                    if (amt > 0 && !string.IsNullOrWhiteSpace(itemId))
                        entry.LocalItems.Add(new ItemAmount(itemId, amt, AssetAuthority.Local));
                }
                _entries.Add(entry);
            }
        }
    }

    /// <summary>
    /// Crash-safe two-phase idempotent reconciler bridging CommercialLedger -> HotProgress.
    /// Step 1: Stage verified local reward in CommercialLedger.
    /// Step 2: Atomically reserve OperationId in HotProgress LocalClaimLedger + grant local reward.
    /// Step 3: Mark entry Applied in CommercialLedger.
    /// Crash between 1-2 replays Step 2 safely; crash between 2-3 sees OperationId already reserved and skips re-grant.
    /// </summary>
    public sealed class TwoPhaseCommercialReconciler
    {
        private readonly ISaveService _save;
        private readonly CommercialPendingGrantsModel _pending;
        private readonly ILocalClaimLedger _localClaims;
        private readonly IRewardFulfillmentPort _fulfillment;
        private readonly IRemoteRewardFulfillmentPort _remoteFulfillment;

        public TwoPhaseCommercialReconciler(
            ISaveService save,
            CommercialPendingGrantsModel pending,
            ILocalClaimLedger localClaims,
            IRewardFulfillmentPort fulfillment,
            IRemoteRewardFulfillmentPort remoteFulfillment = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _pending = pending ?? throw new ArgumentNullException(nameof(pending));
            _localClaims = localClaims ?? throw new ArgumentNullException(nameof(localClaims));
            _fulfillment = fulfillment;
            _remoteFulfillment = remoteFulfillment;
        }

        public OperationResult StageVerifiedLocalRewards(OperationId opId, string source, RewardSpec reward)
        {
            using var batch = _save.BeginBatch(SaveBucket.CommercialLedger);
            _pending.Stage(batch, opId, source, reward);
            return _save.Commit(batch).ToOperationResult(opId.Value);
        }

        public OperationResult ReconcileAllPending(Action afterStep2BeforeStep3Hook = null)
        {
            // Snapshot pending OperationIds first so PruneOldAppliedEntries inside MarkApplied never shifts indices and skips entries.
            var pendingOpIds = new List<string>();
            for (var i = 0; i < _pending.Entries.Count; i++)
            {
                if (!_pending.Entries[i].Applied)
                    pendingOpIds.Add(_pending.Entries[i].OperationId);
            }

            for (var p = 0; p < pendingOpIds.Count; p++)
            {
                PendingCommercialLocalGrant entry = null;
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
                    if (_fulfillment == null)
                        return OperationResult.Unavailable(ErrorCode.NotReady);

                    using var hotBatch = _save.BeginBatch(SaveBucket.HotProgress);
                    if (_localClaims.TryReserveOnce(hotBatch, opId))
                    {
                        var grant = _fulfillment.PrepareGrantLocal(hotBatch, new RewardSpec(entry.LocalItems.ToArray()), entry.Source, opId);
                        if (!grant.Succeeded) return grant;
                        var commit = _save.Commit(hotBatch);
                        if (!commit.Succeeded) return commit.ToOperationResult(opId.Value);
                    }
                }

                afterStep2BeforeStep3Hook?.Invoke();

                using var ledBatch = _save.BeginBatch(SaveBucket.CommercialLedger);
                _pending.MarkApplied(ledBatch, entry.OperationId);
                var markCommit = _save.Commit(ledBatch);
                if (!markCommit.Succeeded) return markCommit.ToOperationResult(opId.Value);
            }

            return OperationResult.Completed();
        }

        public Cysharp.Threading.Tasks.UniTask<OperationResult> FulfillAuthoritativeIfNeededAsync(
            OperationId opId, string source, RewardSpec reward, System.Threading.CancellationToken ct = default)
        {
            if (reward == null || _remoteFulfillment == null)
                return Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult.Completed(opId.Value));

            var authItems = new List<ItemAmount>();
            for (var i = 0; i < reward.Items.Count; i++)
                if (reward.Items[i].Authority == AssetAuthority.Authoritative)
                    authItems.Add(reward.Items[i]);

            if (authItems.Count == 0)
                return Cysharp.Threading.Tasks.UniTask.FromResult(OperationResult.Completed(opId.Value));

            return _remoteFulfillment.FulfillAuthoritativeAsync(new RewardSpec(authItems.ToArray()), source, opId, ct);
        }
    }
}
