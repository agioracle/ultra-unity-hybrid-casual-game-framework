using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Online.Simulation
{
    /// <summary>
    /// Development-only in-memory bucket-aware CloudSaveTransport honoring live ISimulationFaultSource
    /// (Offline / 409 Conflict). Excluded from Release builds by assembly defineConstraints and Roslyn HCGF003/006.
    /// </summary>
    public sealed class DevSimCloudSaveTransport : IBucketedCloudSaveTransport
    {
        private readonly ISimulationFaultSource _faults;
        private readonly Dictionary<(string Scope, SaveBucket Bucket), CloudSaveDocument> _docs =
            new Dictionary<(string, SaveBucket), CloudSaveDocument>();

        public DevSimCloudSaveTransport(ISimulationFaultSource faults = null) => _faults = faults;

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string storageScopeId, CancellationToken ct)
            => GetLatestBucketAsync(storageScopeId, SaveBucket.HotProgress, ct);

        public UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string storageScopeId, SaveBucket bucket, CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return UniTask.FromResult(OperationResult<CloudSaveDocument>.Unavailable(ErrorCode.NetworkUnavailable));
            return UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(_docs.TryGetValue((storageScopeId, bucket), out var d) ? d : default));
        }

        public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string storageScopeId, long expectedVersion, string payloadBase64, CancellationToken ct)
            => PutBucketCasAsync(storageScopeId, SaveBucket.HotProgress, expectedVersion, payloadBase64, null, ct);

        public UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(
            string storageScopeId,
            SaveBucket bucket,
            long expectedVersion,
            string payloadBase64,
            string serverAuthorityToken,
            CancellationToken ct)
        {
            if (_faults != null && _faults.IsActive)
            {
                if (_faults.Current.SimulateOffline)
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Unavailable(ErrorCode.NetworkUnavailable));
                if (_faults.Current.ForceCloud409Conflict)
                {
                    var forcedRemote = new CloudSaveDocument(expectedVersion + 1, "SIM_CONFLICT_REMOTE");
                    _docs[(storageScopeId, bucket)] = forcedRemote;
                    return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, forcedRemote.Version, forcedRemote)));
                }
            }

            var key = (storageScopeId, bucket);
            _docs.TryGetValue(key, out var cur);
            if (cur.Version != expectedVersion)
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, cur.Version, cur)));

            var next = new CloudSaveDocument(cur.Version + 1, payloadBase64);
            _docs[key] = next;
            return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, next.Version, next)));
        }

        public UniTask<OperationResult> MigrateGuestAsync(string fromGuestScopeId, string toAuthScopeId, string migrationId, CancellationToken ct)
        {
            foreach (SaveBucket b in Enum.GetValues(typeof(SaveBucket)))
            {
                if (_docs.TryGetValue((fromGuestScopeId, b), out var src) && !_docs.ContainsKey((toAuthScopeId, b)))
                    _docs[(toAuthScopeId, b)] = new CloudSaveDocument(1, src.PayloadBase64);
            }
            return UniTask.FromResult(OperationResult.Completed(migrationId));
        }
    }

    [HcgfProvider(Contract = typeof(ICloudSaveTransport), Id = "hcgf.online.cloud.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimCloudProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<ICloudSaveTransport>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimCloudSaveTransport(faults);
            });
        }
    }
}
