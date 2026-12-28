using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Platform;

namespace HCGF.Adapter.WeChat
{
    /// <summary>
    /// Configuration for WeChat MiniGame official SDK (com.qq.weixin.minigame / WeChatWASM.WX) integration.
    /// Registered via IModuleInstallContext settings or constructed directly in tests.
    /// </summary>
    public sealed class WeChatAdapterConfig
    {
        public string RewardedAdUnitId { get; set; } = string.Empty;
        public string InterstitialAdUnitId { get; set; } = string.Empty;
        public string BannerAdUnitId { get; set; } = string.Empty;
        public int BannerRefreshIntervalsSec { get; set; } = 30;

        public string MidasOfferId { get; set; } = string.Empty;
        public string MidasZoneId { get; set; } = "1";
        /// <summary>0 = production, 1 = sandbox (WeChat Midas virtual payment).</summary>
        public int MidasEnv { get; set; } = 0;

        public bool ForceIosCustomerServiceRedirect { get; set; }
        public string CustomerServiceTitle { get; set; } = "Contact Customer Service";
        /// <summary>Maximum time to wait for a WeChat Midas or Customer Service payment callback before returning PendingRecovery.</summary>
        public int PaymentCallbackTimeoutMs { get; set; } = 120000;

        public Dictionary<string, string> PlacementAdUnitOverrides { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, int> SkuBuyQuantities { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

        public string ResolveAdUnitId(string placement, string fallbackUnitId)
        {
            if (!string.IsNullOrWhiteSpace(placement) &&
                PlacementAdUnitOverrides != null &&
                PlacementAdUnitOverrides.TryGetValue(placement, out var mapped) &&
                !string.IsNullOrWhiteSpace(mapped))
            {
                return mapped;
            }
            return fallbackUnitId ?? string.Empty;
        }

        // A numeric SKU is still an identifier, never a price or quantity.
        public int ResolveBuyQuantity(string storeSku)
            => !string.IsNullOrWhiteSpace(storeSku) && SkuBuyQuantities != null &&
                SkuBuyQuantities.TryGetValue(storeSku, out var qty) && qty > 0 ? qty : 0;

        public bool CanCheckout(string storeSku)
            => ResolveBuyQuantity(storeSku) > 0 && (MidasEnv == 0 || MidasEnv == 1) &&
               !string.IsNullOrWhiteSpace(MidasOfferId) && !string.IsNullOrWhiteSpace(MidasZoneId);
    }

    public sealed class WeChatPlatformService : IPlatformService
    {
        private readonly Func<CancellationToken, UniTask> _initBridge;
        private readonly Func<CancellationToken, UniTask<OperationResult<string>>> _loginBridge;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult>> _shareBridge;
        private readonly Func<SafeAreaRect> _safeAreaBridge;
        private readonly Action _triggerGcBridge;
        private readonly Action<int> _setFpsBridge;

        public PlatformKind Kind => PlatformKind.WeChatMiniGame;
        public bool IsMiniGame => true;

        public WeChatPlatformService(
            Func<CancellationToken, UniTask<OperationResult<string>>> loginBridge = null,
            Func<string, string, CancellationToken, UniTask<OperationResult>> shareBridge = null,
            Func<CancellationToken, UniTask> initBridge = null,
            Func<SafeAreaRect> safeAreaBridge = null,
            Action triggerGcBridge = null,
            Action<int> setFpsBridge = null)
        {
            _loginBridge = loginBridge;
            _shareBridge = shareBridge;
            _initBridge = initBridge;
            _safeAreaBridge = safeAreaBridge;
            _triggerGcBridge = triggerGcBridge;
            _setFpsBridge = setFpsBridge;
        }

        public SafeAreaRect GetSafeArea()
            => _safeAreaBridge != null ? _safeAreaBridge() : new SafeAreaRect(0f, 0f, 750f, 1334f);

        public UniTask InitializeAsync(CancellationToken ct = default)
            => _initBridge != null ? _initBridge(ct) : UniTask.CompletedTask;

        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => _loginBridge != null
                ? _loginBridge(ct)
                : UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => _shareBridge != null
                ? _shareBridge(title, imageUrl, ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

        public void TriggerGC()
        {
            if (_triggerGcBridge != null) _triggerGcBridge();
            else GC.Collect();
        }

        public void SetTargetFrameRate(int fps)
            => _setFpsBridge?.Invoke(Math.Max(15, fps));
    }

    public sealed class WeChatHapticsDriver : IHapticsDriver
    {
        private readonly Action<HapticIntensity> _vibrateBridge;

        public WeChatHapticsDriver(Action<HapticIntensity> vibrateBridge = null)
            => _vibrateBridge = vibrateBridge;

        public void Trigger(HapticIntensity intensity)
        {
            if (intensity == HapticIntensity.None) return;
            _vibrateBridge?.Invoke(intensity);
        }
    }

    /// <summary>
    /// Synchronous storage bridge backed by official WeChatWASM.WX.CallJSFunctionWithReturn (zero custom .jslib).
    /// </summary>
    public class WeChatStorageBridge : DelegateSyncStorageBridge
    {
        public WeChatStorageBridge(
            Func<string, bool> hasKey = null,
            Func<string, string> getString = null,
            Action<string, string> setString = null,
            Action<string> deleteKey = null,
            Func<long?> getRemainingBytes = null)
            : base(hasKey, getString, setString, deleteKey, getRemainingBytes)
        {
        }
    }

    /// <summary>WeChat MiniGame ad provider covering Rewarded Video, Interstitial, and Banner formats.</summary>
    public sealed class WeChatAdMediationProvider : IAdMediationProvider, IBannerAdProvider, IDisposable
    {
        private readonly Func<string, OperationId, CancellationToken, UniTask<OperationResult>> _rewardedBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _interstitialBridge;
        private readonly Func<string, bool> _showBannerBridge;
        private readonly Action _hideBannerBridge;
        private readonly Action _disposeBridge;
        private int _disposed;

        public event Action<AdRevenueInfo> RevenueObserved;

        public WeChatAdMediationProvider(
            Func<string, OperationId, CancellationToken, UniTask<OperationResult>> rewardedBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> interstitialBridge = null,
            Func<string, bool> showBannerBridge = null,
            Action hideBannerBridge = null,
            Action disposeBridge = null)
        {
            _rewardedBridge = rewardedBridge;
            _interstitialBridge = interstitialBridge;
            _showBannerBridge = showBannerBridge;
            _hideBannerBridge = hideBannerBridge;
            _disposeBridge = disposeBridge;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _disposeBridge?.Invoke();
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => (string.Equals(operation, "rewarded", StringComparison.OrdinalIgnoreCase) ? _rewardedBridge != null
                : string.Equals(operation, "interstitial", StringComparison.OrdinalIgnoreCase) ? _interstitialBridge != null
                : string.Equals(operation, "banner", StringComparison.OrdinalIgnoreCase) ? _showBannerBridge != null
                : _rewardedBridge != null || _interstitialBridge != null || _showBannerBridge != null)
                ? CapabilityReadiness.Ready()
                : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
            => _interstitialBridge != null
                ? _interstitialBridge(placement, ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

        public UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId operationId, CancellationToken ct = default)
            => _rewardedBridge != null
                ? _rewardedBridge(placement, operationId, ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

        public bool ShowBanner(string placement)
            => _showBannerBridge != null && _showBannerBridge(placement);

        public void HideBanner()
            => _hideBannerBridge?.Invoke();

        public void NotifyRevenueObserved(AdRevenueInfo info)
            => RevenueObserved?.Invoke(info);
    }

    /// <summary>Protocol Family B (OrderPrecreatePushPoll) WeChat Midas payment channel.</summary>
    public sealed class WeChatMidasPurchaseChannel : IPurchaseChannel, IStoreCheckoutPreflight
    {
        private readonly WeChatAdapterConfig _config;

        public WeChatMidasPurchaseChannel(WeChatAdapterConfig config, bool isIosMiniGame,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> checkout)
            : this(config, () => isIosMiniGame, checkout)
        {
        }

        public WeChatMidasPurchaseChannel(WeChatAdapterConfig config, Func<bool> isIosMiniGameProvider,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> checkout)
            : this(isIosMiniGameProvider, checkout, null)
            => _config = config ?? throw new ArgumentNullException(nameof(config));

        private bool IsIosMiniGame => _isIosProvider != null && _isIosProvider();

        public CapabilityReadiness CheckCheckout(string storeSku)
        {
            var readiness = CheckReadiness();
            if (!readiness.IsReady) return readiness;
            return !string.IsNullOrWhiteSpace(storeSku) && (IsIosMiniGame || _config == null || _config.CanCheckout(storeSku))
                ? readiness : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
        }

        private readonly Func<bool> _isIosProvider;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _midasBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _ackBridge;

        public string StoreId => "wechat_midas";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability => IsIosMiniGame ? StorePaymentCapability.CustomerServiceRedirect : StorePaymentCapability.DirectIap;

        public WeChatMidasPurchaseChannel(
            bool isIosMiniGame = false,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> midasBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null)
            : this(() => isIosMiniGame, midasBridge, ackBridge)
        {
        }

        public WeChatMidasPurchaseChannel(
            Func<bool> isIosMiniGameProvider,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> midasBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null)
        {
            _isIosProvider = isIosMiniGameProvider;
            _midasBridge = midasBridge;
            _ackBridge = ackBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _midasBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_midasBridge == null) return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));
            return _midasBridge(storeSku, serverOrderIdOrNonce, ct);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => _ackBridge != null
                ? _ackBridge(storeTransactionToken, ct)
                : (_midasBridge != null
                    ? UniTask.FromResult(OperationResult.Completed(storeTransactionToken))
                    : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady)));
    }
}
