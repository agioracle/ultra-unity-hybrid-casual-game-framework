using System;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Save
{
    /// <summary>
    /// Marks a partial class as a declarative save model whose zero-allocation SaveBinaryIO codec
    /// and DI registration are generated at compile time by HCGF.Codegen.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfSaveAttribute : Attribute
    {
        public string Key { get; }
        public int Version { get; set; } = 1;
        public SaveBucket Bucket { get; set; } = SaveBucket.HotProgress;

        public HcgfSaveAttribute(string key)
        {
            Key = key ?? string.Empty;
        }
    }

    /// <summary>
    /// Marks a nested partial struct or class for length-delimited encoding inside [HcgfSave] models.
    /// Legacy unframed values require a version bump and explicit migration.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfSaveStructAttribute : Attribute { }

    /// <summary>
    /// Assigns a stable field serialization order inside a [HcgfSave] or [HcgfSaveStruct] type.
    /// Append new fields with higher order numbers for automatic backward-compatible evolution.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
    public sealed class SaveFieldAttribute : Attribute
    {
        public int Order { get; }
        public SaveFieldAttribute(int order) => Order = order;
    }

    /// <summary>
    /// Optional direct migration from an older payload to current model state.
    /// Used only when no external ISaveMigrator is registered for this key.
    /// Returning false rejects the load. The service clears partial state on failure.
    /// </summary>
    public interface ISelfMigratingSaveModel : ISaveableModel
    {
        bool TryMigrateFrom(ReadOnlySpan<byte> payload, int fromVersion);
    }

    /// <summary>
    /// Zero-allocation forward binary reader passed to optional partial OnMigrate handlers on [HcgfSave] models.
    /// </summary>
    public ref struct SaveReader
    {
        private readonly ReadOnlySpan<byte> _payload;
        private int _offset;

        public SaveReader(ReadOnlySpan<byte> payload)
        {
            _payload = payload;
            _offset = 0;
        }

        public int Offset => _offset;
        public int Remaining => _payload.Length - _offset;
        public bool IsEnd => _offset >= _payload.Length;

        public bool TryReadByte(out byte value) => SaveBinaryIO.TryReadByte(_payload, ref _offset, out value);
        public bool TryReadBool(out bool value) => SaveBinaryIO.TryReadBool(_payload, ref _offset, out value);
        public bool TryReadInt16(out short value) => SaveBinaryIO.TryReadInt16(_payload, ref _offset, out value);
        public bool TryReadUInt16(out ushort value) => SaveBinaryIO.TryReadUInt16(_payload, ref _offset, out value);
        public bool TryReadInt32(out int value) => SaveBinaryIO.TryReadInt32(_payload, ref _offset, out value);
        public bool TryReadUInt32(out uint value) => SaveBinaryIO.TryReadUInt32(_payload, ref _offset, out value);
        public bool TryReadInt64(out long value) => SaveBinaryIO.TryReadInt64(_payload, ref _offset, out value);
        public bool TryReadUInt64(out ulong value) => SaveBinaryIO.TryReadUInt64(_payload, ref _offset, out value);
        public bool TryReadSingle(out float value) => SaveBinaryIO.TryReadSingle(_payload, ref _offset, out value);
        public bool TryReadDouble(out double value) => SaveBinaryIO.TryReadDouble(_payload, ref _offset, out value);
        public bool TryReadString(out string value) => SaveBinaryIO.TryReadString(_payload, ref _offset, out value);
    }

    /// <summary>
    /// Optional contract implemented by the Economy module so IGameSave.Commit transactions can atomically
    /// mutate both feature save models and player balances in a single HotProgress batch.
    /// </summary>
    public interface ISaveEconomyParticipant
    {
        bool TryPrepareGrant(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId);
        bool TryPrepareSpend(ISaveBatch hotProgressBatch, IReadOnlyList<ItemAmount> costs, SpendOrder order, string source, OperationId operationId);
    }

    /// <summary>
    /// Atomic transaction scope passed to IGameSave.Commit callbacks.
    /// </summary>
    public interface ISaveTransaction
    {
        SaveBucket Bucket { get; }
        ISaveBatch RawBatch { get; }
        T Edit<T>() where T : class, ISaveableModel;
        bool Grant(string itemId, long amount, string reason = null);
        bool Grant(RewardSpec reward, string reason = null);
        bool Spend(string itemId, long amount, SpendOrder order = SpendOrder.FreeFirst, string reason = null);
        bool Spend(IReadOnlyList<ItemAmount> costs, SpendOrder order = SpendOrder.FreeFirst, string reason = null);
    }

    /// <summary>
    /// L0 business-facing save facade hiding SaveBatch ceremony, claim-ledger idempotency,
    /// and indeterminate storage recovery while preserving full transactional atomicity.
    /// </summary>
    public interface IGameSave
    {
        bool IsLoaded { get; }
        bool NeedsRecovery { get; }
        bool HasPendingFlush { get; }
        T Read<T>() where T : class, ISaveableModel;
        SaveCommitResult TryRecover();
        SaveCommitResult Update<T>(Action<T> edit) where T : class, ISaveableModel;
        SaveCommitResult Update<T>(Action<T> edit, SaveFlushMode flushMode) where T : class, ISaveableModel;
        OperationResult Commit(Action<ISaveTransaction> edit, string idempotencyKey = null, SaveBucket bucket = SaveBucket.HotProgress);
        OperationResult Commit(Action<ISaveTransaction> edit, SaveFlushMode flushMode, string idempotencyKey = null, SaveBucket bucket = SaveBucket.HotProgress);
        SaveCommitResult FlushPending(SaveBucket? bucket = null);
        SaveCommitResult ResetProgress(bool preserveCommercialLedger = true);
    }
}
