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
            if (!resp.IsSuccess)
                return OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable);

            var obj = MiniJsonReader.ParseObject(resp.Body);
            var ver = obj.GetInt64("version");
            var payload = obj.GetString("payloadBase64", string.Empty);
            return OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(ver, payload));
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
                var remote = root.GetObject("remote") ?? root;
                var remVer = remote.GetInt64("version");
                var remPay = remote.GetString("payloadBase64", string.Empty);
                return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, remVer, new CloudSaveDocument(remVer, remPay)));
            }
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult<CloudPutOutcome>.Rejected(ErrorCode.PolicySuppressed);
            if (!resp.IsSuccess)
                return OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable);

            var newVer = MiniJsonReader.ParseObject(resp.Body).GetInt64("version");
            return OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, newVer, new CloudSaveDocument(newVer, payloadBase64)));
        }

        public async UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            var guestTok = await _bff.EnsureScopeTokenAsync(fromGuestScopeId, ct);
            var body = string.IsNullOrEmpty(guestTok)
                ? $"{{\"fromGuestScopeId\":\"{MiniJsonReader.EscapeString(fromGuestScopeId)}\",\"migrationId\":\"{MiniJsonReader.EscapeString(migrationId)}\"}}"
                : $"{{\"fromGuestScopeId\":\"{MiniJsonReader.EscapeString(fromGuestScopeId)}\",\"fromGuestToken\":\"{MiniJsonReader.EscapeString(guestTok)}\",\"migrationId\":\"{MiniJsonReader.EscapeString(migrationId)}\"}}";
            var resp = await _bff.PostAuthenticatedAsync(toAuthScopeId, "/v1/account/migrate-guest", body, allowRetry: true, ct: ct);
            if (resp.StatusCode == 403)
                return OperationResult.Rejected(ErrorCode.PlatformUnsupported, "cross_platform_migration_forbidden");
            if (IsTerminalClientRejection(resp.StatusCode))
                return OperationResult.Rejected(ErrorCode.VerificationFailed, "guest_migration_rejected");
            return resp.IsSuccess ? OperationResult.Completed(migrationId) : OperationResult.Unavailable(ErrorCode.NetworkUnavailable);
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
