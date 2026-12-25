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
        private readonly Dictionary<(string ScopeId, SaveBucket Bucket), long> _knownVersions =
            new Dictionary<(string, SaveBucket), long>();

        public DataAuthorityMode Mode { get; set; } = DataAuthorityMode.ModeB_LocalFirstCloudProgress;

        public long LastKnownServerVersion =>
            _session.Current.IsReady && _knownVersions.TryGetValue((_session.Current.Scope.StorageId, SaveBucket.HotProgress), out var v) ? v : 0L;

        public long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress)
            => !string.IsNullOrEmpty(scopeId) && _knownVersions.TryGetValue((scopeId, bucket), out var v) ? v : 0L;

        public CloudSyncService(
            ICloudSaveTransport transport,
            IPlayerSession session,
            ISimulationFaultSource faults = null,
            ISaveBucketStore localStore = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _faults = faults;
            _localStore = localStore;
        }

        public async UniTask<OperationResult<CloudSaveDocument>> PullAsync(CancellationToken ct = default)
        {
            if (Mode == DataAuthorityMode.ModeA_PureOffline)
                return OperationResult<CloudSaveDocument>.Completed(default, "offline_noop");
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.Current.IsReady)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NotReady);

            var snap = _session.Current;
            var res = await _transport.GetLatestAsync(snap.Scope.StorageId, ct);
            if (res.Succeeded && _session.IsCurrent(snap))
                _knownVersions[(snap.Scope.StorageId, SaveBucket.HotProgress)] = res.Value.Version;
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

            var put = await _transport.PutCasAsync(scopeId, expectedVersion, payloadBase64, ct);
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
                var remoteVer = put.Value.RemoteDocument.Version;
                _knownVersions[key] = remoteVer;
                if (conflictStrategy == CloudConflictStrategy.PreferLocalOverwrite && Mode != DataAuthorityMode.ModeD_ServerAuthoritative)
                {
                    var retry = await _transport.PutCasAsync(scopeId, remoteVer, payloadBase64, ct);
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

            // Step 1: Migrate valid highest-sequence local bucket frames if destination auth scope has no existing local progress
            if (_localStore != null)
            {
                foreach (var bucket in new[] { SaveBucket.HotProgress, SaveBucket.ColdArchive, SaveBucket.CommercialLedger })
                {
                    var dstHasData = _localStore.ReadSlotBytes(authScope.StorageId, bucket, 0) != null ||
                                     _localStore.ReadSlotBytes(authScope.StorageId, bucket, 1) != null;
                    if (dstHasData) continue;

                    var raw0 = _localStore.ReadSlotBytes(guestScope.StorageId, bucket, 0);
                    var raw1 = _localStore.ReadSlotBytes(guestScope.StorageId, bucket, 1);
                    DecodedBucketFrame f0 = default;
                    DecodedBucketFrame f1 = default;
                    var ok0 = raw0 != null && BucketFrameCodec.TryDecode(raw0, bucket, out f0);
                    var ok1 = raw1 != null && BucketFrameCodec.TryDecode(raw1, bucket, out f1);

                    byte[] winningBytes = null;
                    if (ok0 && ok1) winningBytes = f1.Sequence > f0.Sequence ? raw1 : raw0;
                    else if (ok0) winningBytes = raw0;
                    else if (ok1) winningBytes = raw1;

                    if (winningBytes != null)
                    {
                        var wr = _localStore.WriteSlotBytes(authScope.StorageId, bucket, 0, winningBytes);
                        if (wr != BucketWriteOutcome.Succeeded)
                            return OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, migrationId.Value);
                    }
                }
            }

            // Step 2: Migrate remote cloud scope (skip in Mode A pure offline)
            if (Mode != DataAuthorityMode.ModeA_PureOffline)
            {
                var remote = await _transport.MigrateGuestAsync(guestScope.StorageId, authScope.StorageId, migrationId.Value, ct);
                if (!remote.Succeeded) return remote;
            }

            // Step 3: Tombstone / clear local guest scope after successful migration
            _localStore?.DeleteScope(guestScope.StorageId);
            return OperationResult.Completed(migrationId.Value);
        }
    }
}
