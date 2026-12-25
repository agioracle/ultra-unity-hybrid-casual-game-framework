using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Platform;

namespace HCGF.Adapter.Douyin
{
    /// <summary>
    /// Configuration for Douyin MiniGame official SDK (TTSDK >= 6.0.0 / TTSDK.TT) integration.
    /// Registered via IModuleInstallContext settings or constructed directly in tests.
    /// </summary>
    public sealed class DouyinAdapterConfig
    {
        public string RewardedAdUnitId { get; set; } = string.Empty;
        public string InterstitialAdUnitId { get; set; } = string.Empty;
        public string BannerAdUnitId { get; set; } = string.Empty;
        public int BannerRefreshIntervalsSec { get; set; } = 30;

        public string ZoneId { get; set; } = "1";
        /// <summary>0 = production, 1 = sandbox (Douyin game payment).</summary>
        public int PayEnv { get; set; } = 0;
        public string CurrencyType { get; set; } = "CNY";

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

        public int ResolveBuyQuantity(string storeSku)
        {
            if (!string.IsNullOrWhiteSpace(storeSku))
            {
                if (SkuBuyQuantities != null && SkuBuyQuantities.TryGetValue(storeSku, out var qty) && qty > 0)
                    return qty;
                if (int.TryParse(storeSku, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                    return parsed;
            }
            return 1;
        }
    }

    public sealed class DouyinPlatformService : IPlatformService
    {
        private readonly Func<CancellationToken, UniTask> _initBridge;
        private readonly Func<CancellationToken, UniTask<OperationResult<string>>> _loginBridge;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult>> _shareBridge;
        private readonly Func<SafeAreaRect> _safeAreaBridge;
        private readonly Action _triggerGcBridge;
        private readonly Action<int> _setFpsBridge;

        public PlatformKind Kind => PlatformKind.DouyinMiniGame;
        public bool IsMiniGame => true;

        public DouyinPlatformService(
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

    public sealed class DouyinHapticsService : IHapticsService
    {
        private readonly Action<HapticIntensity> _vibrateBridge;
        public bool Enabled { get; set; } = true;

        public DouyinHapticsService(Action<HapticIntensity> vibrateBridge = null)
            => _vibrateBridge = vibrateBridge;

        public void Play(HapticIntensity intensity)
        {
            if (!Enabled || intensity == HapticIntensity.None) return;
            _vibrateBridge?.Invoke(intensity);
        }
    }

    /// <summary>
    /// Synchronous storage bridge backed by official TTSDK.TT.PlayerPrefs C# APIs (zero custom .jslib).
    /// </summary>
    public sealed class DouyinStorageBridge : DelegateSyncStorageBridge
    {
        public DouyinStorageBridge(
            Func<string, bool> hasKey = null,
            Func<string, string> getString = null,
            Action<string, string> setString = null,
            Action<string> deleteKey = null,
            Func<long?> getRemainingBytes = null)
            : base(hasKey, getString, setString, deleteKey, getRemainingBytes)
        {
        }
    }

    /// <summary>Douyin MiniGame ad provider covering Rewarded Video, Interstitial, and Banner formats.</summary>
    public sealed class DouyinAdMediationProvider : IAdMediationProvider, IBannerAdProvider
    {
        private readonly Func<string, OperationId, CancellationToken, UniTask<OperationResult>> _rewardedBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _interstitialBridge;
        private readonly Func<string, bool> _showBannerBridge;
        private readonly Action _hideBannerBridge;

        public event Action<AdRevenueInfo> RevenueObserved;

        public DouyinAdMediationProvider(
            Func<string, OperationId, CancellationToken, UniTask<OperationResult>> rewardedBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> interstitialBridge = null,
            Func<string, bool> showBannerBridge = null,
            Action hideBannerBridge = null)
        {
            _rewardedBridge = rewardedBridge;
            _interstitialBridge = interstitialBridge;
            _showBannerBridge = showBannerBridge;
            _hideBannerBridge = hideBannerBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => (_rewardedBridge != null || _interstitialBridge != null || _showBannerBridge != null)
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

    public sealed class DouyinGameRecorderService : IGameRecorderService
    {
        private readonly Action _startBridge;
        private readonly Action _stopBridge;
        private readonly Func<CancellationToken, UniTask<OperationResult>> _shareBridge;

        public bool IsSupported => _shareBridge != null;
        public bool IsRecording { get; private set; }

        public DouyinGameRecorderService(
            Func<CancellationToken, UniTask<OperationResult>> shareBridge = null,
            Action startBridge = null,
            Action stopBridge = null)
        {
            _shareBridge = shareBridge;
            _startBridge = startBridge;
            _stopBridge = stopBridge;
        }

        public void StartRecording()
        {
            if (!IsSupported) return;
            _startBridge?.Invoke();
            IsRecording = true;
        }

        public void StopRecording()
        {
            if (IsRecording) _stopBridge?.Invoke();
            IsRecording = false;
        }

        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => _shareBridge != null
                ? _shareBridge(ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
    }

    public sealed class DouyinSidebarService : ISidebarService
    {
        private readonly Func<CancellationToken, UniTask<bool>> _checkEnteredBridge;
        private readonly Func<CancellationToken, UniTask<OperationResult>> _navigateBridge;

        public bool IsSupported => _navigateBridge != null;
        public bool EnteredFromSidebar { get; set; }

        public DouyinSidebarService(
            Func<CancellationToken, UniTask<OperationResult>> navigateBridge = null,
            Func<CancellationToken, UniTask<bool>> checkEnteredBridge = null)
        {
            _navigateBridge = navigateBridge;
            _checkEnteredBridge = checkEnteredBridge;
        }

        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default)
            => _checkEnteredBridge != null ? _checkEnteredBridge(ct) : UniTask.FromResult(EnteredFromSidebar);

        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
            => _navigateBridge != null
                ? _navigateBridge(ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
    }

    /// <summary>Protocol Family B (OrderPrecreatePushPoll) Douyin GamePay channel.</summary>
    public sealed class DouyinPurchaseChannel : IPurchaseChannel
    {
        private readonly bool _isIosMiniGame;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _ttBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _ackBridge;

        public string StoreId => "douyin_pay";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability =>
            _isIosMiniGame ? StorePaymentCapability.Disabled : StorePaymentCapability.DirectIap;

        public DouyinPurchaseChannel(
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> ttBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null,
            bool isIosMiniGame = false)
        {
            _isIosMiniGame = isIosMiniGame;
            _ttBridge = ttBridge;
            _ackBridge = ackBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (_isIosMiniGame)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            return _ttBridge != null
                ? CapabilityReadiness.Ready()
                : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
        }

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_isIosMiniGame)
                return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.PlatformUnsupported));
            return _ttBridge == null
                ? UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady))
                : _ttBridge(storeSku, serverOrderIdOrNonce, ct);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => _ackBridge != null
                ? _ackBridge(storeTransactionToken, ct)
                : (_ttBridge != null
                    ? UniTask.FromResult(OperationResult.Completed(storeTransactionToken))
                    : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady)));
    }
}
