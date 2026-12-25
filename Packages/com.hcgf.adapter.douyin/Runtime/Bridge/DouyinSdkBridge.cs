#if HCGF_HAS_DOUYIN_SDK
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Platform;
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
using UnityEngine;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.Douyin
{
    /// <summary>
    /// Official Douyin MiniGame Unity SDK (TTSDK >= 6.0.0 / TTSDK.TT) C# bridge.
    /// Zero custom .jslib files: every platform, storage, haptics, ad, payment, game recorder,
    /// and sidebar call goes directly through the official TTSDK C# API.
    /// </summary>
    internal sealed class DouyinSdkBridge
    {
        private readonly DouyinAdapterConfig _config;
        private bool _initialized;
        private TTBannerAd _bannerAd;
        private string _lastRecordedVideoPath;

        public DouyinSdkBridge(DouyinAdapterConfig config)
            => _config = config ?? new DouyinAdapterConfig();

        public UniTask InitializeAsync(CancellationToken ct = default)
        {
            if (_initialized) return UniTask.CompletedTask;
            var tcs = new UniTaskCompletionSource();
            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                TT.InitSDK((code, env) =>
                {
                    _initialized = true;
                    tcs.TrySetResult();
                });
            }
            return tcs.Task;
        }

        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                TT.Login(
                    (code, anonymousCode, isLogin) =>
                    {
                        var token = !string.IsNullOrEmpty(code) ? code : anonymousCode;
                        if (!string.IsNullOrEmpty(token))
                            tcs.TrySetResult(OperationResult<string>.Completed(token));
                        else
                            tcs.TrySetResult(OperationResult<string>.Rejected(ErrorCode.VerificationFailed));
                    },
                    errMsg =>
                    {
                        var reason = string.IsNullOrWhiteSpace(errMsg) ? ErrorCode.NetworkUnavailable : new ErrorCode(errMsg);
                        tcs.TrySetResult(OperationResult<string>.Rejected(reason));
                    },
                    forceLogin: true);
            }
            return tcs.Task;
        }

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl, CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<OperationResult>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
            {
                var shareData = new JsonData
                {
                    ["title"] = title ?? string.Empty
                };
                if (!string.IsNullOrWhiteSpace(imageUrl))
                    shareData["imageUrl"] = imageUrl;

                TT.ShareAppMessage(
                    shareData,
                    _ => tcs.TrySetResult(OperationResult.Completed("tt_share")),
                    err => tcs.TrySetResult(OperationResult.Rejected(ErrorCode.NetworkUnavailable)),
                    () => tcs.TrySetResult(OperationResult.Cancelled()));
            }
            return tcs.Task;
        }

        public SafeAreaRect GetSafeArea()
        {
            var info = TT.GetSystemInfo();
            if (info != null && info.safeArea != null)
            {
                var sa = info.safeArea;
                return new SafeAreaRect(sa.left, sa.top, sa.width, sa.height);
            }
            var r = Screen.safeArea;
            return new SafeAreaRect(r.x, r.y, r.width, r.height);
        }

        public void TriggerGC() => GC.Collect();

        public void SetTargetFrameRate(int fps) => Application.targetFrameRate = Math.Max(15, fps);

        public void Vibrate(HapticIntensity intensity)
        {
            long durationMs;
            switch (intensity)
            {
                case HapticIntensity.Light:
                case HapticIntensity.Success:
                    durationMs = 15L;
                    break;
                case HapticIntensity.Medium:
                case HapticIntensity.Warning:
                    durationMs = 30L;
                    break;
                case HapticIntensity.Heavy:
                case HapticIntensity.Failure:
                    durationMs = 60L;
                    break;
                default:
                    return;
            }
            TT.Vibrate(new[] { durationMs });
        }

        public DouyinStorageBridge CreateStorageBridge()
        {
            return new DouyinStorageBridge(
                hasKey: key => TT.PlayerPrefs.HasKey(key),
                getString: key => TT.PlayerPrefs.GetString(key, string.Empty),
                setString: (key, value) =>
                {
                    TT.PlayerPrefs.SetString(key, value);
                    TT.PlayerPrefs.Save();
                },
                deleteKey: key =>
                {
                    TT.PlayerPrefs.DeleteKey(key);
                    TT.PlayerPrefs.Save();
                },
                getRemainingBytes: null);
        }

        public async UniTask<OperationResult> ShowRewardedAdAsync(string placement, OperationId operationId, CancellationToken ct = default)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.RewardedAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = TT.CreateRewardedVideoAd(new CreateRewardedVideoAdParam { AdUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult>();
            Action<bool, int> onClose = (isEnded, _) =>
            {
                tcs.TrySetResult(isEnded
                    ? OperationResult.Completed($"tt_rv:{operationId}")
                    : OperationResult.Cancelled(ErrorCode.Cancelled));
            };
            Action<int, string> onError = (_, __) =>
            {
                tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));
            };

            ad.OnClose += onClose;
            ad.OnError += onError;
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    ad.Show();
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OnClose -= onClose;
                ad.OnError -= onError;
            }
        }

        public async UniTask<OperationResult> ShowInterstitialAdAsync(string placement, CancellationToken ct = default)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.InterstitialAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = TT.CreateInterstitialAd(new CreateInterstitialAdParam { InterstitialAdId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult>();
            Action onClose = () => tcs.TrySetResult(OperationResult.Completed($"tt_interstitial:{placement}"));
            Action<int, string> onError = (_, __) => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));

            ad.OnClose += onClose;
            ad.OnError += onError;
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    ad.Load();
                    ad.Show();
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OnClose -= onClose;
                ad.OnError -= onError;
                ad.Destroy();
            }
        }

        public bool ShowBanner(string placement)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.BannerAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId)) return false;

            if (_bannerAd == null)
            {
                _bannerAd = TT.CreateBannerAd(new CreateBannerAdParam
                {
                    BannerAdId = unitId,
                    AdIntervals = Math.Max(30, _config.BannerRefreshIntervalsSec),
                    Style = new TTBannerStyle { top = 0, left = 0, width = 300 }
                });
            }
            if (_bannerAd == null) return false;
            _bannerAd.Show();
            return true;
        }

        public void HideBanner() => _bannerAd?.Hide();

        public UniTask<OperationResult<string>> ExecuteGamePaymentAsync(string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                var orderInfo = new Dictionary<string, object>
                {
                    { "mode", "game" },
                    { "env", _config.PayEnv },
                    { "currencyType", _config.CurrencyType },
                    { "buyQuantity", _config.ResolveBuyQuantity(storeSku) },
                    { "zoneId", _config.ZoneId },
                    { "customId", serverOrderIdOrNonce ?? string.Empty }
                };

                TT.RequestGamePayment(
                    orderInfo,
                    () => tcs.TrySetResult(OperationResult<string>.Completed(serverOrderIdOrNonce, serverOrderIdOrNonce)),
                    (errCode, errMsg) =>
                    {
                        var isCancel = errCode == -2;
                        tcs.TrySetResult(isCancel
                            ? OperationResult<string>.Cancelled(ErrorCode.Cancelled)
                            : OperationResult<string>.Rejected(ErrorCode.VerificationFailed));
                    });
            }
            return tcs.Task;
        }

        public void StartRecording()
        {
            var recorder = TT.GetGameRecorder();
            recorder?.Start();
        }

        public void StopRecording()
        {
            var recorder = TT.GetGameRecorder();
            recorder?.Stop(videoPath => _lastRecordedVideoPath = videoPath);
        }

        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(_lastRecordedVideoPath))
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

            var tcs = new UniTaskCompletionSource<OperationResult>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
            {
                var extra = new JsonData
                {
                    ["videoPath"] = _lastRecordedVideoPath
                };
                var shareData = new JsonData
                {
                    ["channel"] = "video",
                    ["extra"] = extra
                };
                TT.ShareAppMessage(
                    shareData,
                    _ => tcs.TrySetResult(OperationResult.Completed("tt_video_shared")),
                    _ => tcs.TrySetResult(OperationResult.Rejected(ErrorCode.NetworkUnavailable)),
                    () => tcs.TrySetResult(OperationResult.Cancelled()));
            }
            return tcs.Task;
        }

        public UniTask<bool> CheckSidebarSupportedAsync(CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            using (ct.Register(() => tcs.TrySetResult(false)))
            {
                var data = new JsonData { ["scene"] = "sidebar" };
                TT.CheckScene(
                    data,
                    success: _ => tcs.TrySetResult(true),
                    complete: () => { },
                    fail: (_, __) => tcs.TrySetResult(false));
            }
            return tcs.Task;
        }

        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<OperationResult>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
            {
                var data = new JsonData { ["scene"] = "sidebar" };
                TT.NavigateToScene(
                    data,
                    success: () => tcs.TrySetResult(OperationResult.Completed("tt_sidebar")),
                    complete: () => { },
                    fail: (_, __) => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported)));
            }
            return tcs.Task;
        }
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<IPlatformService>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinPlatformService(
                    loginBridge: bridge.LoginAsync,
                    shareBridge: bridge.ShareAsync,
                    initBridge: bridge.InitializeAsync,
                    safeAreaBridge: bridge.GetSafeArea,
                    triggerGcBridge: bridge.TriggerGC,
                    setFpsBridge: bridge.SetTargetFrameRate);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IHapticsService), Id = "hcgf.haptics.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinHapticsProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<IHapticsService>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinHapticsService(bridge.Vibrate);
            });
        }
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSaveStoreProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<ISaveBucketStore>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new MiniGameSyncBucketStore(bridge.CreateStorageBridge());
            });
        }
    }

    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = "hcgf.ads.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinAdProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<IAdMediationProvider>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinAdMediationProvider(
                    rewardedBridge: bridge.ShowRewardedAdAsync,
                    interstitialBridge: bridge.ShowInterstitialAdAsync,
                    showBannerBridge: bridge.ShowBanner,
                    hideBannerBridge: bridge.HideBanner);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.iap.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<IPurchaseChannel>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinPurchaseChannel(ttBridge: bridge.ExecuteGamePaymentAsync);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IGameRecorderService), Id = "hcgf.recorder.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinRecorderProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<IGameRecorderService>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinGameRecorderService(
                    shareBridge: bridge.ShareRecordingAsync,
                    startBridge: bridge.StartRecording,
                    stopBridge: bridge.StopRecording);
            });
        }
    }

    [HcgfProvider(Contract = typeof(ISidebarService), Id = "hcgf.sidebar.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSidebarProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var cfg = context.GetSettingsOrDefault<DouyinAdapterConfig>();
            registrar.RegisterFactory<ISidebarService>(_ =>
            {
                var bridge = new DouyinSdkBridge(cfg);
                return new DouyinSidebarService(
                    navigateBridge: bridge.NavigateToSidebarAsync,
                    checkEnteredBridge: bridge.CheckSidebarSupportedAsync);
            });
        }
    }
}
#endif
