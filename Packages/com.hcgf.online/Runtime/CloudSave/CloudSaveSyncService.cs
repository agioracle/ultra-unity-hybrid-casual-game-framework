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
        private readonly HashSet<(string ScopeId, SaveBucket Bucket)> _unresolved = new HashSet<(string, SaveBucket)>();
        private readonly HashSet<(string ScopeId, SaveBucket Bucket)> _busy = new HashSet<(string, SaveBucket)>();
        private PlayerSessionSnapshot _conflictOwner;
        private CloudSaveDocument _lastConflict;
        private SaveBucket _conflictBucket;
        public CloudSaveDocument LastConflictRemoteDocument =>
            _conflictOwner.IsReady && _session.IsCurrent(_conflictOwner) ? _lastConflict : default;

        private void Accept((string ScopeId, SaveBucket Bucket) key, long version)
        {
            _knownVersions[key] = version;
            _unresolved.Remove(key);
            if (_conflictBucket == key.Bucket && _conflictOwner.IsReady && _conflictOwner.Scope.StorageId == key.ScopeId)
            {
                _lastConflict = default;
                _conflictOwner = default;
            }
        }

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
            if (bucket != SaveBucket.HotProgress && !(_transport is IBucketedCloudSaveTransport))
                return OperationResult<CloudSaveDocument>.Rejected(ErrorCode.PlatformUnsupported);
            var key = (snap.Scope.StorageId, bucket);
            if (!_busy.Add(key)) return OperationResult<CloudSaveDocument>.Rejected(ErrorCode.Busy);
            try
            {
                var res = _transport is IBucketedCloudSaveTransport bucketed
                    ? await bucketed.GetLatestBucketAsync(snap.Scope.StorageId, bucket, ct)
                    : await _transport.GetLatestAsync(snap.Scope.StorageId, ct);
                ct.ThrowIfCancellationRequested();
                if (!_session.IsCurrent(snap))
                    return OperationResult<CloudSaveDocument>.Rejected(ErrorCode.OwnerChanged);
                if (res.Succeeded) Accept(key, res.Value.Version);
                return res;
            }
            finally { _busy.Remove(key); }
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
            {
                var current = _session.Current;
                var version = current.IsReady ? GetKnownVersion(current.Scope.StorageId, bucket) : 0L;
                return OperationResult<long>.Completed(version, "offline_noop");
            }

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
            if (!(_transport is IBucketedCloudSaveTransport) &&
                (bucket != SaveBucket.HotProgress || Mode == DataAuthorityMode.ModeD_ServerAuthoritative))
                return OperationResult<long>.Rejected(ErrorCode.PlatformUnsupported);

            _knownVersions.TryGetValue(key, out var expectedVersion);
            var conflict = new ErrorCode("cloud_version_conflict");
            // Observing a 409 version is not permission to overwrite it on the next tap.
            if (_unresolved.Contains(key) && conflictStrategy != CloudConflictStrategy.PreferLocalOverwrite)
                return OperationResult<long>.Rejected(conflict, expectedVersion.ToString());
            if (!_busy.Add(key)) return OperationResult<long>.Rejected(ErrorCode.Busy);
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    var put = _transport is IBucketedCloudSaveTransport bucketed
                        ? await bucketed.PutBucketCasAsync(scopeId, bucket, expectedVersion, payloadBase64, serverAuthorityToken, ct)
                        : await _transport.PutCasAsync(scopeId, expectedVersion, payloadBase64, ct);
                    if (!_session.IsCurrent(snap))
                        return OperationResult<long>.PendingRecovery(ErrorCode.OwnerChanged);
                    if (!put.Succeeded)
                        return put.Status == OperationStatus.Unavailable
                            ? OperationResult<long>.Unavailable(put.Reason)
                            : OperationResult<long>.Rejected(put.Reason);
                    if (put.Value.Succeeded)
                    {
                        Accept(key, put.Value.NewVersion);
                        return OperationResult<long>.Completed(put.Value.NewVersion);
                    }
                    if (!put.Value.Conflict) return OperationResult<long>.Rejected(ErrorCode.Unknown);
                    _conflictOwner = snap;
                    _conflictBucket = bucket;
                    _lastConflict = put.Value.RemoteDocument;
                    _unresolved.Add(key);
                    _knownVersions[key] = expectedVersion = _lastConflict.Version;
                    if (attempt != 0 || conflictStrategy != CloudConflictStrategy.PreferLocalOverwrite ||
                        Mode == DataAuthorityMode.ModeD_ServerAuthoritative)
                        return OperationResult<long>.Rejected(conflict, expectedVersion.ToString());
                }
            }
            finally { _busy.Remove(key); }
        }
    }
}
