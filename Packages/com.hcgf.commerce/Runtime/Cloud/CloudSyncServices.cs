using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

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
    /// CAS optimistic-concurrency cloud save coordinator supporting Data Modes A/B/C/D,
    /// 409 conflict resolution, and idempotent guest-to-authenticated account migration.
    /// </summary>
    public sealed class CloudSyncService
    {
        private readonly ICloudSaveTransport _transport;
        private readonly IPlayerSession _session;
        private readonly ISimulationFaultSource _faults;

        public DataAuthorityMode Mode { get; set; } = DataAuthorityMode.ModeB_LocalFirstCloudProgress;
        public long LastKnownServerVersion { get; private set; }

        public CloudSyncService(ICloudSaveTransport transport, IPlayerSession session, ISimulationFaultSource faults = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _faults = faults;
        }

        public async UniTask<OperationResult<CloudSaveDocument>> PullAsync(CancellationToken ct = default)
        {
            if (Mode == DataAuthorityMode.ModeA_PureOffline)
                return OperationResult<CloudSaveDocument>.Completed(default, "offline_noop");
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.Current.IsReady)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NotReady);

            var res = await _transport.GetLatestAsync(_session.Current.Scope.StorageId, ct);
            if (res.Succeeded) LastKnownServerVersion = res.Value.Version;
            return res;
        }

        public async UniTask<OperationResult<long>> PushWithCasAsync(
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            CancellationToken ct = default)
        {
            if (Mode == DataAuthorityMode.ModeA_PureOffline)
                return OperationResult<long>.Completed(LastKnownServerVersion, "offline_noop");
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return OperationResult<long>.Unavailable(ErrorCode.NetworkUnavailable);
            if (!_session.Current.IsReady)
                return OperationResult<long>.Unavailable(ErrorCode.NotReady);

            var scopeId = _session.Current.Scope.StorageId;
            var put = await _transport.PutCasAsync(scopeId, LastKnownServerVersion, payloadBase64, ct);
            if (!put.Succeeded) return OperationResult<long>.Rejected(put.Reason);

            if (put.Value.Succeeded)
            {
                LastKnownServerVersion = put.Value.NewVersion;
                return OperationResult<long>.Completed(LastKnownServerVersion);
            }

            if (put.Value.Conflict)
            {
                LastKnownServerVersion = put.Value.RemoteDocument.Version;
                if (conflictStrategy == CloudConflictStrategy.PreferLocalOverwrite)
                {
                    var retry = await _transport.PutCasAsync(scopeId, LastKnownServerVersion, payloadBase64, ct);
                    if (retry.Succeeded && retry.Value.Succeeded)
                    {
                        LastKnownServerVersion = retry.Value.NewVersion;
                        return OperationResult<long>.Completed(LastKnownServerVersion);
                    }
                }
                return OperationResult<long>.Rejected(new ErrorCode("cloud_version_conflict"), LastKnownServerVersion.ToString());
            }

            return OperationResult<long>.Rejected(ErrorCode.Unknown);
        }

        public UniTask<OperationResult> MigrateGuestAccountAsync(PlatformScope guestScope, PlatformScope authScope, OperationId migrationId, CancellationToken ct = default)
        {
            if (!guestScope.IsValid || !authScope.IsValid || !migrationId.IsValid)
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            // Enforce platform isolation: guest migration only within the same platform ecosystem
            if (!string.Equals(guestScope.PlatformKey, authScope.PlatformKey, StringComparison.Ordinal))
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden"));
            return _transport.MigrateGuestAsync(guestScope.StorageId, authScope.StorageId, migrationId.Value, ct);
        }
    }
}
