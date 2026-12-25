#if HCGF_HAS_YOOASSET
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Runtime.Lifecycle;
using UnityEngine.SceneManagement;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.YooAsset
{
    public sealed class YooAssetService : IAssetService, IMemoryPressureResponder
    {
        private readonly string _packageName;
        private readonly int _maxConcurrentDownloads;
        private readonly int _downloadRetryCount;
        public int Order => 25;

        public YooAssetService(
            string packageName = "DefaultPackage",
            int maxConcurrentDownloads = 4,
            int downloadRetryCount = 2)
        {
            _packageName = string.IsNullOrWhiteSpace(packageName) ? "DefaultPackage" : packageName.Trim();
            _maxConcurrentDownloads = Math.Max(1, maxConcurrentDownloads);
            _downloadRetryCount = Math.Max(0, downloadRetryCount);
        }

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
            var dl = pkg.CreateResourceDownloader(groupId, _maxConcurrentDownloads, _downloadRetryCount);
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

    /// <summary>
    /// YooAsset-backed ISceneService provider supporting serial transitions, duplicate additive guards,
    /// LifecycleScopeRegistry.SceneScope invalidation on Single loads, and clean scene unloading.
    /// </summary>
    public sealed class YooSceneService : ISceneService
    {
        private readonly string _packageName;
        private readonly LifecycleScopeRegistry _scopes;
        private readonly Dictionary<string, global::YooAsset.SceneHandle> _loadedHandles =
            new Dictionary<string, global::YooAsset.SceneHandle>(StringComparer.Ordinal);
        private bool _shuttingDown;
        private bool _isTransitioning;

        public YooSceneService(LifecycleScopeRegistry scopes = null, string packageName = "DefaultPackage")
        {
            _scopes = scopes;
            _packageName = string.IsNullOrWhiteSpace(packageName) ? "DefaultPackage" : packageName;
        }

        public async UniTask LoadSceneAsync(
            string location,
            SceneLoadMode mode = SceneLoadMode.Single,
            IProgress<float> progress = null,
            CancellationToken ct = default)
        {
            if (_shuttingDown) throw new InvalidOperationException("YooSceneService is shutting down.");
            if (_isTransitioning) throw new InvalidOperationException("A scene transition is already in progress.");
            if (string.IsNullOrWhiteSpace(location)) throw new ArgumentException("Scene location required.", nameof(location));
            ct.ThrowIfCancellationRequested();

            if (mode == SceneLoadMode.Additive && _loadedHandles.ContainsKey(location))
                throw new InvalidOperationException($"Scene '{location}' is already loaded.");

            _isTransitioning = true;
            try
            {
                if (mode == SceneLoadMode.Single)
                {
                    _scopes?.BeginSceneTransition();
                    _loadedHandles.Clear();
                }

                var pkg = global::YooAsset.YooAssets.GetPackage(_packageName);
                var unityMode = mode == SceneLoadMode.Additive ? LoadSceneMode.Additive : LoadSceneMode.Single;
                var handle = pkg.LoadSceneAsync(location, unityMode, suspendLoad: false);
                while (!handle.IsDone)
                {
                    if (ct.IsCancellationRequested)
                    {
                        handle.UnloadAsync();
                        ct.ThrowIfCancellationRequested();
                    }
                    progress?.Report(handle.Progress);
                    await UniTask.Yield();
                }

                if (handle.Status != global::YooAsset.EOperationStatus.Succeed)
                    throw new InvalidOperationException($"YooAsset scene load failed for '{location}': {handle.LastError}");

                _loadedHandles[location] = handle;
                progress?.Report(1f);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        public async UniTask UnloadSceneAsync(string location, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(location)) return;
            if (!_loadedHandles.TryGetValue(location, out var handle)) return;
            _loadedHandles.Remove(location);

            var op = handle.UnloadAsync();
            while (!op.IsDone)
            {
                ct.ThrowIfCancellationRequested();
                await UniTask.Yield();
            }
        }

        public UniTask ShutdownAsync(CancellationToken ct = default)
        {
            _shuttingDown = true;
            _scopes?.BeginSceneTransition();
            _loadedHandles.Clear();
            return UniTask.CompletedTask;
        }
    }

    [HcgfProvider(Contract = typeof(IAssetService), Id = "hcgf.assets.yooasset", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class YooAssetProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<YooAssetRuntimeSettings>();
            registrar.RegisterInstance(settings);
            registrar.RegisterFactory<YooAssetService>(_ =>
                new YooAssetService(settings.PackageName, settings.MaxConcurrentDownloads, settings.DownloadRetryCount));
            registrar.RegisterFactory<IAssetService>(r => r.Resolve<YooAssetService>());
            registrar.RegisterFactory<IMemoryPressureResponder>(r => r.Resolve<YooAssetService>());
            registrar.RegisterSingleton<TagPreloadService, IPreloadService>();
        }
    }

    [HcgfProvider(Contract = typeof(ISceneService), Id = "hcgf.scenes.yooasset", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class YooSceneProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<YooAssetRuntimeSettings>();
            registrar.RegisterFactory<YooSceneService>(r =>
            {
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                return new YooSceneService(scopes, settings.PackageName);
            });
            registrar.RegisterFactory<ISceneService>(r => r.Resolve<YooSceneService>());
        }
    }
}
#endif
