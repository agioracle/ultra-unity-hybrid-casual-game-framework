using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Save
{
    public enum SaveBucket : byte
    {
        Prefs = 0,
        HotProgress = 1,
        ColdArchive = 2,
        CommercialLedger = 3
    }

    public enum SaveFlushMode : byte
    {
        Immediate = 0,
        Coalesced = 1
    }

    public enum SaveCommitStatus : byte
    {
        Committed = 0,
        NotCommitted = 1,
        Indeterminate = 2
    }

    public readonly struct SaveCommitResult
    {
        public SaveCommitStatus Status { get; }
        public ErrorCode Reason { get; }
        public long Sequence { get; }

        public bool Succeeded => Status == SaveCommitStatus.Committed;

        public SaveCommitResult(SaveCommitStatus status, ErrorCode reason = default, long sequence = 0)
        {
            Status = status;
            Reason = reason;
            Sequence = sequence;
        }

        public OperationResult ToOperationResult(string receipt = null)
        {
            switch (Status)
            {
                case SaveCommitStatus.Committed:
                    return OperationResult.Completed(receipt);
                case SaveCommitStatus.Indeterminate:
                    return OperationResult.PendingRecovery(Reason.IsEmpty ? ErrorCode.SaveRecoveryRequired : Reason, receipt);
                default:
                    return OperationResult.Rejected(Reason.IsEmpty ? ErrorCode.Unknown : Reason, receipt);
            }
        }
    }

    public interface ISaveableModel
    {
        string SaveKey { get; }
        int SchemaVersion { get; }
        SaveBucket Bucket { get; }
        void ResetToDefault();
        void Serialize(IBufferWriter<byte> writer);
        void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion);
    }

    public interface ISaveMigrator
    {
        string SaveKey { get; }
        int FromVersion { get; }
        int ToVersion { get; }
        byte[] Migrate(ReadOnlySpan<byte> oldPayload);
    }

    public interface ISaveBatch : IDisposable
    {
        SaveBucket Bucket { get; }
        void MarkDirty(ISaveableModel model);
    }

    public enum BucketWriteOutcome : byte
    {
        Succeeded = 0,
        Failed = 1,
        Indeterminate = 2,
        CapacityExceeded = 3
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface ISaveBucketStore
    {
        byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex);
        BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data);
        void DeleteScope(string scopeId);
        long? GetRemainingCapacityBytes();
    }

    /// <summary>WriteSlotBytes checks the final encoded cost before mutating storage.</summary>
    public interface ICapacityCheckedBucketStore : ISaveBucketStore { }

    /// <summary>
    /// Optional additive contract for HotProgress models carrying commercial state (e.g. Paid currency
    /// or pinned commercial dedup keys) that must survive ResetProgress(preserveCommercialLedger: true).
    /// </summary>
    public interface ICommercialPreservingSaveModel
    {
        void ResetNonCommercialState();
    }

    public interface ISaveService
    {
        bool IsLoaded { get; }
        bool RecoveryRequired { get; }
        void LoadForCurrentSession();
        long GetSequence(SaveBucket bucket);
        ISaveBatch BeginBatch(SaveBucket bucket);
        SaveCommitResult Commit(ISaveBatch batch);
        SaveCommitResult RetryPendingRecovery();
        SaveCommitResult ResetProgress(bool preserveCommercialLedger = true);
    }

    /// <summary>
    /// Optional additive contract implemented by save engines supporting write-coalescing
    /// (in-memory transactional commit with deferred storage flush on timer, AppPause, AppQuit, or explicit flush).
    /// CommercialLedger always commits immediately regardless of flush mode.
    /// </summary>
    public interface ICoalescedSaveService
    {
        bool HasPendingFlush { get; }
        bool HasPendingFlushFor(SaveBucket bucket);
        SaveCommitResult CommitCoalesced(ISaveBatch batch);
        SaveCommitResult FlushPending(SaveBucket? bucket = null);
    }

    public interface ILocalClaimLedger
    {
        bool HasClaimed(OperationId operationId);
        bool TryReserveOnce(ISaveBatch hotProgressBatch, OperationId operationId);
    }

    /// <summary>
    /// Zero-allocation BinaryPrimitives helper shared by pure-C# SaveableModels across framework and kits.
    /// </summary>
    public static class SaveBinaryIO
    {
        public static void WriteByte(IBufferWriter<byte> w, byte v) { var s = w.GetSpan(1); s[0] = v; w.Advance(1); }
        public static void WriteBool(IBufferWriter<byte> w, bool v) => WriteByte(w, v ? (byte)1 : (byte)0);
        public static void WriteInt16(IBufferWriter<byte> w, short v) { var s = w.GetSpan(2); BinaryPrimitives.WriteInt16LittleEndian(s, v); w.Advance(2); }
        public static void WriteUInt16(IBufferWriter<byte> w, ushort v) { var s = w.GetSpan(2); BinaryPrimitives.WriteUInt16LittleEndian(s, v); w.Advance(2); }
        public static void WriteInt32(IBufferWriter<byte> w, int v) { var s = w.GetSpan(4); BinaryPrimitives.WriteInt32LittleEndian(s, v); w.Advance(4); }
        public static void WriteUInt32(IBufferWriter<byte> w, uint v) { var s = w.GetSpan(4); BinaryPrimitives.WriteUInt32LittleEndian(s, v); w.Advance(4); }
        public static void WriteInt64(IBufferWriter<byte> w, long v) { var s = w.GetSpan(8); BinaryPrimitives.WriteInt64LittleEndian(s, v); w.Advance(8); }
        public static void WriteUInt64(IBufferWriter<byte> w, ulong v) { var s = w.GetSpan(8); BinaryPrimitives.WriteUInt64LittleEndian(s, v); w.Advance(8); }
        public static void WriteSingle(IBufferWriter<byte> w, float v) => WriteInt32(w, BitConverter.SingleToInt32Bits(v));
        public static void WriteDouble(IBufferWriter<byte> w, double v) => WriteInt64(w, BitConverter.DoubleToInt64Bits(v));

        public static void WriteString(IBufferWriter<byte> w, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            if (bytes.Length > ushort.MaxValue)
                throw new ArgumentException("String exceeds 65535 UTF-8 bytes.", nameof(value));
            var s = w.GetSpan(2 + bytes.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(s, (ushort)bytes.Length);
            bytes.CopyTo(s.Slice(2));
            w.Advance(2 + bytes.Length);
        }

        public static bool TryReadByte(ReadOnlySpan<byte> p, ref int off, out byte v)
        {
            if (off + 1 > p.Length) { v = 0; return false; }
            v = p[off++];
            return true;
        }

        public static bool TryReadBool(ReadOnlySpan<byte> p, ref int off, out bool v)
        {
            if (!TryReadByte(p, ref off, out var b)) { v = false; return false; }
            v = b != 0;
            return true;
        }

        public static bool TryReadInt16(ReadOnlySpan<byte> p, ref int off, out short v)
        {
            if (off + 2 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadInt16LittleEndian(p.Slice(off));
            off += 2;
            return true;
        }

        public static bool TryReadUInt16(ReadOnlySpan<byte> p, ref int off, out ushort v)
        {
            if (off + 2 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(off));
            off += 2;
            return true;
        }

        public static bool TryReadInt32(ReadOnlySpan<byte> p, ref int off, out int v)
        {
            if (off + 4 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadInt32LittleEndian(p.Slice(off));
            off += 4;
            return true;
        }

        public static bool TryReadUInt32(ReadOnlySpan<byte> p, ref int off, out uint v)
        {
            if (off + 4 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(off));
            off += 4;
            return true;
        }

        public static bool TryReadInt64(ReadOnlySpan<byte> p, ref int off, out long v)
        {
            if (off + 8 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadInt64LittleEndian(p.Slice(off));
            off += 8;
            return true;
        }

        public static bool TryReadUInt64(ReadOnlySpan<byte> p, ref int off, out ulong v)
        {
            if (off + 8 > p.Length) { v = 0; return false; }
            v = BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(off));
            off += 8;
            return true;
        }

        public static bool TryReadSingle(ReadOnlySpan<byte> p, ref int off, out float v)
        {
            if (!TryReadInt32(p, ref off, out var bits)) { v = 0f; return false; }
            v = BitConverter.Int32BitsToSingle(bits);
            return true;
        }

        public static bool TryReadDouble(ReadOnlySpan<byte> p, ref int off, out double v)
        {
            if (!TryReadInt64(p, ref off, out var bits)) { v = 0d; return false; }
            v = BitConverter.Int64BitsToDouble(bits);
            return true;
        }

        public static bool TryReadString(ReadOnlySpan<byte> p, ref int off, out string v)
        {
            if (off + 2 > p.Length) { v = string.Empty; return false; }
            var len = BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(off));
            off += 2;
            if (off + len > p.Length) { v = string.Empty; return false; }
            v = Encoding.UTF8.GetString(p.Slice(off, len));
            off += len;
            return true;
        }
    }

    /// <summary>
    /// Minimal pure-C# IBufferWriter&lt;byte&gt; for ISaveMigrator implementations in zero-runtime Kits.
    /// </summary>
    public sealed class SaveByteBufferWriter : IBufferWriter<byte>
    {
        private byte[] _buffer;
        private int _written;

        public SaveByteBufferWriter(int initialCapacity = 128)
            => _buffer = new byte[Math.Max(32, initialCapacity)];

        public ReadOnlySpan<byte> WrittenSpan => new ReadOnlySpan<byte>(_buffer, 0, _written);
        public void Clear() => _written = 0;

        /// <summary>Backfill a reserved length after writing a variable-size frame, even after buffer growth.</summary>
        public void PatchInt32(int offset, int value)
        {
            if (offset < 0 || offset > _written - sizeof(int))
                throw new ArgumentOutOfRangeException(nameof(offset));
            BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(offset, sizeof(int)), value);
        }

        public void Advance(int count)
        {
            if (count < 0 || _written + count > _buffer.Length)
                throw new ArgumentOutOfRangeException(nameof(count));
            _written += count;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return new Memory<byte>(_buffer, _written, _buffer.Length - _written);
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return new Span<byte>(_buffer, _written, _buffer.Length - _written);
        }

        public byte[] ToArray()
        {
            var copy = new byte[_written];
            Buffer.BlockCopy(_buffer, 0, copy, 0, _written);
            return copy;
        }

        private void EnsureCapacity(int sizeHint)
        {
            var need = Math.Max(sizeHint, 1);
            if (_written + need <= _buffer.Length) return;
            var next = _buffer.Length;
            while (next < _written + need) next *= 2;
            Array.Resize(ref _buffer, next);
        }
    }
}
