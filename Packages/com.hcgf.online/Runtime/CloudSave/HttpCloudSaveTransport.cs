using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;

namespace HCGF.Online.CloudSave
{
    /// <summary>
    /// Focused HTTP transport implementing IBucketedCloudSaveTransport over IBffHttpClient.
    /// Zero auth/clock/IAP logic — strictly handles /v1/save and /v1/account/migrate-guest.
    /// </summary>
    public sealed class HttpCloudSaveTransport : IBucketedCloudSaveTransport
    {
        private readonly IBffHttpClient _bff;

        public HttpCloudSaveTransport(IBffHttpClient bff)
            => _bff = bff ?? throw new ArgumentNullException(nameof(bff));

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
            => GetLatestBucketAsync(storageScopeId, SaveBucket.HotProgress, ct);

        public async UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, SaveBucket bucket, CancellationToken ct)
        {
            var path = bucket == SaveBucket.HotProgress
                ? "/v1/save"
                : "/v1/save?bucket=" + Uri.EscapeDataString(bucket.ToString());
            var resp = await _bff.GetAuthenticatedAsync(storageScopeId, path, allowRetry: true, ct: ct);
            if (resp.StatusCode == 409 &&
                string.Equals(MiniJsonReader.ParseObject(resp.Body).GetString("error"), "guest_already_migrated", StringComparison.Ordinal))
                return OperationResult<CloudSaveDocument>.Rejected(ErrorCode.OwnerChanged);
            if (!resp.IsSuccess)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);

            return TryReadDocument(MiniJsonReader.ParseObject(resp.Body), storageScopeId, bucket, out var document)
                ? OperationResult<CloudSaveDocument>.Completed(document)
                : OperationResult<CloudSaveDocument>.Rejected(ErrorCode.VerificationFailed);
        }

        private static bool TryReadDocument(MiniJsonObject obj, string owner, SaveBucket bucket, out CloudSaveDocument document)
        {
            document = default;
            if (obj == null || !obj.TryGetString("scopeId", out var scope) || scope != owner ||
                !obj.TryGetInt64("version", out var version) || version < 0 ||
                !obj.TryGetString("payloadBase64", out var payload)) return false;
            // The original unbucketed API represented HotProgress only.
            if (obj.ContainsKey("bucket")
                ? !obj.TryGetString("bucket", out var name) || name != bucket.ToString()
                : bucket != SaveBucket.HotProgress) return false;
            document = new CloudSaveDocument(version, payload);
            return true;
        }

        public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
            => PutBucketCasAsync(storageScopeId, SaveBucket.HotProgress, expectedVersion, payloadBase64, null, ct);

        public async UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(
            string storageScopeId,
            SaveBucket bucket,
            long expectedVersion,
            string payloadBase64,
            string serverAuthorityToken,
            CancellationToken ct)
        {
            var body = $"{{\"bucket\":\"{MiniJsonReader.EscapeString(bucket.ToString())}\",\"expectedVersion\":{expectedVersion},\"payloadBase64\":\"{MiniJsonReader.EscapeString(payloadBase64)}\"}}";
            Dictionary<string, string> extra = null;
            if (!string.IsNullOrWhiteSpace(serverAuthorityToken))
            {
                extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["X-Server-Authority-Token"] = serverAuthorityToken
                };
            }

            var resp = await _bff.PostAuthenticatedAsync(storageScopeId, "/v1/save", body, allowRetry: false, extraHeaders: extra, ct: ct);
            if (resp.StatusCode == 409)
            {
                var root = MiniJsonReader.ParseObject(resp.Body);
                if (root.GetString("error") == "guest_already_migrated")
                    return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.OwnerChanged);
                var remote = root.ContainsKey("remote") ? root.GetObject("remote") : root;
                if (!TryReadDocument(remote, storageScopeId, bucket, out var current))
                    return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.VerificationFailed);
                return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, current.Version, current));
            }
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.PolicySuppressed);
            if (!resp.IsSuccess)
                return OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable);

            if (!TryReadDocument(MiniJsonReader.ParseObject(resp.Body), storageScopeId, bucket, out var saved) ||
                saved.Version <= 0 || saved.Version - 1 != expectedVersion || saved.PayloadBase64 != (payloadBase64 ?? string.Empty))
                return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.VerificationFailed);
            return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, saved.Version, saved));
        }

        public async UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            for (int attempt = 0; ; attempt++)
            {
                var guestTok = await _bff.EnsureScopeTokenAsync(fromGuestScopeId, ct);
                if (string.IsNullOrWhiteSpace(guestTok))
                    return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
                var body = $"{{\"fromGuestScopeId\":\"{MiniJsonReader.EscapeString(fromGuestScopeId)}\",\"fromGuestToken\":\"{MiniJsonReader.EscapeString(guestTok)}\",\"migrationId\":\"{MiniJsonReader.EscapeString(migrationId)}\"}}";
                var resp = await _bff.PostAuthenticatedAsync(toAuthScopeId, "/v1/account/migrate-guest", body, allowRetry: true, ct: ct);
                if (resp.StatusCode == 401 && attempt == 0 &&
                    MiniJsonReader.ParseObject(resp.Body).GetString("error") == "guest_session_proof_required")
                {
                    var refreshed = await _bff.AuthenticateScopeAsync(fromGuestScopeId, ct: ct);
                    if (!refreshed.Succeeded) return refreshed;
                    continue;
                }
                if (resp.StatusCode == 403)
                    return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
                if (IsTerminalClientRejection(resp.StatusCode))
                    return OperationResult.Rejected(ErrorCode.VerificationFailed, "guest_migration_rejected");
                if (!resp.IsSuccess) return OperationResult.Unavailable(ErrorCode.NetworkUnavailable);

                var ack = MiniJsonReader.ParseObject(resp.Body);
                if (!ack.TryGetString("status", out var status) || status != "migrated" ||
                    !ack.TryGetString("migrationId", out var id) || id != migrationId ||
                    !ack.TryGetString("fromGuestScopeId", out var from) || from != fromGuestScopeId ||
                    !ack.TryGetString("toAuthScopeId", out var to) || to != toAuthScopeId)
                    return OperationResult.PendingRecovery(ErrorCode.VerificationFailed, migrationId);
                return OperationResult.Completed(migrationId);
            }
        }

        private static bool IsTerminalClientRejection(int statusCode)
            => statusCode == 400 || statusCode == 403 || statusCode == 404 || statusCode == 409 || statusCode == 422;
    }

    [HcgfProvider(Contract = typeof(ICloudSaveTransport), Id = "hcgf.online.cloud.http", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp | HcgfPlatforms.MiniGame)]
    [HcgfRequiresCapability(typeof(IBffHttpClient))]
    internal sealed class HttpCloudSaveProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<ICloudSaveTransport>(r => new HttpCloudSaveTransport(r.Resolve<IBffHttpClient>()));
        }
    }
}
