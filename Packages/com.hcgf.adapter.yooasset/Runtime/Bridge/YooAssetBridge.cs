#if HCGF_HAS_YOOASSET
using System;
using Files = global::YooAsset.FileSystemParameters;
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
        public int ActiveLeaseCount { get; private set; }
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
            if (!global::YooAsset.YooAssets.Initialized) return false;
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            return pkg != null && pkg.PackageValid && !string.IsNullOrEmpty(address) && pkg.CheckLocationValid(address);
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
            if (ct.IsCancellationRequested)
            {
                handle.Release();
                ct.ThrowIfCancellationRequested();
            }
            if (handle.Status != global::YooAsset.EOperationStatus.Succeed || !(handle.AssetObject is T typed))
            {
                var err = handle.LastError;
                handle.Release();
                throw new InvalidOperationException($"YooAsset load failed for '{address}' as '{typeof(T).Name}': {err}");
            }
            ActiveLeaseCount++;
            return new AssetLease<T>(address, typed, () =>
            {
                handle.Release();
                ActiveLeaseCount--;
            });
        }

        public async UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            if (pkg == null || !pkg.PackageValid) throw new InvalidOperationException($"Package '{_packageName}' is not initialized.");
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
            ct.ThrowIfCancellationRequested();
            if (dl.Status != global::YooAsset.EOperationStatus.Succeed)
                throw new InvalidOperationException($"YooAsset preload failed for tag '{groupId}': {dl.Error}");
        }

        public async UniTask UnloadUnusedAsync(CancellationToken ct = default)
        {
            if (!global::YooAsset.YooAssets.Initialized) return;
            var pkg = global::YooAsset.YooAssets.TryGetPackage(_packageName);
            if (pkg == null || !pkg.PackageValid) return;
            ct.ThrowIfCancellationRequested();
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

            var pkg = global::YooAsset.YooAssets.GetPackage(_packageName);
            var info = pkg.GetAssetInfo(location);
            if (info.IsInvalid) throw new InvalidOperationException($"Unknown scene '{location}'.");
            string key = info.AssetPath;
            if (mode == SceneLoadMode.Additive && _loadedHandles.ContainsKey(key))
                throw new InvalidOperationException($"Scene '{location}' is already loaded.");

            _isTransitioning = true;
            try
            {
                if (mode == SceneLoadMode.Single)
                {
                    _scopes?.BeginSceneTransition();
                    _loadedHandles.Clear();
                }

                var unityMode = mode == SceneLoadMode.Additive ? LoadSceneMode.Additive : LoadSceneMode.Single;
                var handle = pkg.LoadSceneAsync(location, unityMode, suspendLoad: false);
                // A Unity scene load cannot be interrupted. Drain it before rolling back
                // additive loads so an immediate retry never races an orphaned scene.
                Exception progressError = null;
                while (!handle.IsDone)
                {
                    if (progressError == null && !ct.IsCancellationRequested)
                    {
                        try { progress?.Report(handle.Progress); }
                        catch (Exception ex) { progressError = ex; }
                    }
                    await UniTask.Yield();
                }
                if (handle.Status != global::YooAsset.EOperationStatus.Succeed)
                {
                    var err = handle.LastError;
                    try
                    {
                        var cleanup = handle.UnloadAsync();
                        if (cleanup != null)
                            while (!cleanup.IsDone) await UniTask.Yield();
                    }
                    catch (Exception) { }
                    throw new InvalidOperationException($"YooAsset scene load failed for '{location}': {err}");
                }

                if (_shuttingDown)
                {
                    if (mode == SceneLoadMode.Additive)
                        await UnloadTrackedAsync(key, handle);
                    throw new OperationCanceledException(ct);
                }

                _loadedHandles[key] = handle;
                if (progressError == null && !ct.IsCancellationRequested)
                {
                    try { progress?.Report(1f); }
                    catch (Exception ex) { progressError = ex; }
                }
                if (mode == SceneLoadMode.Additive && (ct.IsCancellationRequested || progressError != null || _shuttingDown))
                {
                    await UnloadTrackedAsync(key, handle);
                    if (progressError != null) throw progressError;
                    throw new OperationCanceledException(ct);
                }
                if (progressError != null) throw progressError;
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        public async UniTask UnloadSceneAsync(string location, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(location)) return;
            if (_loadedHandles.Count == 0) return;
            var info = global::YooAsset.YooAssets.GetPackage(_packageName).GetAssetInfo(location);
            if (info.IsInvalid || !_loadedHandles.TryGetValue(info.AssetPath, out var handle)) return;
            if (_isTransitioning) throw new InvalidOperationException("A scene transition is already in progress.");
            ct.ThrowIfCancellationRequested();
            _isTransitioning = true;
            try { await UnloadTrackedAsync(info.AssetPath, handle); }
            finally { _isTransitioning = false; }
        }

        private async UniTask UnloadTrackedAsync(string location, global::YooAsset.SceneHandle handle)
        {
            var op = handle.UnloadAsync();
            while (!op.IsDone) await UniTask.Yield();
            if (op.Status != global::YooAsset.EOperationStatus.Succeed)
                throw new InvalidOperationException($"Failed to unload '{location}': {op.Error}");
            _loadedHandles.Remove(location);
        }

        public UniTask ShutdownAsync(CancellationToken ct = default)
        {
            _shuttingDown = true;
            _scopes?.BeginSceneTransition();
            _loadedHandles.Clear();
            return UniTask.CompletedTask;
        }
    }

    /// <summary>
    /// Stage 0 blocking boot step that initializes YooAssets, creates/initializes the configured
    /// ResourcePackage using YooInitParametersFactory.SelectProfile, updates version/manifest,
    /// and queues BootPreloadTags onto IPreloadService.
    /// </summary>
    public sealed class YooAssetBootStep : IDependentBootStep
    {
        private readonly YooAssetRuntimeSettings _settings;
        private readonly IPreloadService _preload;
        private readonly HcgfPlatforms _platform;

        public string Name => "YooAsset.Initialize";
        public string Description => "Initialize YooAsset resource package and manifest.";
        public string StepId => "hcgf.yooasset.init";
        public BootStage Stage => BootStage.Stage0_Blocking;
        public int Order => -50;
        public bool RequiresPrivacyConsent => false;
        public bool AllowDegradedFailure => false;
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();

        public YooAssetBootStep(YooAssetRuntimeSettings settings, IPreloadService preload = null, HcgfPlatforms platform = HcgfPlatforms.Editor)
        {
            _settings = settings ?? new YooAssetRuntimeSettings();
            _preload = preload;
            _platform = platform;
        }

        private sealed class Remote : global::YooAsset.IRemoteServices
        {
            private readonly string _main, _fallback;
            public Remote(YooInitProfile profile)
            {
                _main = profile.RemoteBaseUrl.TrimEnd('/');
                _fallback = string.IsNullOrWhiteSpace(profile.FallbackBaseUrl) ? _main : profile.FallbackBaseUrl.TrimEnd('/');
            }
            public string GetRemoteMainURL(string fileName) => _main + "/" + fileName;
            public string GetRemoteFallbackURL(string fileName) => _fallback + "/" + fileName;
        }

        private global::YooAsset.InitializeParameters Parameters(YooInitProfile profile)
        {
            switch (profile.PlayMode)
            {
                case YooPlayModeChoice.EditorSimulate:
                    var result = global::YooAsset.EditorSimulateModeHelper.SimulateBuild(profile.PackageName);
                    return new global::YooAsset.EditorSimulateModeParameters
                    {
                        EditorFileSystemParameters = Files.CreateDefaultEditorFileSystemParameters(result.PackageRootDirectory)
                    };
                case YooPlayModeChoice.WebRemote:
                    var web = new global::YooAsset.WebPlayModeParameters();
                    if (string.IsNullOrWhiteSpace(profile.RemoteBaseUrl))
                        web.WebServerFileSystemParameters = Files.CreateDefaultWebServerFileSystemParameters();
                    else
                        web.WebRemoteFileSystemParameters = Files.CreateDefaultWebRemoteFileSystemParameters(new Remote(profile));
                    return web;
                case YooPlayModeChoice.HostRemote:
                    return new global::YooAsset.HostPlayModeParameters
                    {
                        BuildinFileSystemParameters = (_platform & HcgfPlatforms.Editor) != 0 ? null : Files.CreateDefaultBuildinFileSystemParameters(),
                        CacheFileSystemParameters = Files.CreateDefaultCacheFileSystemParameters(new Remote(profile),
                            packageRoot: (_platform & HcgfPlatforms.Editor) != 0 ? _settings.EditorRemoteCacheRoot : null)
                    };
                default:
                    return new global::YooAsset.OfflinePlayModeParameters
                    {
                        BuildinFileSystemParameters = Files.CreateDefaultBuildinFileSystemParameters(
                            packageRoot: (_platform & HcgfPlatforms.Editor) != 0 ? _settings.EditorOfflinePackageRoot : null)
                    };
            }
        }

        public async UniTask ExecuteAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (!global::YooAsset.YooAssets.Initialized)
                global::YooAsset.YooAssets.Initialize();

            var profile = YooInitParametersFactory.SelectProfile(_platform, _settings);
            var pkg = global::YooAsset.YooAssets.TryGetPackage(profile.PackageName)
                ?? global::YooAsset.YooAssets.CreatePackage(profile.PackageName);

            if (pkg.InitializeStatus != global::YooAsset.EOperationStatus.Succeed)
            {
                var initOp = pkg.InitializeAsync(Parameters(profile));
                while (!initOp.IsDone) await UniTask.Yield();
                ct.ThrowIfCancellationRequested();
                if (initOp.Status != global::YooAsset.EOperationStatus.Succeed)
                    throw new InvalidOperationException($"YooAsset package '{profile.PackageName}' init failed: {initOp.Error}");
            }

            var verOp = pkg.RequestPackageVersionAsync();
            while (!verOp.IsDone)
            {
                ct.ThrowIfCancellationRequested();
                await UniTask.Yield();
            }
            if (verOp.Status != global::YooAsset.EOperationStatus.Succeed)
                throw new InvalidOperationException($"YooAsset package '{profile.PackageName}' version request failed: {verOp.Error}");

            var manOp = pkg.UpdatePackageManifestAsync(verOp.PackageVersion);
            while (!manOp.IsDone)
            {
                ct.ThrowIfCancellationRequested();
                await UniTask.Yield();
            }
            if (manOp.Status != global::YooAsset.EOperationStatus.Succeed)
                throw new InvalidOperationException($"YooAsset package '{profile.PackageName}' manifest update failed: {manOp.Error}");

            ct.ThrowIfCancellationRequested();
            if (_settings.SetAsDefaultPackage) global::YooAsset.YooAssets.SetDefaultPackage(pkg);
            if (_preload != null && _settings.BootPreloadTags != null && _settings.BootPreloadTags.Length > 0)
                _preload.EnqueueTags(_settings.BootPreloadTags);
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
            registrar.RegisterFactory<IBootStep>(r =>
            {
                r.TryResolve<IPreloadService>(out var preload);
                return new YooAssetBootStep(settings, preload, context.ActivePlatform);
            });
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
