#if HCGF_HAS_YOOASSET
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.YooAsset
{
    public sealed class YooAssetService : IAssetService, IMemoryPressureResponder
    {
        private readonly string _packageName;
        public int Order => 25;

        public YooAssetService(string packageName = "DefaultPackage") => _packageName = packageName;

        public bool ContainsAddress(string address)
        {
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            return pkg != null && !string.IsNullOrEmpty(address) && pkg.CheckLocationValid(address);
        }

        public async UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class
        {
            ct.ThrowIfCancellationRequested();
            var pkg = global::YooAsset.YooAssets.GetPackage(_packageName);
            var handle = pkg.LoadAssetAsync(address, typeof(T));
            while (!handle.IsDone)
            {
                if (ct.IsCancellationRequested)
                {
                    handle.Release();
                    ct.ThrowIfCancellationRequested();
                }
                await UniTask.Yield();
            }
            if (handle.Status != global::YooAsset.EOperationStatus.Succeed || !(handle.AssetObject is T typed))
            {
                var err = handle.LastError;
                handle.Release();
                throw new InvalidOperationException($"YooAsset load failed for '{address}' as '{typeof(T).Name}': {err}");
            }
            return new AssetLease<T>(address, typed, () => handle.Release());
        }

        public async UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default)
        {
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            if (pkg == null) return;
            var dl = pkg.CreateResourceDownloader(groupId, 4, 2);
            if (dl.TotalDownloadCount == 0) return;
            dl.BeginDownload();
            while (!dl.IsDone)
            {
                if (ct.IsCancellationRequested)
                {
                    dl.CancelDownload();
                    ct.ThrowIfCancellationRequested();
                }
                await UniTask.Yield();
            }
            if (dl.Status != global::YooAsset.EOperationStatus.Succeed)
                throw new InvalidOperationException($"YooAsset preload failed for tag '{groupId}': {dl.Error}");
        }

        public async UniTask UnloadUnusedAsync(CancellationToken ct = default)
        {
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            if (pkg == null) return;
            var op = pkg.UnloadUnusedAssetsAsync();
            while (!op.IsDone) await UniTask.Yield();
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => UnloadUnusedAsync(ct);
    }

    [HcgfProvider(Contract = typeof(IAssetService), Id = "hcgf.assets.yooasset", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class YooAssetProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<YooAssetService, IAssetService, IMemoryPressureResponder>();
            registrar.RegisterSingleton<TagPreloadService, IPreloadService>();
        }
    }
}
#endif
