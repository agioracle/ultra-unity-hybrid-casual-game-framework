#if HCGF_HAS_WECHAT_SDK
using System;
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
using UnityEngine;
using WeChatWASM;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.WeChat
{
    /// <summary>
    /// Official WeChat MiniGame Unity SDK (com.qq.weixin.minigame / WeChatWASM.WX) C# bridge.
    /// Zero custom .jslib files: every platform, storage, haptics, ad, and Midas payment call goes
    /// directly through the official WeChatWASM C# API.
    /// </summary>
    internal sealed class WeChatSdkBridge
    {
        private readonly WeChatAdapterConfig _config;
        private bool _initialized;
        private WXBannerAd _bannerAd;
        private string _bannerUnitId;

        public WeChatSdkBridge(WeChatAdapterConfig config)
            => _config = config ?? new WeChatAdapterConfig();

        public async UniTask InitializeAsync(CancellationToken ct = default)
        {
            if (_initialized) return;
            var tcs = new UniTaskCompletionSource();
            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                WX.InitSDK(_ =>
                {
                    _initialized = true;
                    tcs.TrySetResult();
                });
                await tcs.Task;
            }
        }

        public async UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
        {
            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                WX.Login(new LoginOption
                {
                    success = res =>
                    {
                        if (res != null && !string.IsNullOrEmpty(res.code))
                            tcs.TrySetResult(OperationResult<string>.Completed(res.code));
                        else
                            tcs.TrySetResult(OperationResult<string>.Rejected(ErrorCode.VerificationFailed));
                    },
                    fail = err =>
                    {
                        var reason = string.IsNullOrWhiteSpace(err?.errMsg) ? ErrorCode.NetworkUnavailable : new ErrorCode(err.errMsg);
                        tcs.TrySetResult(OperationResult<string>.Rejected(reason));
                    }
                });
                return await tcs.Task;
            }
        }

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested)
                return UniTask.FromResult(OperationResult.Cancelled());

            WX.ShareAppMessage(new ShareAppMessageOption
            {
                title = title ?? string.Empty,
                imageUrl = imageUrl ?? string.Empty
            });
            return UniTask.FromResult(OperationResult.Completed("wx_share_dispatched"));
        }

        public SafeAreaRect GetSafeArea()
        {
            var info = WX.GetWindowInfo();
            if (info != null && info.safeArea != null)
            {
                var sa = info.safeArea;
                var pr = info.pixelRatio > 0.0 ? info.pixelRatio : 1.0;
                var winH = info.windowHeight > 0.0 ? info.windowHeight : (Screen.height / pr);
                // Convert CSS top-down logical pixels into Unity bottom-up physical pixels
                var x = (float)(sa.left * pr);
                var y = (float)Math.Max(0.0, (winH - (sa.top + sa.height)) * pr);
                var w = (float)(sa.width * pr);
                var h = (float)(sa.height * pr);
                return new SafeAreaRect(x, y, w, h);
            }
            var r = Screen.safeArea;
            return new SafeAreaRect(r.x, r.y, r.width, r.height);
        }

        public void TriggerGC() => WX.TriggerGC();

        public void SetTargetFrameRate(int fps) => WX.SetPreferredFramesPerSecond(Math.Max(15, fps));

        public void Vibrate(HapticIntensity intensity)
        {
            switch (intensity)
            {
                case HapticIntensity.Light:
                case HapticIntensity.Success:
                    WX.VibrateShort(new VibrateShortOption { type = "light" });
                    break;
                case HapticIntensity.Medium:
                case HapticIntensity.Warning:
                    WX.VibrateShort(new VibrateShortOption { type = "medium" });
                    break;
                case HapticIntensity.Heavy:
                    WX.VibrateShort(new VibrateShortOption { type = "heavy" });
                    break;
                case HapticIntensity.Failure:
                    WX.VibrateLong(new VibrateLongOption());
                    break;
            }
        }

        public WeChatStorageBridge CreateStorageBridge()
        {
            return new WeChatStorageBridge(
                hasKey: key => WX.StorageHasKeySync(key),
                getString: key => WX.StorageGetStringSync(key, string.Empty),
                setString: (key, value) => WX.StorageSetStringSync(key, value),
                deleteKey: key => WX.StorageDeleteKeySync(key),
                getRemainingBytes: () =>
                {
                    var info = WX.GetStorageInfoSync();
                    if (info == null || info.limitSize <= 0) return null;
                    var remKb = info.limitSize - info.currentSize;
                    return remKb > 0 ? (long)remKb * 1024L : 0L;
                });
        }

        public bool IsIosRuntime()
        {
            if (_config.ForceIosCustomerServiceRedirect) return true;
            var device = WX.GetDeviceInfo();
            return device != null && string.Equals(device.platform, "ios", StringComparison.OrdinalIgnoreCase);
        }

        public async UniTask<OperationResult> ShowRewardedAdAsync(string placement, OperationId operationId, CancellationToken ct = default)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.RewardedAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = WX.CreateRewardedVideoAd(new WXCreateRewardedVideoAdParam { adUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult>();
            Action<WXRewardedVideoAdOnCloseResponse> onClose = res =>
            {
                var ended = res != null && res.isEnded;
                tcs.TrySetResult(ended
                    ? OperationResult.Completed($"wx_rv:{operationId}")
                    : OperationResult.Cancelled(ErrorCode.Cancelled));
            };
            Action<WXADErrorResponse> onError = err =>
            {
                tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));
            };

            ad.OnClose(onClose);
            ad.OnError(onError);
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    ad.Show(
                        success: null,
                        failed: _ =>
                        {
                            if (ct.IsCancellationRequested) return;
                            ad.Load(
                                success: _2 =>
                                {
                                    if (ct.IsCancellationRequested) return;
                                    ad.Show(failed: _3 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                                },
                                failed: _2 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                        });
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OffClose(onClose);
                ad.OffError(onError);
            }
        }

        public async UniTask<OperationResult> ShowInterstitialAdAsync(string placement, CancellationToken ct = default)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.InterstitialAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = WX.CreateInterstitialAd(new WXCreateInterstitialAdParam { adUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult>();
            Action onClose = () => tcs.TrySetResult(OperationResult.Completed($"wx_interstitial:{placement}"));
            Action<WXADErrorResponse> onError = _ => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));

            ad.OnClose(onClose);
            ad.OnError(onError);
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    ad.Show(
                        success: null,
                        failed: _ =>
                        {
                            if (ct.IsCancellationRequested) return;
                            ad.Load(
                                success: _2 =>
                                {
                                    if (ct.IsCancellationRequested) return;
                                    ad.Show(failed: _3 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                                },
                                failed: _2 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                        });
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OffClose(onClose);
                ad.OffError(onError);
                ad.Destroy();
            }
        }

        public bool ShowBanner(string placement)
        {
            var unitId = _config.ResolveAdUnitId(placement, _config.BannerAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId)) return false;

            if (_bannerAd != null && !string.Equals(_bannerUnitId, unitId, StringComparison.Ordinal))
            {
                _bannerAd.Hide();
                _bannerAd.Destroy();
                _bannerAd = null;
                _bannerUnitId = null;
            }

            if (_bannerAd == null)
            {
                _bannerAd = WX.CreateBannerAd(new WXCreateBannerAdParam
                {
                    adUnitId = unitId,
                    adIntervals = Math.Max(30, _config.BannerRefreshIntervalsSec),
                    style = new Style { left = 0, top = 0, width = 300 }
                });
                _bannerUnitId = unitId;
            }
            if (_bannerAd == null) return false;
            _bannerAd.Show();
            return true;
        }

        public void HideBanner() => _bannerAd?.Hide();

        public async UniTask<OperationResult<string>> ExecuteMidasPaymentAsync(string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested)
                return OperationResult<string>.Cancelled();

            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                if (IsIosRuntime())
                {
                    WX.OpenCustomerServiceConversation(new OpenCustomerServiceConversationOption
                    {
                        sessionFrom = serverOrderIdOrNonce ?? string.Empty,
                        showMessageCard = true,
                        sendMessageTitle = _config.CustomerServiceTitle,
                        sendMessagePath = serverOrderIdOrNonce ?? string.Empty,
                        success = _ => tcs.TrySetResult(OperationResult<string>.PendingRecovery(ErrorCode.NotReady, serverOrderIdOrNonce, serverOrderIdOrNonce)),
                        fail = _ => tcs.TrySetResult(OperationResult<string>.Cancelled(ErrorCode.Cancelled))
                    });
                    return await tcs.Task;
                }

                if (string.IsNullOrWhiteSpace(_config.MidasOfferId))
                    return OperationResult<string>.Unavailable(ErrorCode.NotReady);

                WX.RequestMidasPayment(new RequestMidasPaymentOption
                {
                    mode = "game",
                    env = _config.MidasEnv,
                    offerId = _config.MidasOfferId,
                    currencyType = "CNY",
                    buyQuantity = _config.ResolveBuyQuantity(storeSku),
                    zoneId = _config.MidasZoneId,
                    outTradeNo = serverOrderIdOrNonce ?? string.Empty,
                    success = _ => tcs.TrySetResult(OperationResult<string>.Completed(serverOrderIdOrNonce, serverOrderIdOrNonce)),
                    fail = err =>
                    {
                        var isCancel = err != null && err.errCode == -2;
                        tcs.TrySetResult(isCancel
                            ? OperationResult<string>.Cancelled(ErrorCode.Cancelled)
                            : OperationResult<string>.Rejected(ErrorCode.VerificationFailed));
                    }
                });
                return await tcs.Task;
            }
        }
    }

    internal static class WeChatBridgeLocator
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IServiceRegistrar, WeChatSdkBridge> Shared =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IServiceRegistrar, WeChatSdkBridge>();

        public static WeChatSdkBridge GetOrCreate(IServiceRegistrar registrar, IModuleInstallContext context)
            => Shared.GetValue(registrar, _ => new WeChatSdkBridge(context.GetSettingsOrDefault<WeChatAdapterConfig>()));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IPlatformService>(_ => new WeChatPlatformService(
                loginBridge: bridge.LoginAsync,
                shareBridge: bridge.ShareAsync,
                initBridge: bridge.InitializeAsync,
                safeAreaBridge: bridge.GetSafeArea,
                triggerGcBridge: bridge.TriggerGC,
                setFpsBridge: bridge.SetTargetFrameRate));
        }
    }

    [HcgfProvider(Contract = typeof(IHapticsService), Id = "hcgf.haptics.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatHapticsProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IHapticsService>(_ => new WeChatHapticsService(bridge.Vibrate));
        }
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatSaveStoreProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<ISaveBucketStore>(_ => new MiniGameSyncBucketStore(bridge.CreateStorageBridge()));
        }
    }

    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = "hcgf.ads.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatAdProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IAdMediationProvider>(_ => new WeChatAdMediationProvider(
                rewardedBridge: bridge.ShowRewardedAdAsync,
                interstitialBridge: bridge.ShowInterstitialAdAsync,
                showBannerBridge: bridge.ShowBanner,
                hideBannerBridge: bridge.HideBanner));
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.iap.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IPurchaseChannel>(_ => new WeChatMidasPurchaseChannel(
                isIosMiniGame: bridge.IsIosRuntime(),
                midasBridge: bridge.ExecuteMidasPaymentAsync));
        }
    }
}
#endif
