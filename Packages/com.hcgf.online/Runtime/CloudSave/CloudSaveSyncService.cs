using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;

namespace HCGF.Online.CloudSave
{
    /// <summary>
    /// Focused 4-mode CAS optimistic-concurrency cloud save coordinator:
    /// - Mode A (PureOffline): zero network traffic.
    /// - Mode B (LocalFirstCloudProgress): local-first CAS progress sync.
    /// - Mode C (HybridAuthoritative): HotProgress allows local-first CAS; CommercialLedger is server-authoritative.
    /// - Mode D (ServerAuthoritative): forbids blind client overwrites without an authoritative server token.
    /// Guest account migration is cleanly separated into GuestAccountMigrationService.
    /// </summary>
    public sealed class CloudSaveSyncService : ICloudSaveService
    {
        private readonly ICloudSaveTransport _transport;
        private readonly IPlayerSession _session;
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<(string ScopeId, SaveBucket Bucket), long> _knownVersions =
            new Dictionary<(string, SaveBucket), long>();

        public DataAuthorityMode Mode { get; set; } = DataAuthorityMode.ModeB_LocalFirstCloudProgress;
        public CloudSaveDocument LastConflictRemoteDocument { get; private set; }

        public long LastKnownServerVersion =>
            _session.Current.IsReady && _knownVersions.TryGetValue((_session.Current.Scope.StorageId, SaveBucket.HotProgress), out var v) ? v : 0L;

        public long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress)
            => !string.IsNullOrEmpty(scopeId) && _knownVersions.TryGetValue((scopeId, bucket), out var v) ? v : 0L;

        public CloudSaveSyncService(
            ICloudSaveTransport transport,
            IPlayerSession session,
            ISimulationFaultSource faults = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _faults = faults;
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

            if (Mode == DataAuthorityMode.ModeC_HybridAuthoritative && bucket == SaveBucket.CommercialLedger)
                return OperationResult<long>.Rejected(ErrorCode.PolicySuppressed, "commercial_ledger_server_authoritative");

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
    }
}
