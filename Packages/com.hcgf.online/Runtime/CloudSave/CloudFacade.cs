using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Online.CloudSave
{
    /// <summary>
    /// L0 online cloud save &amp; guest migration facade over CloudSaveSyncService and GuestAccountMigrationService.
    /// </summary>
    public sealed class CloudFacade : ICloud
    {
        public ICloudSaveService SaveSync { get; }
        public IGuestAccountMigrationService Migration { get; }

        public DataAuthorityMode Mode
        {
            get => SaveSync.Mode;
            set
            {
                SaveSync.Mode = value;
                if (Migration != null) Migration.Mode = value;
            }
        }

        public long LastKnownVersion => SaveSync.LastKnownServerVersion;

        public CloudFacade(ICloudSaveService saveSync, IGuestAccountMigrationService migration = null)
        {
            SaveSync = saveSync ?? throw new ArgumentNullException(nameof(saveSync));
            Migration = migration;
        }

        public long GetKnownVersion(string scopeId, SaveBucket bucket = SaveBucket.HotProgress)
            => SaveSync.GetKnownVersion(scopeId, bucket);

        public UniTask<OperationResult<CloudSaveDocument>> PullAsync(SaveBucket? bucket = null, CancellationToken ct = default)
            => bucket.HasValue
                ? SaveSync.PullBucketAsync(bucket.Value, ct)
                : SaveSync.PullAsync(ct);

        public UniTask<OperationResult<long>> PushAsync(
            ReadOnlyMemory<byte> payload,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            SaveBucket? bucket = null,
            string serverAuthorityToken = null,
            CancellationToken ct = default)
        {
            var base64 = payload.IsEmpty ? string.Empty : Convert.ToBase64String(payload.ToArray());
            return PushBase64Async(base64, conflictStrategy, bucket, serverAuthorityToken, ct);
        }

        public UniTask<OperationResult<long>> PushBase64Async(
            string payloadBase64,
            CloudConflictStrategy conflictStrategy = CloudConflictStrategy.KeepRemote,
            SaveBucket? bucket = null,
            string serverAuthorityToken = null,
            CancellationToken ct = default)
            => bucket.HasValue
                ? SaveSync.PushBucketWithCasAsync(bucket.Value, payloadBase64, conflictStrategy, serverAuthorityToken, ct)
                : SaveSync.PushWithCasAsync(payloadBase64, conflictStrategy, ct);

        public UniTask<OperationResult> MigrateGuestAsync(
            PlatformScope guestScope,
            PlatformScope authScope,
            string migrationKey = null,
            CancellationToken ct = default)
        {
            if (Migration == null)
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

            OperationId opId;
            if (string.IsNullOrWhiteSpace(migrationKey))
                opId = OperationId.Compose("migrate", Guid.NewGuid().ToString("N"));
            else if (!OperationId.TryParse(migrationKey, out opId))
                return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));

            return Migration.MigrateGuestAccountAsync(guestScope, authScope, opId, ct);
        }
    }
}
