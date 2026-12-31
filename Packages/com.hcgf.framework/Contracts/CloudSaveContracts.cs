using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.CloudSave
{
    public enum DataAuthorityMode : byte
    {
        ModeA_PureOffline = 0,
        ModeB_LocalFirstCloudProgress = 1,
        ModeC_HybridAuthoritative = 2,
        ModeD_ServerAuthoritative = 3
    }

    public enum CloudConflictStrategy : byte
    {
        KeepRemote = 0,
        PreferLocalOverwrite = 1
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

    [HcgfCapability(ProviderCardinality.Single)]
    public interface ICloudSaveTransport
    {
        UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct);
        UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct);
        UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct);
    }

    /// <summary>
    /// Bucket-aware cloud transport supporting per-bucket CAS isolation (Mode C) and
    /// server-authority token forwarding (Mode D).
    /// </summary>
    public interface IBucketedCloudSaveTransport : ICloudSaveTransport
    {
        UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, SaveBucket bucket, CancellationToken ct);
        UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(string storageScopeId, SaveBucket bucket, long expectedVersion, string payloadBase64, string serverAuthorityToken, CancellationToken ct);
    }

    public interface ICloudSaveService
    {
        DataAuthorityMode Mode { get; set; }
        CloudSaveDocument LastConflictRemoteDocument { get; }
        long LastKnownServerVersion { get; }
        long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress);
        UniTask<OperationResult<CloudSaveDocument>> PullAsync(CancellationToken ct = default);
        UniTask<OperationResult<CloudSaveDocument>> PullBucketAsync(SaveBucket bucket, CancellationToken ct = default);
        UniTask<OperationResult<long>> PushWithCasAsync(
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            CancellationToken ct = default);
        UniTask<OperationResult<long>> PushBucketWithCasAsync(
            SaveBucket bucket,
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            string serverAuthorityToken = null,
            CancellationToken ct = default);
    }

    public interface IGuestAccountMigrationService
    {
        DataAuthorityMode Mode { get; set; }
        UniTask<OperationResult> MigrateGuestAccountAsync(
            PlatformScope guestScope,
            PlatformScope authScope,
            OperationId migrationId,
            CancellationToken ct = default);
    }

    /// <summary>
    /// L0 business-facing online cloud save &amp; guest migration facade hiding Base64 encoding
    /// and OperationId ceremony while retaining full CAS conflict and authority-mode guarantees.
    /// </summary>
    public interface ICloud
    {
        DataAuthorityMode Mode { get; set; }
        long LastKnownVersion { get; }
        long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress);
        UniTask<OperationResult<CloudSaveDocument>> PullAsync(SaveBucket? bucket = null, CancellationToken ct = default);
        UniTask<OperationResult<long>> PushAsync(
            ReadOnlyMemory<byte> payload,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            SaveBucket? bucket = null,
            string serverAuthorityToken = null,
            CancellationToken ct = default);
        UniTask<OperationResult<long>> PushBase64Async(
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            SaveBucket? bucket = null,
            string serverAuthorityToken = null,
            CancellationToken ct = default);
        UniTask<OperationResult> MigrateGuestAsync(
            PlatformScope guestScope,
            PlatformScope authScope,
            string migrationKey = null,
            CancellationToken ct = default);
        ICloudSaveService SaveSync { get; }
        IGuestAccountMigrationService Migration { get; }
    }
}
