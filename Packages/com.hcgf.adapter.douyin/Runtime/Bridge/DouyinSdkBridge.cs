#if HCGF_HAS_DOUYIN_SDK
using System;
using System.Collections.Generic;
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
using TTSDK;
using ErrorCode = HCGF.Kernel.Results.ErrorCode;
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
    internal sealed class DouyinSdkBridge : IDouyinRecorderBridge, IDisposable
    {
        private readonly DouyinAdapterConfig _config;
        private bool _initialized;
        private TTBannerAd _bannerAd;
        private string _bannerUnitId;
        private bool _enteredFromSidebar;

        public DouyinSdkBridge(DouyinAdapterConfig config)
            => _config = config ?? new DouyinAdapterConfig();

        public void Dispose() => DestroyBanner();

        public async UniTask InitializeAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (_initialized) return;
            var tcs = new UniTaskCompletionSource();
            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                TT.InitSDK((code, env) =>
                {
                    if (code == 0)
                    {
                        _initialized = true;
                        _enteredFromSidebar = IsSidebarLaunch(env?.GetLaunchFrom(), env?.GetLocation());
                        tcs.TrySetResult();
                    }
                    else
                    {
                        tcs.TrySetException(new InvalidOperationException($"TTSDK InitSDK failed with code {code}."));
                    }
                });
                await tcs.Task;
            }
        }

        public void CheckSidebarReturn(Dictionary<string, object> query)
        {
            // Each show replaces the previous entry, including ordinary resumes.
            _enteredFromSidebar = query != null &&
                query.TryGetValue("launchFrom", out var from) &&
                query.TryGetValue("location", out var location) &&
                IsSidebarLaunch(from as string, location as string);
        }

        private static bool IsSidebarLaunch(string from, string location)
            => from == "homepage" && (location == "sidebar_card" || location == "homepage_expand");

        public bool IsIosRuntime()
        {
            var info = TT.GetSystemInfo();
            return info != null && string.Equals(info.platform, "ios", StringComparison.OrdinalIgnoreCase);
        }

        public async UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult<string>.Cancelled();
            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                TT.Login(
                    (code, anonymousCode, isLogin) =>
                    {
                        if (!string.IsNullOrEmpty(code))
                            tcs.TrySetResult(OperationResult<string>.Completed(code, "douyin_code"));
                        else if (!string.IsNullOrEmpty(anonymousCode))
                            tcs.TrySetResult(OperationResult<string>.Completed(anonymousCode, "douyin_anonymous_code"));
                        else
                            tcs.TrySetResult(OperationResult<string>.Rejected(ErrorCode.VerificationFailed));
                    },
                    errMsg =>
                    {
                        var reason = string.IsNullOrWhiteSpace(errMsg) ? ErrorCode.NetworkUnavailable : new ErrorCode(errMsg);
                        tcs.TrySetResult(OperationResult<string>.Rejected(reason));
                    },
                    forceLogin: true);
                return await tcs.Task;
            }
        }

        public async UniTask<OperationResult> ShareAsync(string title, string imageUrl, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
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
                return await tcs.Task;
            }
        }

        public SafeAreaRect GetSafeArea()
        {
            var info = TT.GetSystemInfo();
            if (info != null && info.safeArea.width > 0 && info.safeArea.height > 0)
            {
                var sa = info.safeArea;
                var pr = info.pixelRatio > 0f ? info.pixelRatio : 1f;
                var winH = info.screenHeight > 0f ? info.screenHeight : (Screen.height / pr);
                // Convert CSS top-down logical pixels into Unity bottom-up physical pixels
                var x = sa.left * pr;
                var y = Math.Max(0f, (winH - (sa.top + sa.height)) * pr);
                var w = sa.width * pr;
                var h = sa.height * pr;
                return new SafeAreaRect((float)x, (float)y, (float)w, (float)h);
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

            return new DouyinAdMediationProvider(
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

            var ad = TT.CreateRewardedVideoAd(new CreateRewardedVideoAdParam { AdUnitId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            using var tcs = new AdCallback(OperationResult.PendingRecovery(new ErrorCode("ad_timeout"), operationId.Value), consent: consent);
            RewardedAdClosedDelegate onClose = (isEnded, _) =>
            {
                tcs.TrySetResult(isEnded
                    ? OperationResult.Completed($"tt_rv:{operationId}")
                    : OperationResult.Cancelled(ErrorCode.Cancelled));
            };
            AdErrorDelegate onError = (_, __) =>
            {
                tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));
            };

            ad.OnClose += onClose;
            ad.OnError += onError;
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    if (tcs.TryBeginShow()) ad.Show();
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OnClose -= onClose;
                ad.OnError -= onError;
            }
        }

        private async UniTask<OperationResult> ShowInterstitialAdAsync(IConsentService consent, string placement, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (consent?.AllowsThirdPartySdks != true) return OperationResult.Unavailable(ErrorCode.ConsentRequired);
            var unitId = _config.ResolveAdUnitId(placement, _config.InterstitialAdUnitId);
            if (string.IsNullOrWhiteSpace(unitId))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var ad = TT.CreateInterstitialAd(new CreateInterstitialAdParam { InterstitialAdId = unitId });
            if (ad == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            using var tcs = new AdCallback(OperationResult.Unavailable(new ErrorCode("ad_timeout")), consent: consent);
            int showStarted = 0;
            AdLoadDelegate onLoad = () =>
            {
                if (tcs.IsPending && !ct.IsCancellationRequested &&
                    Interlocked.Exchange(ref showStarted, 1) == 0 && tcs.TryBeginShow())
                    ad.Show();
            };
            AdCloseDelegate onClose = () => tcs.TrySetResult(OperationResult.Completed($"tt_interstitial:{placement}"));
            AdErrorDelegate onError = (_, __) => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.NetworkUnavailable));

            ad.OnLoad += onLoad;
            ad.OnClose += onClose;
            ad.OnError += onError;
            try
            {
                using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
                {
                    if (tcs.TryBeginLoad()) ad.Load();
                    return await tcs.Task;
                }
            }
            finally
            {
                ad.OnLoad -= onLoad;
                ad.OnClose -= onClose;
                ad.OnError -= onError;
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
                _bannerAd = TT.CreateBannerAd(new CreateBannerAdParam
                {
                    BannerAdId = unitId,
                    AdIntervals = Math.Max(30, _config.BannerRefreshIntervalsSec),
                    Style = new TTBannerStyle { top = 0, left = 0, width = 300 }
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
            => new DouyinPurchaseChannel(_config, IsIosRuntime, ExecuteGamePaymentAsync);

        public async UniTask<OperationResult<string>> ExecuteGamePaymentAsync(string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult<string>.Cancelled();
            if (string.IsNullOrWhiteSpace(serverOrderIdOrNonce) || string.IsNullOrWhiteSpace(storeSku))
                return OperationResult<string>.Rejected(ErrorCode.InvalidArgument);
            if (IsIosRuntime()) return OperationResult<string>.Unavailable(ErrorCode.PlatformUnsupported);
            if (!_config.CanCheckout(storeSku)) return OperationResult<string>.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult<string>>();
            var timeoutMs = _config.PaymentCallbackTimeoutMs > 0 ? _config.PaymentCallbackTimeoutMs : 120000;
            using var timerCts = new CancellationTokenSource();
            using (ct.Register(() => tcs.TrySetResult(OperationResult<string>.Cancelled())))
            {
                try
                {
                    var orderInfo = new Dictionary<string, object>
                    {
                        { "mode", "game" },
                        { "env", _config.PayEnv },
                        { "currencyType", _config.CurrencyType },
                        { "buyQuantity", _config.ResolveBuyQuantity(storeSku) },
                        { "zoneId", _config.ZoneId },
                        { "customId", serverOrderIdOrNonce }
                    };

                    ExpirePaymentAsync(tcs, timeoutMs, serverOrderIdOrNonce, timerCts.Token).Forget();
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

        // TT devtools exposes a recorder but lacks the getGameRecorderEnabled native method.
        // Only the Start callback confirms that capture is running.
        public bool RecorderAvailable => _initialized && TT.GetGameRecorder() != null;

        public bool StartRecording(bool audio, int seconds, Action started, Action<int> error, Action<string> complete)
            => TT.GetGameRecorder()?.Start(audio, seconds, () => started(),
                (code, _) => error(code), path => complete(path)) == true;

        public bool StopRecording(Action<string> complete, Action<int> error)
            => TT.GetGameRecorder()?.Stop(path => complete(path), (code, _) => error(code)) == true;

        public async UniTask<OperationResult> ShareRecordingAsync(string videoPath, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (string.IsNullOrWhiteSpace(videoPath))
                return OperationResult.Unavailable(ErrorCode.NotReady);

            var tcs = new UniTaskCompletionSource<OperationResult>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
            {
                var extra = new JsonData
                {
                    ["videoPath"] = videoPath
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
                return await tcs.Task;
            }
        }

        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default)
            => UniTask.FromResult(!ct.IsCancellationRequested && _enteredFromSidebar);

        public async UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            var available = new UniTaskCompletionSource<bool>();
            using (ct.Register(() => available.TrySetResult(false)))
            {
                TT.CheckScene(TTSideBar.SceneEnum.SideBar,
                    success: supported => available.TrySetResult(supported),
                    complete: () => { },
                    error: (_, __) => available.TrySetResult(false));
                bool supported = await available.Task;
                if (ct.IsCancellationRequested) return OperationResult.Cancelled();
                if (!supported) return OperationResult.Unavailable(ErrorCode.PlatformUnsupported);
            }

            var tcs = new UniTaskCompletionSource<OperationResult>();
            using (ct.Register(() => tcs.TrySetResult(OperationResult.Cancelled())))
            {
                if (ct.IsCancellationRequested) return OperationResult.Cancelled();
                var data = new JsonData { ["scene"] = "sidebar" };
                TT.NavigateToScene(
                    data,
                    success: () => tcs.TrySetResult(OperationResult.Completed("tt_sidebar")),
                    complete: () => { },
                    error: (_, __) => tcs.TrySetResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported)));
                return await tcs.Task;
            }
        }
    }

    // Attach after SDK initialization. The factory tracker tears down the binding with the root.
    internal sealed class DouyinLifecycle : IDisposable
    {
        // TTSDK 6.9.4 has no OffMemoryWarning. Keep one SDK callback with no captured container.
        private static bool _hooked;
        private static DouyinLifecycle _active;
        private readonly IMemoryPressureService _target;

        private readonly TTAppLifeCycle _lifecycle;
        private readonly IEventBus _bus;
        private readonly DouyinSdkBridge _bridge;

        public DouyinLifecycle(IMemoryPressureService target, IEventBus bus, DouyinSdkBridge bridge)
        {
            _target = target;
            if (!_hooked)
            {
                TT.OnMemoryWarning(Handle);
                _hooked = true;
            }
            _bus = bus;
            _bridge = bridge;
            _lifecycle = TT.GetAppLifeCycle();
            if (_lifecycle != null)
            {
                _lifecycle.OnHide += OnHide;
                _lifecycle.OnShow += OnShow;
            }
            _active = this;
        }

        private void OnHide() => _bus.Publish(new PlatformVisibilityEvent(true));

        private void OnShow(Dictionary<string, object> query)
        {
            _bridge.CheckSidebarReturn(query);
            _bus.Publish(new PlatformVisibilityEvent(false));
        }

        private static void Handle(OnMemoryWarningListenerResult warning)
        {
            if (_active != null) _active._target.TrimMemoryAsync(1).Forget();
        }

        public void Dispose()
        {
            if (_lifecycle != null)
            {
                _lifecycle.OnHide -= OnHide;
                _lifecycle.OnShow -= OnShow;
            }
            if (ReferenceEquals(_active, this)) _active = null;
        }
    }

    internal static class DouyinBridgeLocator
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IServiceRegistrar, DouyinSdkBridge> Shared =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IServiceRegistrar, DouyinSdkBridge>();

        public static DouyinSdkBridge GetOrCreate(IServiceRegistrar registrar, IModuleInstallContext context)
            => Shared.GetValue(registrar, _ => new DouyinSdkBridge(context.GetSettingsOrDefault<DouyinAdapterConfig>()));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<DouyinLifecycle>(r =>
                new DouyinLifecycle(r.Resolve<IMemoryPressureService>(), r.Resolve<IEventBus>(), bridge));
            registrar.RegisterFactory<IPlatformService>(r => new DouyinPlatformService(
                loginBridge: bridge.LoginAsync,
                shareBridge: bridge.ShareAsync,
                initBridge: async ct =>
                {
                    await bridge.InitializeAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    r.Resolve<DouyinLifecycle>();
                },
                safeAreaBridge: bridge.GetSafeArea,
                triggerGcBridge: bridge.TriggerGC,
                setFpsBridge: bridge.SetTargetFrameRate));
        }
    }

    [HcgfProvider(Contract = typeof(IHapticsDriver), Id = "hcgf.haptics.driver.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinHapticsDriverProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IHapticsDriver>(_ => new DouyinHapticsDriver(bridge.Vibrate));
        }
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSaveStoreProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<ISaveBucketStore>(_ => new MiniGameSyncBucketStore(bridge.CreateStorageBridge()));
        }
    }

    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = "hcgf.ads.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinAdProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IAdMediationProvider>(r => bridge.CreateAdProvider(r.Resolve<IConsentService>()));
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.iap.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinPurchaseProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IPurchaseChannel>(_ => bridge.CreatePurchaseChannel());
        }
    }

    [HcgfProvider(Contract = typeof(IGameRecorderService), Id = "hcgf.recorder.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinRecorderProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<IGameRecorderService>(_ => DouyinGameRecorderService.FromBridge(bridge));
        }
    }

    [HcgfProvider(Contract = typeof(ISidebarService), Id = "hcgf.sidebar.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSidebarProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var bridge = DouyinBridgeLocator.GetOrCreate(registrar, context);
            registrar.RegisterFactory<ISidebarService>(_ => new DouyinSidebarService(
                navigateBridge: bridge.NavigateToSidebarAsync,
                checkEnteredBridge: bridge.CheckEnteredFromSidebarAsync));
        }
    }
}
#endif
