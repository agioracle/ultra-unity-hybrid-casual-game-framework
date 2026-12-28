using System;
using System.Collections.Generic;
using HCGF.Contracts.Monetization;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Save;

namespace HCGF.Online.CloudSave
{
    /// <summary>
    /// Focused same-platform guest-to-authenticated account migration service.
    /// Migrates local A/B bucket frames (preserving non-empty CommercialLedger safety) alongside remote BFF scope migration.
    /// </summary>
    public sealed class GuestAccountMigrationService : IGuestAccountMigrationService
    {
        private readonly ICloudSaveTransport _transport;
        private readonly IPlayerSession _session;
        private readonly ISaveBucketStore _localStore;
        private readonly ISaveService _saveService;
        private readonly ISimulationFaultSource _faults;
        private int _isMigrating;
        private static readonly SaveBucket[] PlayerBuckets =
            { SaveBucket.HotProgress, SaveBucket.ColdArchive, SaveBucket.CommercialLedger };

        public DataAuthorityMode Mode { get; set; } = DataAuthorityMode.ModeB_LocalFirstCloudProgress;

        public GuestAccountMigrationService(
            ICloudSaveTransport transport,
            IPlayerSession session,
            ISaveBucketStore localStore = null,
            ISaveService saveService = null,
            ISimulationFaultSource faults = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _localStore = localStore;
            _saveService = saveService;
            _faults = faults;
        }

        public async UniTask<OperationResult> MigrateGuestAccountAsync(
            PlatformScope guestScope,
            PlatformScope authScope,
            OperationId migrationId,
            CancellationToken ct = default)
        {
            if (!guestScope.IsValid || !authScope.IsValid || !migrationId.IsValid || guestScope.Equals(authScope))
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (!string.Equals(guestScope.GameId, authScope.GameId, StringComparison.Ordinal) ||
                !string.Equals(guestScope.PlatformKey, authScope.PlatformKey, StringComparison.Ordinal))
                return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
            if (Mode != DataAuthorityMode.ModeA_PureOffline && _faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
            var owner = _session.Current;
            if (!owner.IsReady || !owner.IsAuthenticated || !owner.Scope.Equals(authScope))
                return OperationResult.Rejected(ErrorCode.OwnerChanged);
            if (_saveService?.RecoveryRequired == true)
                return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
            ct.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref _isMigrating, 1, 0) != 0)
                return OperationResult.Unavailable(ErrorCode.Busy);

            bool localPhase = false;
            try
            {
                // Preflight ALL local buckets for both guest and destination BEFORE committing any irreversible
                // remote guest retirement. Never leave the guest tombstoned on BFF when local merge cannot proceed.
                if (_localStore != null)
                {
                    localPhase = true;
                    for (int i = 0; i < PlayerBuckets.Length; i++)
                    {
                        var bucket = PlayerBuckets[i];
                        var guestBytes = SelectBestSlotBytes(_localStore, guestScope.StorageId, bucket, out var guestFrame, out var damaged);
                        if (damaged) return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);

                        if (bucket == SaveBucket.CommercialLedger && guestFrame.Records != null)
                        {
                            foreach (var record in guestFrame.Records)
                            {
                                if (record.SaveKey != PendingPurchaseOrder.LedgerKey) continue;
                                var orders = new List<PendingPurchaseOrder>();
                                if (!PendingPurchaseOrder.TryReadLedger(record.Payload, record.SchemaVersion, orders))
                                    return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                                foreach (var order in orders)
                                    if (!order.IsTerminal)
                                        return OperationResult.PendingRecovery(new ErrorCode("order_pending"), order.OrderId);
                            }
                        }

                        if (guestBytes == null) continue;
                        var existingBytes = SelectBestSlotBytes(_localStore, authScope.StorageId, bucket, out _, out damaged);
                        if (damaged) return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                        if (existingBytes != null && bucket == SaveBucket.CommercialLedger &&
                            guestFrame.Records.Count > 0 && !guestBytes.AsSpan().SequenceEqual(existingBytes))
                            return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                    }
                    localPhase = false;
                }
                // Never expose guest bytes to a destination before remote ownership is confirmed.
                // A partial local write can be retried with the same remote operation id.
                if (Mode != DataAuthorityMode.ModeA_PureOffline)
                {
                    var remote = await _transport.MigrateGuestAsync(guestScope.StorageId, authScope.StorageId, migrationId.Value, ct);
                    if (!remote.Succeeded) return remote;
                }

