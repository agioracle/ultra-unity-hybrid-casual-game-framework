using System;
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
        private bool _isMigrating;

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
            if (!string.Equals(guestScope.PlatformKey, authScope.PlatformKey, StringComparison.Ordinal))
                return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
            if (Mode != DataAuthorityMode.ModeA_PureOffline && _faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
            if (_isMigrating)
                return OperationResult.Unavailable(ErrorCode.Busy);

            _isMigrating = true;
            try
            {
                var anySkippedNonEmptyGuestCommercial = false;
                if (_localStore != null)
                {
                    foreach (var bucket in new[] { SaveBucket.HotProgress, SaveBucket.ColdArchive, SaveBucket.CommercialLedger })
                    {
                        var guestWinning = SelectBestSlotBytes(_localStore, guestScope.StorageId, bucket, out var guestFrame);
                        if (guestWinning == null) continue;

                        var dstWinning = SelectBestSlotBytes(_localStore, authScope.StorageId, bucket, out var dstFrame);
                        var dstHasRealData = dstWinning != null && dstFrame.Sequence > 0 && dstFrame.Records != null && dstFrame.Records.Count > 0;
                        if (dstHasRealData)
                        {
                            if (bucket == SaveBucket.CommercialLedger && guestFrame.Records != null && guestFrame.Records.Count > 0)
                                anySkippedNonEmptyGuestCommercial = true;
                            continue;
                        }

                        var wr = _localStore.WriteSlotBytes(authScope.StorageId, bucket, 0, guestWinning);
                        if (wr != BucketWriteOutcome.Succeeded)
                            return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                    }
                }

                if (Mode != DataAuthorityMode.ModeA_PureOffline)
                {
                    var remote = await _transport.MigrateGuestAsync(guestScope.StorageId, authScope.StorageId, migrationId.Value, ct);
                    if (!remote.Succeeded) return remote;
                }

                if (!anySkippedNonEmptyGuestCommercial)
                    _localStore?.DeleteScope(guestScope.StorageId);

                if (_saveService != null && _session.Current.IsReady && _session.Current.Scope.Equals(authScope))
                    _saveService.LoadForCurrentSession();

                return OperationResult.Completed(migrationId.Value);
            }
            finally
            {
                _isMigrating = false;
            }
        }

        private static byte[] SelectBestSlotBytes(ISaveBucketStore store, string scopeId, SaveBucket bucket, out DecodedBucketFrame winningFrame)
        {
            winningFrame = default;
            var raw0 = store.ReadSlotBytes(scopeId, bucket, 0);
            var raw1 = store.ReadSlotBytes(scopeId, bucket, 1);
            DecodedBucketFrame f0 = default;
            DecodedBucketFrame f1 = default;
            var ok0 = raw0 != null && BucketFrameCodec.TryDecode(raw0, bucket, out f0);
            var ok1 = raw1 != null && BucketFrameCodec.TryDecode(raw1, bucket, out f1);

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
