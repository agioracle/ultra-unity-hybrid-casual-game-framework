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
    /// </summary>
    public sealed class LocalClaimLedgerModel : ISaveableModel, ILocalClaimLedger
    {
        public const string Key = "hcgf.runtime.local_claim_ledger";
        private int _maxEntries = 512;
        private readonly Queue<string> _fifo = new Queue<string>();
        private readonly HashSet<string> _set = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public int Count => _set.Count;

        public LocalClaimLedgerModel() { }

        public static LocalClaimLedgerModel CreateWithCapacity(int maxEntries)
            => new LocalClaimLedgerModel { _maxEntries = Math.Max(32, maxEntries) };

        public bool HasClaimed(OperationId operationId)
            => operationId.IsValid && _set.Contains(operationId.Value);

        public bool TryReserveOnce(ISaveBatch hotProgressBatch, OperationId operationId)
        {
            if (hotProgressBatch == null) throw new ArgumentNullException(nameof(hotProgressBatch));
            if (hotProgressBatch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("LocalClaimLedgerModel must be reserved inside HotProgress.");
            if (!operationId.IsValid) return false;
            if (!_set.Add(operationId.Value)) return false;

            _fifo.Enqueue(operationId.Value);
            while (_fifo.Count > _maxEntries)
                _set.Remove(_fifo.Dequeue());

            hotProgressBatch.MarkDirty(this);
            return true;
        }

        public void ResetToDefault()
        {
            _fifo.Clear();
            _set.Clear();
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteInt32(writer, _fifo.Count);
            foreach (var id in _fifo)
                SaveBinaryIO.WriteString(writer, id);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(payload, ref off, out var id)) break;
                if (_set.Add(id)) _fifo.Enqueue(id);
            }
        }
    }
}
