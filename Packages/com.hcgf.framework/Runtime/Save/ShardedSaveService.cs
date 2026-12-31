using System;
using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Runtime.Save
{
    public readonly struct SaveBucketCommittedEvent
    {
        public SaveBucket Bucket { get; }
        public long Sequence { get; }
        public SaveBucketCommittedEvent(SaveBucket bucket, long sequence) { Bucket = bucket; Sequence = sequence; }
    }

    /// <summary>
    /// Four-bucket transactional A/B dual-slot save engine:
    /// - IEEE CRC32 corruption self-healing (falls back to previous valid slot)
    /// - Module-level SchemaVersion migrations via ISaveMigrator chains
    /// - Verbatim preservation of unknown module keys (safe module deactivation & forward compat)
    /// - Owner + SessionEpoch fencing against cross-account writes
    /// - True IDisposable batch rollback on exception / NotCommitted / capacity exceeded
    /// - Indeterminate write lock + exact pending frame replay via RetryPendingRecovery
    /// </summary>
    public sealed class ShardedSaveService : ISaveService, ICoalescedSaveService, IDisposable
    {
        public const string DevicePrefsScopeId = "__hcgf_device__";

        private readonly ISaveBucketStore _store;
        private readonly IPlayerSession _session;
        private readonly IEventBus _bus;
        private readonly IOperationTracer _tracer;
        private readonly ISimulationFaultSource _faults;
        private readonly IDisposable _pauseSub;
        private readonly IDisposable _quitSub;
        private readonly Dictionary<SaveBucket, BucketState> _buckets = new Dictionary<SaveBucket, BucketState>();
        private readonly Dictionary<string, ISaveableModel> _modelsByKey = new Dictionary<string, ISaveableModel>(StringComparer.Ordinal);
        private readonly Dictionary<(string Key, int FromVersion), ISaveMigrator> _migrators = new Dictionary<(string, int), ISaveMigrator>();
        private readonly SaveByteBufferWriter _encodeScratch = new SaveByteBufferWriter(4096);
        private readonly SaveByteBufferWriter _modelScratch = new SaveByteBufferWriter(1024);
        private readonly List<KeyValuePair<string, byte[]>> _stagedSnapshots = new List<KeyValuePair<string, byte[]>>();

        private PlayerSessionSnapshot _loadedOwner;
        private ActiveBatch _activeBatch;
        private bool _guardingSession;
        private bool _disposed;

        public bool IsLoaded { get; private set; }
        public bool LastLoadHadCorruption { get; private set; }

        public bool RecoveryRequired
        {
            get
            {
                foreach (var kv in _buckets)
                    if (kv.Value.PendingFrame != null) return true;
                return false;
            }
        }

        public bool HasPendingFlush
        {
            get
            {
                foreach (var kv in _buckets)
                    if (kv.Value.HasDeferredWrite) return true;
                return false;
            }
        }

        public bool HasPendingFlushFor(SaveBucket bucket)
            => _buckets.TryGetValue(bucket, out var st) && st.HasDeferredWrite;

        public IReadOnlyList<string> GetDiagnosticsSummary()
        {
            var lines = new List<string>(_buckets.Count + 1);
            var ownerId = _loadedOwner.IsReady ? _loadedOwner.Scope.StorageId : "(unloaded)";
            lines.Add($"Loaded={IsLoaded} | Owner={ownerId} | RecoveryRequired={RecoveryRequired} | PendingFlush={HasPendingFlush}");
            foreach (var kv in _buckets)
            {
                var st = kv.Value;
                lines.Add($"[{kv.Key}] seq={st.Sequence} slot={st.ActiveSlot} models={st.Models.Count} unknown={st.UnknownRecords.Count} dirty={st.HasDeferredWrite}({st.PendingCoalescedCount}) pendingRec={st.PendingFrame != null}");
            }
            return lines;
        }

        public ShardedSaveService(
            ISaveBucketStore store,
            IPlayerSession session,
            IEnumerable<ISaveableModel> models,
            IEnumerable<ISaveMigrator> migrators = null,
            IEventBus bus = null,
            IOperationTracer tracer = null,
            ISimulationFaultSource faults = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _bus = bus;
            _tracer = tracer;
            _faults = faults;

            foreach (SaveBucket b in Enum.GetValues(typeof(SaveBucket)))
                _buckets[b] = new BucketState(b);

            if (models != null)
            {
                foreach (var model in models)
                {
                    if (model == null || string.IsNullOrWhiteSpace(model.SaveKey))
                        throw new ArgumentException("SaveableModel requires a non-empty SaveKey.");
                    if (_modelsByKey.ContainsKey(model.SaveKey))
                        throw new ArgumentException($"Duplicate SaveKey registered: {model.SaveKey}");

                    _modelsByKey[model.SaveKey] = model;
                    _buckets[model.Bucket].Models.Add(model);
                }
            }

            if (migrators != null)
            {
                foreach (var m in migrators)
                    if (m != null) _migrators[(m.SaveKey, m.FromVersion)] = m;
            }

            if (_bus != null)
            {
                _pauseSub = _bus.Subscribe<AppPauseEvent>(e =>
                {
                    if (e.IsPaused && IsLoaded && HasPendingFlush && _activeBatch == null)
                        FlushPending();
                });
                _quitSub = _bus.Subscribe<AppQuitEvent>(_ =>
                {
                    if (IsLoaded && HasPendingFlush && _activeBatch == null)
                        FlushPending();
                });
            }
        }

        public Cysharp.Threading.Tasks.UniTask OnShutdownAsync(System.Threading.CancellationToken ct = default)
        {
            if (IsLoaded && HasPendingFlush && _activeBatch == null)
                FlushPending();
            return Cysharp.Threading.Tasks.UniTask.CompletedTask;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_guardingSession && _session is PlayerSessionService session)
                session.BeforeSessionChange -= FlushBeforeSessionChange;
            if (IsLoaded && HasPendingFlush && _activeBatch == null)
                FlushPending();
            _pauseSub?.Dispose();
            _quitSub?.Dispose();
        }

        private void FlushBeforeSessionChange()
        {
            if (!HasPendingFlush) return;
            if (_activeBatch != null)
                throw new InvalidOperationException("Finish the active SaveBatch before flushing pending progress.");

            if (RecoveryRequired && !RetryPendingRecovery().Succeeded)
                throw new InvalidOperationException("Recover the pending save frame before changing session.");
            var result = FlushPending();
            if (!result.Succeeded)
                throw new InvalidOperationException($"Cannot flush pending progress before changing session ({result.Reason}).");
            // A commit observer can enqueue another deferred edit during the flush.
            if (HasPendingFlush || RecoveryRequired || _activeBatch != null)
                throw new InvalidOperationException("New save work started during the flush. Retry the session change.");
        }

        public void LoadForCurrentSession()
        {
            if (_activeBatch != null)
                throw new InvalidOperationException("Cannot reload save while a SaveBatch is active.");
            FlushBeforeSessionChange();
            var owner = _session.Current;
            if (!owner.IsReady)
                throw new InvalidOperationException("Cannot load save before PlayerSession is ready.");

            LastLoadHadCorruption = false;
            IsLoaded = false;
            _loadedOwner = default;
            try
            {
                foreach (var kv in _buckets)
                    LoadBucket(ResolveBucketScope(owner.Scope.StorageId, kv.Key), kv.Value);
                if (!_session.IsCurrent(owner))
                    throw new InvalidOperationException("PlayerSession changed during save load.");
                _loadedOwner = owner;
                IsLoaded = true;
            }
            catch
            {
                // Never expose a mix of two accounts or allow a partial load to be committed.
                foreach (var state in _buckets.Values)
                    ClearLoadedState(state);
                throw;
            }
        }

        /// <summary>
        /// SaveBucket.Prefs is device-owned (Ch 9.1) so switching accounts never wipes audio/graphics preferences.
        /// </summary>
        public static string ResolveBucketScope(string playerStorageScopeId, SaveBucket bucket)
            => bucket == SaveBucket.Prefs ? DevicePrefsScopeId : playerStorageScopeId;

        public long GetSequence(SaveBucket bucket) => _buckets[bucket].Sequence;

        public ISaveBatch BeginBatch(SaveBucket bucket)
        {
            if (!IsLoaded)
                throw new InvalidOperationException("SaveService has not loaded yet.");
            if (_activeBatch != null)
                throw new InvalidOperationException("Nested or concurrent SaveBatch is not supported.");

            var owner = _session.Current;
            if (!_session.IsCurrent(_loadedOwner) || !owner.Equals(_loadedOwner))
                throw new InvalidOperationException("Loaded save owner no longer matches active PlayerSession.");

            var state = _buckets[bucket];
            if (state.PendingFrame != null)
                throw new InvalidOperationException($"Bucket '{bucket}' has an indeterminate commit awaiting RetryPendingRecovery.");

            var batch = new ActiveBatch(this, state, owner);
            _activeBatch = batch;
            return batch;
        }

        public SaveCommitResult Commit(ISaveBatch batch)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (!ReferenceEquals(batch, _activeBatch))
                throw new InvalidOperationException("Batch does not belong to this active SaveService transaction.");

            var active = (ActiveBatch)batch;
            if (active.IsDisposed || active.IsCommitted)
                throw new InvalidOperationException("Batch was already finalized.");

            var state = active.BucketState;

            if (!_session.IsCurrent(active.Owner) || !active.Owner.Equals(_loadedOwner))
            {
                active.RollbackInternal();
                _activeBatch = null;
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged, state.Sequence);
            }

            if (state.PendingFrame != null)
            {
                active.RollbackInternal();
                _activeBatch = null;
                return new SaveCommitResult(SaveCommitStatus.Indeterminate, ErrorCode.SaveRecoveryRequired, state.Sequence);
            }

            var nextSequence = state.Sequence + 1;
            var nextSlot = state.ActiveSlot == 0 ? 1 : 0;
            var records = CaptureBucketRecords(state);

            BucketFrameCodec.Encode(_encodeScratch, state.Bucket, nextSequence, records);
            var encodedBytes = _encodeScratch.WrittenSpan;

            var remaining = _store is ICapacityCheckedBucketStore ? null : _store.GetRemainingCapacityBytes();
            var simStorageFull = _faults != null && _faults.IsActive && _faults.Current.StorageCapacity == SimulatedStorageCapacity.Full;
            if (simStorageFull || (remaining.HasValue && remaining.Value < encodedBytes.Length))
            {
                active.RollbackInternal();
                _activeBatch = null;
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_capacity_exceeded", state.Bucket.ToString());
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.StorageCapacityExceeded, state.Sequence);
            }

            BucketWriteOutcome outcome;
            if (_faults != null && _faults.IsActive && _faults.Current.StorageCommitMode != SimulatedStorageCommitMode.Normal)
            {
                outcome = _faults.Current.StorageCommitMode == SimulatedStorageCommitMode.Indeterminate
                    ? BucketWriteOutcome.Indeterminate
                    : BucketWriteOutcome.Failed;
            }
            else
            {
                outcome = _store.WriteSlotBytes(ResolveBucketScope(active.Owner.Scope.StorageId, state.Bucket), state.Bucket, nextSlot, encodedBytes);
            }

            if (outcome != BucketWriteOutcome.Succeeded && outcome != BucketWriteOutcome.Indeterminate)
            {
                active.RollbackInternal();
                _activeBatch = null;
                bool capacity = outcome == BucketWriteOutcome.CapacityExceeded;
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()),
                    capacity ? "save_capacity_exceeded" : "save_failed", state.Bucket.ToString());
                return new SaveCommitResult(SaveCommitStatus.NotCommitted,
                    capacity ? ErrorCode.StorageCapacityExceeded : ErrorCode.Unknown, state.Sequence);
            }

            if (outcome == BucketWriteOutcome.Indeterminate)
            {
                state.PendingFrame = encodedBytes.ToArray();
                state.PendingSlot = nextSlot;
                state.PendingSequence = nextSequence;
                state.PendingRecords = records;
                active.MarkFinalized();
                _activeBatch = null;
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_indeterminate", $"seq={nextSequence}");
                return new SaveCommitResult(SaveCommitStatus.Indeterminate, ErrorCode.SaveRecoveryRequired, state.Sequence);
            }

            CommitInMemoryState(state, nextSlot, nextSequence, records);
            state.HasDeferredWrite = false;
            state.PendingCoalescedCount = 0;
            active.MarkFinalized();
            _activeBatch = null;
            _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_committed", $"seq={nextSequence}");
            _bus?.Publish(new SaveBucketCommittedEvent(state.Bucket, nextSequence));
            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, nextSequence);
        }

        /// <summary>
        /// Commits mutations transactionally in memory without immediate storage I/O so high-frequency
        /// hybrid-casual interactions avoid per-tap serialization and MiniGame sync-storage stalls.
        /// CommercialLedger always falls back to immediate durable Commit.
        /// </summary>
        public SaveCommitResult CommitCoalesced(ISaveBatch batch)
        {
            if (batch == null) throw new ArgumentNullException(nameof(batch));
            if (!ReferenceEquals(batch, _activeBatch))
                throw new InvalidOperationException("Batch does not belong to this active SaveService transaction.");

            var active = (ActiveBatch)batch;
            if (active.IsDisposed || active.IsCommitted)
                throw new InvalidOperationException("Batch was already finalized.");

            var state = active.BucketState;
            if (state.Bucket == SaveBucket.CommercialLedger)
                return Commit(batch);

            if (!_session.IsCurrent(active.Owner) || !active.Owner.Equals(_loadedOwner))
            {
                active.RollbackInternal();
                _activeBatch = null;
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged, state.Sequence);
            }

            if (state.PendingFrame != null)
            {
                active.RollbackInternal();
                _activeBatch = null;
                return new SaveCommitResult(SaveCommitStatus.Indeterminate, ErrorCode.SaveRecoveryRequired, state.Sequence);
            }

            // Keep the previous rollback point intact until every dirty model has serialized.
            try
            {
                foreach (var model in active.DirtyModels)
                {
                    _modelScratch.Clear();
                    model.Serialize(_modelScratch);
                    _stagedSnapshots.Add(new KeyValuePair<string, byte[]>(model.SaveKey, _modelScratch.ToArray()));
                }
                if (!_session.IsCurrent(active.Owner))
                {
                    active.RollbackInternal();
                    _activeBatch = null;
                    return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged, state.Sequence);
                }
                foreach (var snapshot in _stagedSnapshots)
                    state.CommittedSnapshots[snapshot.Key] = snapshot.Value;
            }
            finally
            {
                _stagedSnapshots.Clear();
            }

            if (!_guardingSession && _session is PlayerSessionService session)
            {
                session.BeforeSessionChange += FlushBeforeSessionChange;
                _guardingSession = true;
            }
            state.HasDeferredWrite = true;
            state.PendingCoalescedCount++;
            active.MarkFinalized();
            _activeBatch = null;
            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, state.Sequence);
        }

        public SaveCommitResult FlushPending(SaveBucket? bucket = null)
        {
            if (!IsLoaded)
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.NotReady);
            if (_activeBatch != null)
                throw new InvalidOperationException("Cannot FlushPending while a SaveBatch is active.");

            var owner = _session.Current;
            if (!_session.IsCurrent(_loadedOwner) || !owner.Equals(_loadedOwner))
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged);

            long lastSeq = 0;
            foreach (var kv in _buckets)
            {
                if (bucket.HasValue && kv.Key != bucket.Value) continue;
                var state = kv.Value;
                if (!state.HasDeferredWrite) continue;

                if (state.PendingFrame != null)
                    return new SaveCommitResult(SaveCommitStatus.Indeterminate, ErrorCode.SaveRecoveryRequired, state.Sequence);

                var res = FlushBucketState(owner, state);
                if (!res.Succeeded)
                    return res;
                lastSeq = res.Sequence;
            }

            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, lastSeq);
        }

        private SaveCommitResult FlushBucketState(PlayerSessionSnapshot owner, BucketState state)
        {
            var nextSequence = state.Sequence + 1;
            var nextSlot = state.ActiveSlot == 0 ? 1 : 0;
            var records = CaptureBucketRecords(state);

            BucketFrameCodec.Encode(_encodeScratch, state.Bucket, nextSequence, records);
            var encodedBytes = _encodeScratch.WrittenSpan;

            var remaining = _store is ICapacityCheckedBucketStore ? null : _store.GetRemainingCapacityBytes();
            var simStorageFull = _faults != null && _faults.IsActive && _faults.Current.StorageCapacity == SimulatedStorageCapacity.Full;
            if (simStorageFull || (remaining.HasValue && remaining.Value < encodedBytes.Length))
            {
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_capacity_exceeded", state.Bucket.ToString());
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.StorageCapacityExceeded, state.Sequence);
            }

            BucketWriteOutcome outcome;
            if (_faults != null && _faults.IsActive && _faults.Current.StorageCommitMode != SimulatedStorageCommitMode.Normal)
            {
                outcome = _faults.Current.StorageCommitMode == SimulatedStorageCommitMode.Indeterminate
                    ? BucketWriteOutcome.Indeterminate
                    : BucketWriteOutcome.Failed;
            }
            else
            {
                outcome = _store.WriteSlotBytes(ResolveBucketScope(owner.Scope.StorageId, state.Bucket), state.Bucket, nextSlot, encodedBytes);
            }

            if (outcome != BucketWriteOutcome.Succeeded && outcome != BucketWriteOutcome.Indeterminate)
            {
                bool capacity = outcome == BucketWriteOutcome.CapacityExceeded;
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()),
                    capacity ? "save_capacity_exceeded" : "save_failed", state.Bucket.ToString());
                return new SaveCommitResult(SaveCommitStatus.NotCommitted,
                    capacity ? ErrorCode.StorageCapacityExceeded : ErrorCode.Unknown, state.Sequence);
            }

            if (outcome == BucketWriteOutcome.Indeterminate)
            {
                state.PendingFrame = encodedBytes.ToArray();
                state.PendingSlot = nextSlot;
                state.PendingSequence = nextSequence;
                state.PendingRecords = records;
                _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_indeterminate", $"seq={nextSequence}");
                return new SaveCommitResult(SaveCommitStatus.Indeterminate, ErrorCode.SaveRecoveryRequired, state.Sequence);
            }

            CommitInMemoryState(state, nextSlot, nextSequence, records);
            state.HasDeferredWrite = false;
            state.PendingCoalescedCount = 0;
            _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_flushed", $"seq={nextSequence}");
            _bus?.Publish(new SaveBucketCommittedEvent(state.Bucket, nextSequence));
            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, nextSequence);
        }

        public SaveCommitResult RetryPendingRecovery()
        {
            if (!IsLoaded)
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.NotReady);

            var owner = _session.Current;
            if (!_session.IsCurrent(_loadedOwner) || !owner.Equals(_loadedOwner))
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged);

            long lastSeq = 0;
            foreach (var kv in _buckets)
            {
                var state = kv.Value;
                if (state.PendingFrame == null) continue;

                BucketWriteOutcome outcome;
                if (_faults != null && _faults.IsActive && _faults.Current.StorageCommitMode != SimulatedStorageCommitMode.Normal)
                {
                    outcome = _faults.Current.StorageCommitMode == SimulatedStorageCommitMode.Indeterminate
                        ? BucketWriteOutcome.Indeterminate
                        : BucketWriteOutcome.Failed;
                }
                else
                {
                    var scope = ResolveBucketScope(owner.Scope.StorageId, state.Bucket);
                    try
                    {
                        // The last write may have consumed the remaining quota before its acknowledgement was lost.
                        if (MatchesPending(scope, state, out _))
                            outcome = BucketWriteOutcome.Succeeded;
                        else
                            outcome = _store.WriteSlotBytes(scope, state.Bucket, state.PendingSlot, state.PendingFrame);
                    }
                    catch (System.IO.IOException)
                    {
                        outcome = BucketWriteOutcome.Indeterminate;
                    }
                }

                if (outcome != BucketWriteOutcome.Succeeded)
                {
                    return new SaveCommitResult(
                        outcome == BucketWriteOutcome.Indeterminate ? SaveCommitStatus.Indeterminate : SaveCommitStatus.NotCommitted,
                        ErrorCode.SaveRecoveryRequired,
                        state.Sequence);
                }

                CommitInMemoryState(state, state.PendingSlot, state.PendingSequence, state.PendingRecords);
                lastSeq = state.Sequence;
                state.PendingFrame = null;
                state.PendingRecords = null;
                state.HasDeferredWrite = false;
                state.PendingCoalescedCount = 0;
                _bus?.Publish(new SaveBucketCommittedEvent(state.Bucket, state.Sequence));
            }

            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, lastSeq);
        }

        private bool MatchesPending(string scope, BucketState state, out byte[] previous)
        {
            previous = _store.ReadSlotBytes(scope, state.Bucket, state.ActiveSlot);
            if (previous != null && BucketFrameCodec.TryDecode(previous, state.Bucket, out var active))
            {
                if (active.Sequence != state.Sequence)
                    throw new System.IO.IOException("Active save slot changed during recovery.");
            }
            else if (state.Sequence != 0)
                throw new System.IO.IOException("Committed save slot is unavailable during recovery.");
            else
                previous = null;

            var current = _store.ReadSlotBytes(scope, state.Bucket, state.PendingSlot);
            if (current == null) return false;
            if (current.AsSpan().SequenceEqual(state.PendingFrame)) return true;
            if (BucketFrameCodec.TryDecode(current, state.Bucket, out var frame) && frame.Sequence >= state.PendingSequence)
                throw new System.IO.IOException("Save slot changed during recovery. Reload before continuing.");
            return false;
        }

        /// <summary>
        /// Restore each pending bucket independently. A storage error leaves the affected bucket locked.
        /// </summary>
        public void RollbackPendingRecovery()
        {
            if (!RecoveryRequired) return;
            if (!_session.IsCurrent(_loadedOwner))
                throw new InvalidOperationException("Cannot roll back a different save owner.");
            foreach (var kv in _buckets)
            {
                var state = kv.Value;
                if (state.PendingFrame == null) continue;
                var scope = ResolveBucketScope(_loadedOwner.Scope.StorageId, state.Bucket);
                if (MatchesPending(scope, state, out var previous))
                {
                    // Restore the inactive slot only. Keep the last committed slot intact even on failure.
                    if (previous == null)
                    {
                        BucketFrameCodec.Encode(_encodeScratch, state.Bucket, 0, Array.Empty<BucketRecordFrame>());
                        previous = _encodeScratch.ToArray();
                    }
                    var result = _store.WriteSlotBytes(scope, state.Bucket, state.PendingSlot, previous);
                    if (result != BucketWriteOutcome.Succeeded &&
                        !previous.AsSpan().SequenceEqual(_store.ReadSlotBytes(scope, state.Bucket, state.PendingSlot)))
                        throw new System.IO.IOException("Save rollback not confirmed. Recovery remains required.");
                }
                for (var i = 0; i < state.Models.Count; i++)
                {
                    var m = state.Models[i];
                    if (state.CommittedSnapshots.TryGetValue(m.SaveKey, out var snap))
                        m.Deserialize(snap, m.SchemaVersion);
                    else
                        m.ResetToDefault();
                }
                state.PendingFrame = null;
                state.PendingRecords = null;
            }
        }

        /// <summary>
        /// Resets ordinary player progress (HotProgress + ColdArchive) while strictly preserving device Prefs
        /// and (by default) CommercialLedger receipts/entitlements/pending orders (Ch 9.1 / Reference Matrix #11).
        /// </summary>
        public SaveCommitResult ResetProgress(bool preserveCommercialLedger = true)
        {
            if (!IsLoaded)
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.NotReady);
            if (_activeBatch != null)
                throw new InvalidOperationException("Cannot ResetProgress while a SaveBatch is active.");

            var owner = _session.Current;
            if (!_session.IsCurrent(_loadedOwner) || !owner.Equals(_loadedOwner))
                return new SaveCommitResult(SaveCommitStatus.NotCommitted, ErrorCode.OwnerChanged);

            var bucketsToReset = preserveCommercialLedger
                ? new[] { SaveBucket.HotProgress, SaveBucket.ColdArchive }
                : new[] { SaveBucket.HotProgress, SaveBucket.ColdArchive, SaveBucket.CommercialLedger };

            long lastSeq = 0;
            for (var b = 0; b < bucketsToReset.Length; b++)
            {
                var bucket = bucketsToReset[b];
                var state = _buckets[bucket];
                var savedUnknown = new Dictionary<string, BucketRecordFrame>(state.UnknownRecords, StringComparer.Ordinal);
                using var batch = BeginBatch(bucket);
                for (var i = 0; i < state.Models.Count; i++)
                {
                    var model = state.Models[i];
                    if (preserveCommercialLedger && model is ICommercialPreservingSaveModel preserving)
                        preserving.ResetNonCommercialState();
                    else
                        model.ResetToDefault();
                    batch.MarkDirty(model);
                }
                state.UnknownRecords.Clear();
                var res = Commit(batch);
                if (!res.Succeeded)
                {
                    // Only restore UnknownRecords on a clean rollback (NotCommitted).
                    // On Indeterminate, PendingFrame already dropped UnknownRecords so keeping them cleared
                    // prevents resurrecting deleted unknown records on the next commit after recovery.
                    if (res.Status != SaveCommitStatus.Indeterminate)
                    {
                        state.UnknownRecords.Clear();
                        foreach (var kv in savedUnknown) state.UnknownRecords[kv.Key] = kv.Value;
                    }
                    return res;
                }
                lastSeq = res.Sequence;
            }
            _tracer?.Record(OperationId.Compose("save", "reset_progress"), "progress_reset", $"preserveCommercial={preserveCommercialLedger}");
            return new SaveCommitResult(SaveCommitStatus.Committed, ErrorCode.None, lastSeq);
        }

        private static void ClearLoadedState(BucketState state)
        {
            state.Sequence = 0;
            state.ActiveSlot = 0;
            state.PendingFrame = null;
            state.PendingRecords = null;
            state.HasDeferredWrite = false;
            state.PendingCoalescedCount = 0;
            state.UnknownRecords.Clear();
            state.CommittedSnapshots.Clear();

            for (var i = 0; i < state.Models.Count; i++)
                state.Models[i].ResetToDefault();
        }

        private void LoadBucket(string scopeId, BucketState state)
        {
            ClearLoadedState(state);
            var raw0 = _store.ReadSlotBytes(scopeId, state.Bucket, 0);
            var raw1 = _store.ReadSlotBytes(scopeId, state.Bucket, 1);

            DecodedBucketFrame f0 = default;
            DecodedBucketFrame f1 = default;
            var ok0 = raw0 != null && BucketFrameCodec.TryDecode(raw0, state.Bucket, out f0);
            var ok1 = raw1 != null && BucketFrameCodec.TryDecode(raw1, state.Bucket, out f1);

            if ((!ok0 && raw0 != null) || (!ok1 && raw1 != null))
                LastLoadHadCorruption = true;

            if (!ok0 && !ok1)
            {
                if (raw0 != null || raw1 != null)
                {
                    _tracer?.Record(OperationId.Compose("save", state.Bucket.ToString()), "save_all_slots_corrupted", scopeId);
                }
                CaptureInitialModelSnapshots(state);
                return;
            }

            DecodedBucketFrame winner;
            if (ok0 && ok1)
            {
                if (f1.Sequence > f0.Sequence) { winner = f1; state.ActiveSlot = 1; }
                else { winner = f0; state.ActiveSlot = 0; }
            }
            else if (ok0) { winner = f0; state.ActiveSlot = 0; }
            else { winner = f1; state.ActiveSlot = 1; }

            state.Sequence = winner.Sequence;

            for (var i = 0; i < winner.Records.Count; i++)
            {
                var rec = winner.Records[i];
                if (!_modelsByKey.TryGetValue(rec.SaveKey, out var model) || model.Bucket != state.Bucket)
                {
                    state.UnknownRecords[rec.SaveKey] = rec;
                    continue;
                }

                // Never use a model hook to fill gaps in a registered migration chain.
                if (rec.SchemaVersion < model.SchemaVersion && model is ISelfMigratingSaveModel self &&
                    !HasExternalMigrator(rec.SaveKey) && self.TryMigrateFrom(rec.Payload, rec.SchemaVersion))
                    continue;

                var payload = MigratePayloadIfNeeded(rec.SaveKey, rec.SchemaVersion, model.SchemaVersion, rec.Payload, out var effectiveVersion);
                model.Deserialize(payload, effectiveVersion);
            }

            CaptureInitialModelSnapshots(state);
        }

        private bool HasExternalMigrator(string saveKey)
        {
            foreach (var key in _migrators.Keys)
                if (key.Key == saveKey) return true;
            return false;
        }

        private byte[] MigratePayloadIfNeeded(string saveKey, int fromVersion, int targetVersion, byte[] payload, out int effectiveVersion)
        {
            if (fromVersion > targetVersion)
                throw new InvalidOperationException($"Downgrade detected for '{saveKey}': persisted v{fromVersion} > runtime v{targetVersion}.");

            var curVer = fromVersion;
            var curBytes = payload ?? Array.Empty<byte>();
            while (curVer < targetVersion)
            {
                if (!_migrators.TryGetValue((saveKey, curVer), out var migrator))
                    throw new InvalidOperationException($"Missing ISaveMigrator for '{saveKey}' from v{curVer} towards v{targetVersion}.");
                if (migrator.ToVersion <= curVer)
                    throw new InvalidOperationException($"Invalid ISaveMigrator for '{saveKey}': ToVersion ({migrator.ToVersion}) must strictly exceed FromVersion ({curVer}).");
                if (migrator.ToVersion > targetVersion)
                    throw new InvalidOperationException($"Invalid ISaveMigrator for '{saveKey}': v{migrator.ToVersion} exceeds runtime v{targetVersion}.");
                curBytes = migrator.Migrate(curBytes) ?? Array.Empty<byte>();
                curVer = migrator.ToVersion;
            }
            effectiveVersion = curVer;
            return curBytes;
        }

        private void CaptureInitialModelSnapshots(BucketState state)
        {
            state.CommittedSnapshots.Clear();
            for (var i = 0; i < state.Models.Count; i++)
            {
                var m = state.Models[i];
                _modelScratch.Clear();
                m.Serialize(_modelScratch);
                state.CommittedSnapshots[m.SaveKey] = _modelScratch.ToArray();
            }
        }

        private List<BucketRecordFrame> CaptureBucketRecords(BucketState state)
        {
            var records = new List<BucketRecordFrame>(state.Models.Count + state.UnknownRecords.Count);
            for (var i = 0; i < state.Models.Count; i++)
            {
                var m = state.Models[i];
                _modelScratch.Clear();
                m.Serialize(_modelScratch);
                records.Add(new BucketRecordFrame(m.SaveKey, m.SchemaVersion, _modelScratch.ToArray()));
            }
            foreach (var kv in state.UnknownRecords)
                records.Add(kv.Value);
            return records;
        }

        private static void CommitInMemoryState(BucketState state, int slot, long sequence, List<BucketRecordFrame> records)
        {
            state.ActiveSlot = slot;
            state.Sequence = sequence;
            for (var i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (state.CommittedSnapshots.ContainsKey(r.SaveKey))
                    state.CommittedSnapshots[r.SaveKey] = r.Payload;
            }
        }

        private void OnBatchDisposed(ActiveBatch batch)
        {
            if (ReferenceEquals(_activeBatch, batch))
                _activeBatch = null;
        }

        private sealed class BucketState
        {
            public SaveBucket Bucket { get; }
            public List<ISaveableModel> Models { get; } = new List<ISaveableModel>();
            public Dictionary<string, byte[]> CommittedSnapshots { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public Dictionary<string, BucketRecordFrame> UnknownRecords { get; } = new Dictionary<string, BucketRecordFrame>(StringComparer.Ordinal);
            public long Sequence;
            public int ActiveSlot;
            public byte[] PendingFrame;
            public int PendingSlot;
            public long PendingSequence;
            public List<BucketRecordFrame> PendingRecords;
            public bool HasDeferredWrite;
            public int PendingCoalescedCount;

            public BucketState(SaveBucket bucket) => Bucket = bucket;
        }

        private sealed class ActiveBatch : ISaveBatch
        {
            private readonly ShardedSaveService _ownerService;
            private readonly HashSet<ISaveableModel> _dirty = new HashSet<ISaveableModel>();

            public BucketState BucketState { get; }
            public PlayerSessionSnapshot Owner { get; }
            public SaveBucket Bucket => BucketState.Bucket;
            public IEnumerable<ISaveableModel> DirtyModels => _dirty;
            public bool IsCommitted { get; private set; }
            public bool IsDisposed { get; private set; }

            public ActiveBatch(ShardedSaveService ownerService, BucketState state, PlayerSessionSnapshot owner)
            {
                _ownerService = ownerService;
                BucketState = state;
                Owner = owner;
            }

            public void MarkDirty(ISaveableModel model)
            {
                if (IsDisposed || IsCommitted)
                    throw new ObjectDisposedException(nameof(ActiveBatch));
                if (model == null) throw new ArgumentNullException(nameof(model));
                if (model.Bucket != Bucket)
                    throw new InvalidOperationException($"Model '{model.SaveKey}' belongs to bucket '{model.Bucket}', not '{Bucket}'.");
                _dirty.Add(model);
            }

            public void MarkFinalized() => IsCommitted = true;

            public void RollbackInternal()
            {
                foreach (var m in _dirty)
                {
                    if (BucketState.CommittedSnapshots.TryGetValue(m.SaveKey, out var snap))
                        m.Deserialize(snap, m.SchemaVersion);
                    else
                        m.ResetToDefault();
                }
                _dirty.Clear();
                IsDisposed = true;
            }

            public void Dispose()
            {
                if (IsDisposed) return;
                if (!IsCommitted)
                    RollbackInternal();
                IsDisposed = true;
                _ownerService.OnBatchDisposed(this);
            }
        }
    }
}
