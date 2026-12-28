using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

namespace HCGF.Runtime.Save
{
    /// <summary>
    /// Embedded inside HotProgress so dedup reservation, progress, soft currency, and quest updates
    /// commit 100% atomically inside a single HotProgress A/B CRC32 frame.
    /// Commercial claim IDs (iap:/rv:/ad:/refund:) are pinned in a non-evicting set so they
    /// NEVER wrap out of the general gameplay FIFO and double-grant.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class LocalClaimLedgerModel : ISaveableModel, ILocalClaimLedger, ICommercialPreservingSaveModel
    {
        public const string Key = "hcgf.runtime.local_claim_ledger";
        private int _maxEntries = 4096;
        private readonly Queue<string> _fifo = new Queue<string>();
        private readonly HashSet<string> _set = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _pinnedCommercial = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public int Count => _set.Count + _pinnedCommercial.Count;

        public LocalClaimLedgerModel() { }

        public static LocalClaimLedgerModel CreateWithCapacity(int maxEntries)
            => new LocalClaimLedgerModel { _maxEntries = Math.Max(32, maxEntries) };

        public bool HasClaimed(OperationId operationId)
            => operationId.IsValid && (_pinnedCommercial.Contains(operationId.Value) || _set.Contains(operationId.Value));

        public bool TryReserveOnce(ISaveBatch hotProgressBatch, OperationId operationId)
        {
            if (hotProgressBatch == null) throw new ArgumentNullException(nameof(hotProgressBatch));
            if (hotProgressBatch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("LocalClaimLedgerModel must be reserved inside HotProgress.");
            if (!operationId.IsValid) return false;
            if (HasClaimed(operationId)) return false;

            hotProgressBatch.MarkDirty(this);
            if (IsCommercialOperation(operationId.Value))
            {
                _pinnedCommercial.Add(operationId.Value);
            }
            else
            {
                _set.Add(operationId.Value);
                _fifo.Enqueue(operationId.Value);
                while (_fifo.Count > _maxEntries)
                    _set.Remove(_fifo.Dequeue());
            }

            return true;
        }

        public void ResetNonCommercialState()
        {
            _fifo.Clear();
            _set.Clear();
        }

        public void ResetToDefault()
        {
            _fifo.Clear();
            _set.Clear();
            _pinnedCommercial.Clear();
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteInt32(writer, _fifo.Count);
            foreach (var id in _fifo)
                SaveBinaryIO.WriteString(writer, id);
            SaveBinaryIO.WriteInt32(writer, _pinnedCommercial.Count);
            foreach (var cid in _pinnedCommercial)
                SaveBinaryIO.WriteString(writer, cid);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(payload, ref off, out var id)) break;
                if (IsCommercialOperation(id)) _pinnedCommercial.Add(id);
                else if (_set.Add(id)) _fifo.Enqueue(id);
            }
            if (off < payload.Length && SaveBinaryIO.TryReadInt32(payload, ref off, out var pCount) && pCount > 0)
            {
                for (var i = 0; i < pCount; i++)
                {
                    if (!SaveBinaryIO.TryReadString(payload, ref off, out var cid)) break;
                    _pinnedCommercial.Add(cid);
                }
            }
        }

        private static bool IsCommercialOperation(string id)
            => id.StartsWith("iap:", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("rv:", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("ad:", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("refund:", StringComparison.OrdinalIgnoreCase);
    }
}