                ct.ThrowIfCancellationRequested();
                if (!_session.IsCurrent(owner))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, migrationId.Value);
                if (_saveService?.RecoveryRequired == true)
                    return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);

                if (_localStore == null) return OperationResult.Completed(migrationId.Value);
                localPhase = true;
                var copies = new byte[PlayerBuckets.Length][];
                var slots = new int[PlayerBuckets.Length];
                for (int i = 0; i < PlayerBuckets.Length; i++)
                {
                    var bucket = PlayerBuckets[i];
                    var guest = SelectBestSlotBytes(_localStore, guestScope.StorageId, bucket, out var frame, out var damaged);
                    if (damaged) return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                    if (guest == null) continue;
                    var existing = SelectBestSlotBytes(_localStore, authScope.StorageId, bucket, out _, out damaged);
                    if (damaged) return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                    if (existing != null)
                    {
                        // A matching frame is a completed step of an earlier attempt.
                        if (bucket == SaveBucket.CommercialLedger && frame.Records.Count > 0 &&
                            !guest.AsSpan().SequenceEqual(existing))
                            return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                        continue;
                    }
                    copies[i] = guest;
                    slots[i] = (int)(frame.Sequence & 1);
                }
                for (int i = 0; i < PlayerBuckets.Length; i++)
                {
                    if (copies[i] == null) continue;
                    var outcome = _localStore.WriteSlotBytes(authScope.StorageId, PlayerBuckets[i], slots[i], copies[i]);
                    if (outcome != BucketWriteOutcome.Succeeded)
                        return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                }
                _saveService?.LoadForCurrentSession();
                if (!_session.IsCurrent(owner))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, migrationId.Value);
                if (_saveService?.RecoveryRequired == true || _saveService is ShardedSaveService { LastLoadHadCorruption: true })
                    return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                _localStore.DeleteScope(guestScope.StorageId);
                return OperationResult.Completed(migrationId.Value);
            }
            catch (Exception error) when (localPhase && (error is System.IO.IOException || error is UnauthorizedAccessException))
            {
                // Remote migration may already be committed. Never report local cleanup as complete.
                return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
            }
            finally
            {
                Interlocked.Exchange(ref _isMigrating, 0);
            }
        }

        private static byte[] SelectBestSlotBytes(ISaveBucketStore store, string scopeId, SaveBucket bucket, out DecodedBucketFrame winningFrame, out bool damaged)
        {
            winningFrame = default;
            var raw0 = store.ReadSlotBytes(scopeId, bucket, 0);
            var raw1 = store.ReadSlotBytes(scopeId, bucket, 1);
            DecodedBucketFrame f0 = default;
            DecodedBucketFrame f1 = default;
            var ok0 = raw0 != null && BucketFrameCodec.TryDecode(raw0, bucket, out f0);
            var ok1 = raw1 != null && BucketFrameCodec.TryDecode(raw1, bucket, out f1);

            // A first-write rollback leaves a valid empty baseline, not player progress.
            if (ok0 && f0.Sequence == 0 && f0.Records.Count == 0) { ok0 = false; raw0 = null; }
            if (ok1 && f1.Sequence == 0 && f1.Records.Count == 0) { ok1 = false; raw1 = null; }
            damaged = !ok0 && !ok1 && (raw0 != null || raw1 != null);
            if (ok0 && ok1)
            {
                if (f1.Sequence > f0.Sequence) { winningFrame = f1; return raw1; }
                winningFrame = f0; return raw0;
            }
            if (ok0) { winningFrame = f0; return raw0; }
            if (ok1) { winningFrame = f1; return raw1; }
            return null;
        }
    }
}
