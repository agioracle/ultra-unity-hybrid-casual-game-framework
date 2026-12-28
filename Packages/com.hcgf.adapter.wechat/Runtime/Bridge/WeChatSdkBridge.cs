#if HCGF_HAS_WECHAT_SDK
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Monetization;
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
    internal sealed class WeChatSdkBridge : IDisposable
    {
        private readonly WeChatAdapterConfig _config;
        private bool _initialized;
        private WXBannerAd _bannerAd;
        private string _bannerUnitId;

        public WeChatSdkBridge(WeChatAdapterConfig config)
            => _config = config ?? new WeChatAdapterConfig();

        public void Dispose() => DestroyBanner();

        public async UniTask InitializeAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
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
            if (ct.IsCancellationRequested) return OperationResult<string>.Cancelled();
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

        public WeChatStorageBridge CreateStorageBridge() => new HostStorage();

        private sealed class HostStorage : WeChatStorageBridge
        {
            public HostStorage() : base(
                getString: ReadSlot,
                setString: (key, value) => RequireSuccess(WX.CallJSFunctionWithReturn(StorageHost, "writeVerified", key, value)),
                deleteKey: key => RequireSuccess(WX.CallJSFunctionWithReturn(StorageHost, "remove", key)),
                getRemainingBytes: () =>
                {
                    var info = WX.GetStorageInfoSync();
                    if (info == null || info.limitSize <= 0) return null;
                    var remKb = info.limitSize - info.currentSize;
                    return remKb > 0 ? (long)remKb * 1024L : 0L;
                }) { }

            public override SyncStorageStatus SetString(string key, string value)
            {
                var result = base.SetString(key, value);
                return result == SyncStorageStatus.Ok ? SyncStorageStatus.VerifiedWrite : result;
            }
        }

        // The SDK's Storage*Sync wrappers may read their own write queue before the host persists it.
        // Use the SDK's synchronous call gate. The only strings crossing it are Base64 slot frames.
        private const string StorageHost = "HcgfWeChatStorage";

        private static string ReadSlot(string key)
        {
            string raw = WX.CallJSFunctionWithReturn(StorageHost, "read", key);
            if (raw == "0") return null;
            // JSON.stringify does not escape Base64 characters. Leave invalid data for the slot decoder.
            if (raw != null && raw.Length >= 2 && raw[0] == '"' && raw[raw.Length - 1] == '"')
                return raw.Substring(1, raw.Length - 2);
            throw new System.IO.IOException("WeChat synchronous slot read failed.");
        }

        private static void RequireSuccess(string result)
        {
            if (result != "1") throw new System.IO.IOException("WeChat synchronous slot update failed.");
        }

        public bool IsIosRuntime()
        {
            if (_config.ForceIosCustomerServiceRedirect) return true;
            var device = WX.GetDeviceInfo();
            return device != null && string.Equals(device.platform, "ios", StringComparison.OrdinalIgnoreCase);
        }

        internal IAdMediationProvider CreateAdProvider(IConsentService consent)
        {
            // A placement override may supply the unit even when the format has no default.
            bool mapped = false;
            if (_config.PlacementAdUnitOverrides != null)
                foreach (var pair in _config.PlacementAdUnitOverrides)
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                    { mapped = true; break; }

            Action onConsentChanged = null;
            if (consent is IConsentChangeSource consentSource)
            {
                onConsentChanged = () =>
                {
                    if (consent?.AllowsThirdPartySdks != true)
                        DestroyBanner();
                };
                consentSource.ConsentChanged += onConsentChanged;
            }

            return new WeChatAdMediationProvider(
                rewardedBridge: mapped || !string.IsNullOrWhiteSpace(_config.RewardedAdUnitId) ? (slot, id, token) => ShowRewardedAdAsync(consent, slot, id, token) : null,
                interstitialBridge: mapped || !string.IsNullOrWhiteSpace(_config.InterstitialAdUnitId) ? (slot, token) => ShowInterstitialAdAsync(consent, slot, token) : null,
                showBannerBridge: mapped || !string.IsNullOrWhiteSpace(_config.BannerAdUnitId) ? slot => consent?.AllowsThirdPartySdks == true && ShowBanner(slot) : null,
                hideBannerBridge: HideBanner,
                disposeBridge: () =>
                {
                    if (onConsentChanged != null && consent is IConsentChangeSource src)
                        src.ConsentChanged -= onConsentChanged;
                    DestroyBanner();
                });
        }

        private async UniTask<OperationResult> ShowRewardedAdAsync(IConsentService consent, string placement, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (consent?.AllowsThirdPartySdks != true) return OperationResult.Unavailable(ErrorCode.ConsentRequired);
            var unitId = _config.ResolveAdUnitId(placement, _config.RewardedAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = WX.CreateRewardedVideoAd(new WXCreateRewardedVideoAdParam { adUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            using var tcs = new AdCallback(OperationResult.PendingRecovery(new ErrorCode("ad_timeout"), operationId.Value), consent: consent);
            // Initial show -> one load -> one retry, even if the SDK repeats a callback or emits onError during initial preload/show.
            int retryStage = 0;
            int showSucceeded = 0;
            void TryRetryLoadAndShow()
            {
                if (!tcs.IsPending || ct.IsCancellationRequested ||
                    Interlocked.CompareExchange(ref retryStage, 1, 0) != 0 || !tcs.TryBeginLoad()) return;
                ad.Load(
                    success: _2 =>
                    {
                        if (!tcs.IsPending || ct.IsCancellationRequested ||
                            Interlocked.CompareExchange(ref retryStage, 2, 1) != 1 || !tcs.TryBeginShow()) return;
                        ad.Show(
                            success: _3 => Volatile.Write(ref showSucceeded, 1),
                            failed: _3 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                    },
                    failed: _2 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
            }

            Action<WXRewardedVideoAdOnCloseResponse> onClose = res =>
            {
                var ended = res != null && res.isEnded;
                tcs.TrySetResult(ended
                    ? OperationResult.Completed($"wx_rv:{operationId}")
                    : OperationResult.Cancelled(ErrorCode.Cancelled));
            };
            Action<WXADErrorResponse> onError = err =>
            {
                if (Volatile.Read(ref showSucceeded) == 0 && Volatile.Read(ref retryStage) == 0)
                {
                    TryRetryLoadAndShow();
                    return;
                }
                if (Volatile.Read(ref showSucceeded) == 0 && Volatile.Read(ref retryStage) == 1)
                    return; // Retry Load() owns failure settlement via Load.failed or AdCallback timeout.
                tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));
            };

            ad.OnClose(onClose);
            ad.OnError(onError);
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    if (!tcs.TryBeginShow()) return await tcs.Task;
                    ad.Show(
                        success: _ => Volatile.Write(ref showSucceeded, 1),
                        failed: _ => TryRetryLoadAndShow());
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OffClose(onClose);
                ad.OffError(onError);
            }
        }

        private async UniTask<OperationResult> ShowInterstitialAdAsync(IConsentService consent, string placement, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (consent?.AllowsThirdPartySdks != true) return OperationResult.Unavailable(ErrorCode.ConsentRequired);
            var unitId = _config.ResolveAdUnitId(placement, _config.InterstitialAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = WX.CreateInterstitialAd(new WXCreateInterstitialAdParam { adUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            using var tcs = new AdCallback(OperationResult.Unavailable(new ErrorCode("ad_timeout")), consent: consent);
            int retryStage = 0;
            int showSucceeded = 0;
            void TryRetryLoadAndShow()
            {
                if (!tcs.IsPending || ct.IsCancellationRequested ||
                    Interlocked.CompareExchange(ref retryStage, 1, 0) != 0 || !tcs.TryBeginLoad()) return;
                ad.Load(
                    success: _2 =>
                    {
                        if (!tcs.IsPending || ct.IsCancellationRequested ||
                            Interlocked.CompareExchange(ref retryStage, 2, 1) != 1 || !tcs.TryBeginShow()) return;
                        ad.Show(
                            success: _3 => Volatile.Write(ref showSucceeded, 1),
                            failed: _3 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
                    },
                    failed: _2 => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable)));
            }

            Action onClose = () => tcs.TrySetResult(OperationResult.Completed($"wx_interstitial:{placement}"));
            Action<WXADErrorResponse> onError = _ =>
            {
                if (Volatile.Read(ref showSucceeded) == 0 && Volatile.Read(ref retryStage) == 0)
                {
                    TryRetryLoadAndShow();
                    return;
                }
                if (Volatile.Read(ref showSucceeded) == 0 && Volatile.Read(ref retryStage) == 1)
                    return;
                tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));
            };

            ad.OnClose(onClose);
            ad.OnError(onError);
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    if (!tcs.TryBeginShow()) return await tcs.Task;
                    ad.Show(
                        success: _ => Volatile.Write(ref showSucceeded, 1),
                        failed: _ => TryRetryLoadAndShow());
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

        public void DestroyBanner()
        {
            if (_bannerAd == null) return;
            var banner = _bannerAd;
            _bannerAd = null;
            _bannerUnitId = null;
            try { banner.Hide(); } catch (Exception) { }
            try { banner.Destroy(); } catch (Exception) { }
        }

        internal IPurchaseChannel CreatePurchaseChannel()
            => new WeChatMidasPurchaseChannel(_config, IsIosRuntime, ExecuteMidasPaymentAsync);

        public async UniTask<OperationResult<string>> ExecuteMidasPaymentAsync(string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult<string>.Cancelled();
            if (string.IsNullOrWhiteSpace(serverOrderIdOrNonce) || string.IsNullOrWhiteSpace(storeSku))
                return OperationResult<string>.Rejected(ErrorCode.InvalidArgument);

            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            var timeoutMs = _config.PaymentCallbackTimeoutMs > 0 ? _config.PaymentCallbackTimeoutMs : 120000;
            using var timerCts = new CancellationTokenSource();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                try
                {
                    if (IsIosRuntime())
                    {
                        ExpirePaymentAsync(tcs, timeoutMs, serverOrderIdOrNonce, timerCts.Token).Forget();
                        WX.OpenCustomerServiceConversation(new OpenCustomerServiceConversationOption
                        {
                            sessionFrom = serverOrderIdOrNonce,
                            showMessageCard = true,
                            sendMessageTitle = _config.CustomerServiceTitle,
                            sendMessagePath = serverOrderIdOrNonce,
                            success = _ => tcs.TrySetResult(OperationResult<string>.PendingRecovery(ErrorCode.NotReady, serverOrderIdOrNonce, serverOrderIdOrNonce)),
                            fail = _ => tcs.TrySetResult(OperationResult<string>.Cancelled(ErrorCode.Cancelled))
                        });
                        return await tcs.Task;
                    }

                    if (!_config.CanCheckout(storeSku))
                        return OperationResult<string>.Unavailable(ErrorCode.NotReady);

                    ExpirePaymentAsync(tcs, timeoutMs, serverOrderIdOrNonce, timerCts.Token).Forget();
                    WX.RequestMidasPayment(new RequestMidasPaymentOption
                    {
                        mode = "game",
                        env = _config.MidasEnv,
                        offerId = _config.MidasOfferId,
                        currencyType = "CNY",
                        buyQuantity = _config.ResolveBuyQuantity(storeSku),
                        zoneId = _config.MidasZoneId,
                        outTradeNo = serverOrderIdOrNonce,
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
                finally
                {
                    timerCts.Cancel();
                }
            }
        }

        private static async UniTaskVoid ExpirePaymentAsync(
            UniTaskCompletionSource<OperationResult<string>> tcs,
            int timeoutMs,
            string orderId,
            CancellationToken ct)
        {
            try
            {
                await UniTask.Delay(TimeSpan.FromMilliseconds(timeoutMs), ignoreTimeScale: true, cancellationToken: ct);
                tcs.TrySetResult(OperationResult<string>.PendingRecovery(new ErrorCode("payment_callback_timeout"), orderId, orderId));
            }
            catch (OperationCanceledException) { }
        }
    }

    // Attach after SDK initialization. The factory tracker tears down the binding with the root.
    internal sealed class WeChatMemoryWarnings : IDisposable
    {
        private IMemoryPressureService _target;

        public WeChatMemoryWarnings(IMemoryPressureService target)
        {
            _target = target;
            WX.OnMemoryWarning(Handle);
        }

        private void Handle(OnMemoryWarningListenerResult warning)
        {
            if (_target != null) _target.TrimMemoryAsync(1).Forget();
        }

        public void Dispose()
        {
            if (_target == null) return;
            _target = null;
            WX.OffMemoryWarning(Handle);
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
            registrar.RegisterFactory<WeChatMemoryWarnings>(r =>
                new WeChatMemoryWarnings(r.Resolve<IMemoryPressureService>()));
            registrar.RegisterFactory<IPlatformService>(r => new WeChatPlatformService(
                loginBridge: bridge.LoginAsync,
                shareBridge: bridge.ShareAsync,
                initBridge: async ct =>
                {
                    await bridge.InitializeAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    r.Resolve<WeChatMemoryWarnings>();
                },
                safeAreaBridge: bridge.GetSafeArea,
                triggerGcBridge: bridge.TriggerGC,
                setFpsBridge: bridge.SetTargetFrameRate));
        }
    }

    [HcgfProvider(Contract = typeof(IHapticsDriver), Id = "hcgf.haptics.driver.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatHapticsDriverProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IHapticsDriver>(_ => new WeChatHapticsDriver(bridge.Vibrate));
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
            registrar.RegisterFactory<IAdMediationProvider>(r => bridge.CreateAdProvider(r.Resolve<IConsentService>()));
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.iap.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = WeChatBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IPurchaseChannel>(_ => bridge.CreatePurchaseChannel());
        }
    }
}
#endif
