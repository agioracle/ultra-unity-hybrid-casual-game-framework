using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Modules;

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
        public static YooInitProfile SelectProfile(HcgfPlatforms platform, YooAssetRuntimeSettings settings)
        {
            var cfg = settings ?? new YooAssetRuntimeSettings();
            if ((platform & HcgfPlatforms.Editor) != 0 && !string.IsNullOrWhiteSpace(cfg.EditorRemoteCacheRoot))
            {
                if (!cfg.UseRemoteCdn || string.IsNullOrWhiteSpace(cfg.RemoteBaseUrl) || !string.IsNullOrWhiteSpace(cfg.EditorOfflinePackageRoot))
                    throw new ArgumentException("Editor remote cache requires a CDN address and no offline package override.");
                return new YooInitProfile(cfg.PackageName, YooPlayModeChoice.HostRemote, cfg.RemoteBaseUrl, cfg.FallbackBaseUrl);
            }
            if ((platform & HcgfPlatforms.Editor) != 0 && !string.IsNullOrWhiteSpace(cfg.EditorOfflinePackageRoot))
                return new YooInitProfile(cfg.PackageName, YooPlayModeChoice.OfflineBundle);
            return SelectProfile(platform, cfg.UseRemoteCdn, cfg.RemoteBaseUrl, cfg.FallbackBaseUrl, cfg.PackageName);
        }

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
    /// Fault-isolated per tag so one failed tag never stalls the remaining queue.
    /// </summary>
    public sealed class TagPreloadService : IPreloadService
    {
        private readonly IAssetService _assets;
        private readonly Queue<string> _pendingTags = new Queue<string>();
        private bool _paused;
        private bool _running;

        public int PendingCount => _pendingTags.Count;
        public int CompletedCount { get; private set; }
        public int FailedCount { get; private set; }

        [HCGF.Contracts.Modules.Preserve]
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
                    try
                    {
                        await _assets.PreloadGroupAsync(tag, ct);
                        CompletedCount++;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        FailedCount++;
                    }
                }
            }
            finally
            {
                _running = false;
            }
        }

        private UniTask PumpAsync(CancellationToken ct) => DrainAsync(ct);
    }
}
