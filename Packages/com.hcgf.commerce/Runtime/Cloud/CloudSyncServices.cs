using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Save;

namespace HCGF.Commerce.Cloud
{
    public enum DataAuthorityMode : byte
    {
        ModeA_PureOffline = 0,
        ModeB_LocalFirstCloudProgress = 1,
        ModeC_HybridAuthoritative = 2,
        ModeD_ServerAuthoritative = 3
    }

    public readonly struct CloudSaveDocument
    {
        public long Version { get; }
        public string PayloadBase64 { get; }

        public CloudSaveDocument(long version, string payloadBase64)
        {
            Version = version;
            PayloadBase64 = payloadBase64 ?? string.Empty;
        }
    }

    public readonly struct CloudPutOutcome
    {
        public bool Succeeded { get; }
        public bool Conflict { get; }
        public long NewVersion { get; }
        public CloudSaveDocument RemoteDocument { get; }

        public CloudPutOutcome(bool succeeded, bool conflict, long newVersion, CloudSaveDocument remoteDocument = default)
        {
            Succeeded = succeeded;
            Conflict = conflict;
            NewVersion = newVersion;
            RemoteDocument = remoteDocument;
        }
    }

    public interface ICloudSaveTransport
    {
        UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct);
        UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct);
        UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct);
    }

    /// <summary>
    /// Extended bucket-aware cloud transport supporting per-bucket CAS isolation (Mode C) and
    /// server-authority token forwarding (Mode D) while preserving backwards compatibility with ICloudSaveTransport.
    /// </summary>
    public interface IBucketedCloudSaveTransport : ICloudSaveTransport
    {
        UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, SaveBucket bucket, CancellationToken ct);
        UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(string storageScopeId, SaveBucket bucket, long expectedVersion, string payloadBase64, string serverAuthorityToken, CancellationToken ct);
    }

    public enum CloudConflictStrategy : byte
    {
        KeepRemote = 0,
        PreferLocalOverwrite = 1
    }

    /// <summary>
    /// CAS optimistic-concurrency cloud save coordinator enforcing REAL behavioral separation across all 4 Data Modes (Ch 9.2):
    /// - Mode A (PureOffline): zero network traffic.
    /// - Mode B (LocalFirstCloudProgress): local-first CAS progress sync.
    /// - Mode C (HybridAuthoritative): HotProgress allows local-first CAS; CommercialLedger is server-authoritative (client overwrite rejected).
    /// - Mode D (ServerAuthoritative): forbids client blind progress overwrites without an authoritative server lease token.
    /// Also performs local ISaveBucketStore guest-to-auth bucket migration alongside remote BFF migration (Ch 11).
    /// </summary>
    public sealed class CloudSyncService
    {
        private readonly ICloudSaveTransport _transport;
        private readonly IPlayerSession _session;
        private readonly ISimulationFaultSource _faults;
        private readonly ISaveBucketStore _localStore;
        private readonly ISaveService _saveService;
        private readonly Dictionary<(string ScopeId, SaveBucket Bucket), long> _knownVersions =
            new Dictionary<(string, SaveBucket), long>();
        private bool _isMigrating;

        public DataAuthorityMode Mode { get; set; } = DataAuthorityMode.ModeB_LocalFirstCloudProgress;
        public CloudSaveDocument LastConflictRemoteDocument { get; private set; }

        public long LastKnownServerVersion =>
            _session.Current.IsReady && _knownVersions.TryGetValue((_session.Current.Scope.StorageId, SaveBucket.HotProgress), out var v) ? v : 0L;

        public long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress)
            => !string.IsNullOrEmpty(scopeId) && _knownVersions.TryGetValue((scopeId, bucket), out var v) ? v : 0L;

        public CloudSyncService(
            ICloudSaveTransport transport,
            IPlayerSession session,
            ISimulationFaultSource faults = null,
            ISaveBucketStore localStore = null,
            ISaveService saveService = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _faults = faults;
            _localStore = localStore;
            _saveService = saveService;
        }

        public UniTask<OperationResult<CloudSaveDocument>> PullAsync(CancellationToken ct = default)
            => PullBucketAsync(SaveBucket.HotProgress, ct);

        public async UniTask<OperationResult<CloudSaveDocument>> PullBucketAsync(SaveBucket bucket, CancellationToken ct = default)
        {
            if (Mode == DataAuthorityMode.ModeA_PureOffline)
                return OperationResult<CloudSaveDocument>.Completed(default, "offline_noop");
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.Current.IsReady)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NotReady);

            var snap = _session.Current;
            var res = _transport is IBucketedCloudSaveTransport bucketed
                ? await bucketed.GetLatestBucketAsync(snap.Scope.StorageId, bucket, ct)
                : await _transport.GetLatestAsync(snap.Scope.StorageId, ct);
            if (res.Succeeded && _session.IsCurrent(snap))
                _knownVersions[(snap.Scope.StorageId, bucket)] = res.Value.Version;
            return res;
        }

        public UniTask<OperationResult<long>> PushWithCasAsync(
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            CancellationToken ct = default)
            => PushBucketWithCasAsync(SaveBucket.HotProgress, payloadBase64, conflictStrategy, serverAuthorityToken: null, ct);

        public async UniTask<OperationResult<long>> PushBucketWithCasAsync(
            SaveBucket bucket,
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            string serverAuthorityToken = null,
            CancellationToken ct = default)
        {
            if (Mode == DataAuthorityMode.ModeA_PureOffline)
                return OperationResult<long>.Completed(LastKnownServerVersion, "offline_noop");

            // Mode C: CommercialLedger & authoritative assets are strictly server-authoritative (no client overwrite!)
            if (Mode == DataAuthorityMode.ModeC_HybridAuthoritative && bucket == SaveBucket.CommercialLedger)
                return OperationResult<long>.Rejected(ErrorCode.PolicySuppressed, "commercial_ledger_server_authoritative");

            // Mode D: All client progress writes require server authority (forbid blind client overwrites)
            if (Mode == DataAuthorityMode.ModeD_ServerAuthoritative && string.IsNullOrWhiteSpace(serverAuthorityToken))
                return OperationResult<long>.Rejected(ErrorCode.PolicySuppressed, "server_authoritative_write_required");

            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult<long>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.Current.IsReady)
                return OperationResult<long>.Unavailable(ErrorCode.NotReady);

            var snap = _session.Current;
            var scopeId = snap.Scope.StorageId;
            var key = (scopeId, bucket);
            _knownVersions.TryGetValue(key, out var expectedVersion);

            var put = _transport is IBucketedCloudSaveTransport bucketedPut
                ? await bucketedPut.PutBucketCasAsync(scopeId, bucket, expectedVersion, payloadBase64, serverAuthorityToken, ct)
                : await _transport.PutCasAsync(scopeId, expectedVersion, payloadBase64, ct);
            if (!put.Succeeded)
            {
                return put.Status == OperationStatus.Unavailable
                    ? OperationResult<long>.Unavailable(put.Reason)
                    : OperationResult<long>.Rejected(put.Reason);
            }
            if (!_session.IsCurrent(snap))
                return OperationResult<long>.PendingRecovery(ErrorCode.OwnerChanged);

            if (put.Value.Succeeded)
            {
                _knownVersions[key] = put.Value.NewVersion;
                return OperationResult<long>.Completed(put.Value.NewVersion);
            }

            if (put.Value.Conflict)
            {
                LastConflictRemoteDocument = put.Value.RemoteDocument;
                var remoteVer = put.Value.RemoteDocument.Version;
                _knownVersions[key] = remoteVer;
                if (conflictStrategy == CloudConflictStrategy.PreferLocalOverwrite && Mode != DataAuthorityMode.ModeD_ServerAuthoritative)
                {
                    var retry = _transport is IBucketedCloudSaveTransport bucketedRetry
                        ? await bucketedRetry.PutBucketCasAsync(scopeId, bucket, remoteVer, payloadBase64, serverAuthorityToken, ct)
                        : await _transport.PutCasAsync(scopeId, remoteVer, payloadBase64, ct);
                    if (!_session.IsCurrent(snap))
                        return OperationResult<long>.PendingRecovery(ErrorCode.OwnerChanged);
                    if (retry.Succeeded && retry.Value.Succeeded)
                    {
                        _knownVersions[key] = retry.Value.NewVersion;
                        return OperationResult<long>.Completed(retry.Value.NewVersion);
                    }
                }
                return OperationResult<long>.Rejected(new ErrorCode("cloud_version_conflict"), remoteVer.ToString());
            }

            return OperationResult<long>.Rejected(ErrorCode.Unknown);
        }

        /// <summary>
        /// Migrates BOTH local player buckets (HotProgress / ColdArchive / CommercialLedger) and remote BFF scope
        /// within the same platform ecosystem (App / WeChat / Douyin strictly isolated).
        /// </summary>
        public async UniTask<OperationResult> MigrateGuestAccountAsync(PlatformScope guestScope, PlatformScope authScope, OperationId migrationId, CancellationToken ct = default)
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
                // Step 1: Migrate valid highest-sequence local bucket frames without ever silently destroying guest CommercialLedger!
                if (_localStore != null)
                {
                    foreach (var bucket in new[] { SaveBucket.HotProgress, SaveBucket.ColdArchive, SaveBucket.CommercialLedger })
                    {
                        var guestWinning = SelectBestSlotBytes(_localStore, guestScope.StorageId, bucket, out var guestFrame);
                        if (guestWinning == null) continue;

                        var dstWinning = SelectBestSlotBytes(_localStore, authScope.StorageId, bucket, out var dstFrame);
                        // Only skip overwriting destination if destination already has meaningful persisted data (Sequence > 0 & non-empty records)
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

                // Step 2: Migrate remote cloud scope (skip in Mode A pure offline)
                if (Mode != DataAuthorityMode.ModeA_PureOffline)
                {
                    var remote = await _transport.MigrateGuestAsync(guestScope.StorageId, authScope.StorageId, migrationId.Value, ct);
                    if (!remote.Succeeded) return remote;
                }

                // Step 3: Only tombstone local guest scope if no guest CommercialLedger records would be silently destroyed!
                if (!anySkippedNonEmptyGuestCommercial)
                    _localStore?.DeleteScope(guestScope.StorageId);

                // Reload SaveService if currently signed into authScope so in-memory models reflect migrated data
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
