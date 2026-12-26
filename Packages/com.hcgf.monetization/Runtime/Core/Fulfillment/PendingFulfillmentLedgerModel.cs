using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

namespace HCGF.Monetization.Core.Fulfillment
{
    public sealed class PendingFulfillmentEntry
    {
        public string OperationId { get; set; }
        public string Source { get; set; }
        public List<ItemAmount> LocalItems { get; set; } = new List<ItemAmount>();
        public bool Applied { get; set; }
    }

    /// <summary>
    /// Durable outbox in SaveBucket.CommercialLedger staging verified monetization rewards
    /// (from both Rewarded Ads and IAP) prior to idempotent delivery into HotProgress.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class PendingFulfillmentLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.monetization.pending_fulfillments";
        private readonly List<PendingFulfillmentEntry> _entries = new List<PendingFulfillmentEntry>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<PendingFulfillmentEntry> Entries => _entries;

        public void Stage(ISaveBatch commercialBatch, OperationId opId, string source, RewardSpec reward)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("PendingFulfillmentLedgerModel must be staged in CommercialLedger.");

            for (var i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].OperationId, opId.Value, StringComparison.Ordinal))
                    return;

            var entry = new PendingFulfillmentEntry
            {
                OperationId = opId.Value,
                Source = source ?? "monetization",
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
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("PendingFulfillmentLedgerModel must be updated in CommercialLedger.");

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
                    SaveBinaryIO.WriteByte(w, (byte)e.LocalItems[j].Origin);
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

                var entry = new PendingFulfillmentEntry { OperationId = opId, Source = src, Applied = applied };
                for (var j = 0; j < ic; j++)
                {
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var itemId)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var amt)) break;
                    if (!SaveBinaryIO.TryReadByte(p, ref off, out var originByte)) break;
                    if (amt > 0 && !string.IsNullOrWhiteSpace(itemId))
                        entry.LocalItems.Add(new ItemAmount(itemId, amt, AssetAuthority.Local, (CurrencyOrigin)originByte));
                }
                _entries.Add(entry);
            }
        }
    }
}
