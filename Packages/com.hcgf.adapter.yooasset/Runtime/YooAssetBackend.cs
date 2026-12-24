using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;

#if HCGF_HAS_YOOASSET
[assembly: HcgfProviderAssembly]
#endif

namespace HCGF.Adapter.YooAsset
{
    public enum YooPlayModeChoice : byte
    {
        EditorSimulate = 0,
        OfflineBundle = 1,
        HostRemote = 2,
        WebRemote = 3
    }

    public readonly struct YooInitProfile
    {
        public string PackageName { get; }
        public YooPlayModeChoice PlayMode { get; }
        public string RemoteBaseUrl { get; }
        public string FallbackBaseUrl { get; }

        public YooInitProfile(string packageName, YooPlayModeChoice playMode, string remoteBaseUrl = null, string fallbackBaseUrl = null)
        {
            PackageName = string.IsNullOrWhiteSpace(packageName) ? "DefaultPackage" : packageName.Trim();
            PlayMode = playMode;
            RemoteBaseUrl = remoteBaseUrl ?? string.Empty;
            FallbackBaseUrl = fallbackBaseUrl ?? string.Empty;
        }
    }

    /// <summary>
    /// Deterministic play-mode selector for YooAsset 2.x across Editor, Native App, and WebGL/MiniGame.
    /// </summary>
    public static class YooInitParametersFactory
    {
        public static YooInitProfile SelectProfile(HcgfPlatforms platform, bool useRemoteCdn, string remoteUrl = null, string fallbackUrl = null, string packageName = "DefaultPackage")
        {
            if ((platform & HcgfPlatforms.Editor) != 0)
                return new YooInitProfile(packageName, YooPlayModeChoice.EditorSimulate);
            if ((platform & HcgfPlatforms.MiniGame) != 0)
                return new YooInitProfile(packageName, YooPlayModeChoice.WebRemote, remoteUrl, fallbackUrl);
            if (useRemoteCdn && !string.IsNullOrWhiteSpace(remoteUrl))
                return new YooInitProfile(packageName, YooPlayModeChoice.HostRemote, remoteUrl, fallbackUrl);
            return new YooInitProfile(packageName, YooPlayModeChoice.OfflineBundle);
        }
    }

    /// <summary>
    /// Idle background asset tag preloader driving any IAssetService implementation (Local or YooAsset).
    /// </summary>
    public sealed class TagPreloadService : IPreloadService
    {
        private readonly IAssetService _assets;
        private readonly Queue<string> _pendingTags = new Queue<string>();
        private bool _paused;
        private bool _running;

        public int PendingCount => _pendingTags.Count;
        public int CompletedCount { get; private set; }

        public TagPreloadService(IAssetService assets)
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        }

        public void EnqueueTags(IReadOnlyList<string> tags)
        {
            if (tags == null) return;
            for (var i = 0; i < tags.Count; i++)
                if (!string.IsNullOrWhiteSpace(tags[i]))
                    _pendingTags.Enqueue(tags[i].Trim());
            PumpAsync(CancellationToken.None).Forget();
        }

        public void Pause() => _paused = true;

        public void Resume()
        {
            _paused = false;
            PumpAsync(CancellationToken.None).Forget();
        }

        public async UniTask DrainAsync(CancellationToken ct = default)
        {
            if (_running || _paused) return;
            _running = true;
            try
            {
                while (!_paused && _pendingTags.Count > 0 && !ct.IsCancellationRequested)
                {
                    var tag = _pendingTags.Dequeue();
                    await _assets.PreloadGroupAsync(tag, ct);
                    CompletedCount++;
                }
            }
            finally
            {
                _running = false;
            }
        }

        private UniTask PumpAsync(CancellationToken ct) => DrainAsync(ct);
    }

#if HCGF_HAS_YOOASSET
    public sealed class YooAssetService : IAssetService, IMemoryPressureResponder
    {
        private readonly string _packageName;
        public int Order => 25;

        public YooAssetService(string packageName = "DefaultPackage") => _packageName = packageName;

        public bool ContainsAddress(string address)
        {
            var pkg = YooAsset.YooAssets.TryGetPackage(_packageName);
            return pkg != null && !string.IsNullOrEmpty(address) && pkg.CheckLocationValid(address);
        }

        public async UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class
        {
            ct.ThrowIfCancellationRequested();
            var pkg = YooAsset.YooAssets.GetPackage(_packageName);
            var handle = pkg.LoadAssetAsync<UnityEngine.Object>(address);
            while (!handle.IsDone)
            {
                if (ct.IsCancellationRequested) { handle.Release(); ct.ThrowIfCancellationRequested(); }
                await UniTask.Yield();
            }
            if (handle.Status != YooAsset.EOperationStatus.Succeed || !(handle.AssetObject is T typed))
            {
                handle.Release();
                throw new InvalidOperationException($"YooAsset load failed for '{address}': {handle.LastError}");
            }
            return new AssetLease<T>(address, typed, () => handle.Release());
        }

        public async UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default)
        {
            var pkg = YooAsset.YooAssets.TryGetPackage(_packageName);
            if (pkg == null) return;
            var dl = pkg.CreateResourceDownloader(groupId, 4, 2);
            if (dl.TotalDownloadCount == 0) return;
            dl.BeginDownload();
            while (!dl.IsDone)
            {
                ct.ThrowIfCancellationRequested();
                await UniTask.Yield();
            }
        }

        public async UniTask UnloadUnusedAsync(CancellationToken ct = default)
        {
            var pkg = YooAsset.YooAssets.TryGetPackage(_packageName);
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
#endif
}
