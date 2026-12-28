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
using HCGF.Kernel.Time;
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
        /// <summary>Maximum time to wait for a Douyin game payment callback before returning PendingRecovery.</summary>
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
            => ResolveBuyQuantity(storeSku) > 0 && (PayEnv == 0 || PayEnv == 1) &&
               !string.IsNullOrWhiteSpace(ZoneId) && !string.IsNullOrWhiteSpace(CurrencyType);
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

    public sealed class DouyinHapticsDriver : IHapticsDriver
    {
        private readonly Action<HapticIntensity> _vibrateBridge;

        public DouyinHapticsDriver(Action<HapticIntensity> vibrateBridge = null)
            => _vibrateBridge = vibrateBridge;

        public void Trigger(HapticIntensity intensity)
        {
            if (intensity == HapticIntensity.None) return;
            _vibrateBridge?.Invoke(intensity);
        }
    }

    /// <summary>
    /// Synchronous storage bridge backed by official TTSDK.TT.PlayerPrefs C# APIs (zero custom .jslib).
    /// </summary>
    public sealed class DouyinStorageBridge : ISyncStorageBridge
    {
        public DouyinStorageBridge(
            Func<string, bool> hasKey = null,
            Func<string, string> getString = null,
            Action<string, string> setString = null,
            Action<string> deleteKey = null,
            Func<long?> getRemainingBytes = null)
        {
            _host = new DelegateSyncStorageBridge(hasKey, getString, setString, deleteKey, getRemainingBytes);
        }

        private readonly DelegateSyncStorageBridge _host;
        private const string Index = "hcgf.storage.budget.v1";
        private const long Limit = 10L * 1024 * 1024;
        private string _confirmedIndex;

        // Single writer on the mini-game thread. Reserve growth before mutating
        // a slot, release space only after observing a shrink or deletion.
        private Dictionary<string, int> ReadIndex(out long used)
        {
            used = 0;
            var sizes = new Dictionary<string, int>(StringComparer.Ordinal);
            var raw = _host.GetString(Index);
            if (raw.Status == SyncStorageStatus.NotFound) return sizes;
            if (raw.Status != SyncStorageStatus.Ok || string.IsNullOrEmpty(raw.Value)) return null;
            used = Index.Length + raw.Value.Length;
            var rows = raw.Value.Split('|');
            if (rows[0] != "1") return null;
            for (int i = 1; i < rows.Length; i++)
            {
                int split = rows[i].IndexOf(':');
                if (split <= 0 || !int.TryParse(rows[i].Substring(split + 1),
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int bytes)) return null;
                var key = rows[i].Substring(0, split);
                if (sizes.ContainsKey(key)) return null;
                // An interrupted reservation may have reached disk before its data.
                // Reconcile once on opening the store or after an uncertain write.
                if (raw.Value != _confirmedIndex)
                {
                    var actual = _host.GetString(key);
                    if (actual.Status == SyncStorageStatus.NotFound) continue;
                    if (actual.Status != SyncStorageStatus.Ok) return null;
                    bytes = System.Text.Encoding.UTF8.GetByteCount(actual.Value);
                }
                sizes.Add(key, bytes);
                used += (long)key.Length + bytes;
            }
            if (raw.Value != _confirmedIndex)
            {
                var canonical = EncodeIndex(sizes, out used);
                if (canonical != raw.Value && SaveIndex(sizes) != SyncStorageStatus.Ok) return null;
                _confirmedIndex = canonical;
            }
            return sizes;
        }

        private static string EncodeIndex(Dictionary<string, int> sizes, out long used)
        {
            var text = new System.Text.StringBuilder("1");
            used = Index.Length;
            foreach (var pair in sizes)
            {
                text.Append('|').Append(pair.Key).Append(':').Append(pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                used += (long)pair.Key.Length + pair.Value;
            }
            used += text.Length;
            return text.ToString();
        }

        private SyncStorageStatus SaveIndex(Dictionary<string, int> sizes)
        {
            var encoded = EncodeIndex(sizes, out var used);
            if (used > Limit) return SyncStorageStatus.CapacityExceeded;
            _confirmedIndex = null;
            if (_host.SetString(Index, encoded) != SyncStorageStatus.Ok ||
                _host.GetString(Index).Value != encoded) return SyncStorageStatus.HostError;
            return SyncStorageStatus.Ok;
        }

        public long? GetRemainingBytes()
        {
            if (ReadIndex(out var used) == null) return null;
            return Math.Max(0L, Math.Min(Limit - used, _host.GetRemainingBytes() ?? Limit));
        }

        public SyncStorageResult GetString(string key) => _host.GetString(key);

        public SyncStorageStatus SetString(string key, string value)
        {
            if (string.IsNullOrEmpty(key) || key == Index || key.Contains("|") || key.Contains(":") || value == null)
                return SyncStorageStatus.Unsupported;
            var sizes = ReadIndex(out _);
            if (sizes == null) return SyncStorageStatus.HostError;
            int bytes = System.Text.Encoding.UTF8.GetByteCount(value);
            bool known = sizes.TryGetValue(key, out int old);
            if (!known || bytes > old)
            {
                sizes[key] = bytes;
                var reserved = SaveIndex(sizes);
                if (reserved != SyncStorageStatus.Ok) return reserved;
            }
            _confirmedIndex = null;
            var status = _host.SetString(key, value);
            var observed = _host.GetString(key);
            if (observed.Status == SyncStorageStatus.NotFound)
            {
                sizes.Remove(key);
                SaveIndex(sizes);
            }
            else if (observed.Status == SyncStorageStatus.Ok)
            {
                int actual = System.Text.Encoding.UTF8.GetByteCount(observed.Value);
                if (actual != sizes[key])
                {
                    sizes[key] = actual;
                    if (SaveIndex(sizes) != SyncStorageStatus.Ok) return SyncStorageStatus.HostError;
                }
                if (observed.Value == value)
                {
                    _confirmedIndex = EncodeIndex(sizes, out _);
                    return SyncStorageStatus.VerifiedWrite;
                }
            }
            return status == SyncStorageStatus.Unsupported ? status : SyncStorageStatus.HostError;
        }

        public SyncStorageStatus Remove(string key)
        {
            if (key == Index) return SyncStorageStatus.Unsupported;
            var sizes = ReadIndex(out _);
            if (sizes == null) return SyncStorageStatus.HostError;
            _confirmedIndex = null;
            if (_host.Remove(key) != SyncStorageStatus.Ok || _host.GetString(key).Status != SyncStorageStatus.NotFound)
                return SyncStorageStatus.HostError;
            if (!sizes.Remove(key))
            {
                _confirmedIndex = EncodeIndex(sizes, out _);
                return SyncStorageStatus.Ok;
            }
            var saved = SaveIndex(sizes);
            if (saved == SyncStorageStatus.Ok)
                _confirmedIndex = EncodeIndex(sizes, out _);
            return saved;
        }
    }

    /// <summary>Douyin MiniGame ad provider covering Rewarded Video, Interstitial, and Banner formats.</summary>
    public sealed class DouyinAdMediationProvider : IAdMediationProvider, IBannerAdProvider, IDisposable
    {
        private readonly Func<string, OperationId, CancellationToken, UniTask<OperationResult>> _rewardedBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _interstitialBridge;
        private readonly Func<string, bool> _showBannerBridge;
        private readonly Action _hideBannerBridge;
        private readonly Action _disposeBridge;
        private int _disposed;

        public event Action<AdRevenueInfo> RevenueObserved;

        public DouyinAdMediationProvider(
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

    public interface IDouyinRecorderBridge
    {
        bool RecorderAvailable { get; }
        bool StartRecording(bool audio, int seconds, Action started, Action<int> error, Action<string> complete);
        bool StopRecording(Action<string> complete, Action<int> error);
        UniTask<OperationResult> ShareRecordingAsync(string path, CancellationToken ct);
    }

    public sealed class DouyinGameRecorderService : IGameRecorderService, IRecordingControl
    {
        private readonly Action _startBridge;
        private readonly Action _stopBridge;
        private readonly Func<CancellationToken, UniTask<OperationResult>> _shareBridge;
        private readonly IDouyinRecorderBridge _sdk;
        private int _epoch;
        private string _path;
        private bool _stopPending, _discard;

        public bool IsSupported => _sdk?.RecorderAvailable ??
            (_shareBridge != null && _startBridge != null && _stopBridge != null);
        public bool IsRecording => State == RecordingState.Recording || State == RecordingState.Stopping;
        private readonly IClock _clock;
        private long _deadline;
        private int _seconds;
        private RecordingState _state;
        private long Now => _clock?.MonotonicMilliseconds ??
            (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1000d / System.Diagnostics.Stopwatch.Frequency));

        public RecordingState State
        {
            get { CheckDeadline(); return _state; }
            private set => _state = value;
        }

        // Some runtimes acknowledge Stop without completing very short clips.
        // Check at the next observation or callback, including after app suspension.
        private void CheckDeadline()
        {
            if (_deadline == 0 || Now < _deadline) return;
            bool needsStop = _state == RecordingState.Starting || _state == RecordingState.Recording;
            Fail(_epoch, -4);
            if (needsStop)
            {
                try { _sdk.StopRecording(_ => { }, _ => { }); }
                catch (Exception) { /* The expired session is already invalidated. */ }
            }
        }
        public int LastError { get; private set; }

        public DouyinGameRecorderService(
            Func<CancellationToken, UniTask<OperationResult>> shareBridge = null,
            Action startBridge = null,
            Action stopBridge = null)
        {
            _shareBridge = shareBridge;
            _startBridge = startBridge;
            _stopBridge = stopBridge;
        }

        private DouyinGameRecorderService(IDouyinRecorderBridge sdk, IClock clock)
        {
            _sdk = sdk ?? throw new ArgumentNullException(nameof(sdk));
            _clock = clock;
        }

        public static DouyinGameRecorderService FromBridge(IDouyinRecorderBridge sdk, IClock clock = null)
            => new DouyinGameRecorderService(sdk, clock);

        public void StartRecording() => Start(true, 600);
        public void StartSilentRecording(int maxSeconds)
        {
            if (maxSeconds <= 0 || _sdk == null) return;
            Start(false, maxSeconds);
        }

        private void Start(bool audio, int seconds)
        {
            if (IsRecording || State == RecordingState.Starting) return;
            _path = null;
            _stopPending = _discard = false;
            LastError = 0;
            _seconds = seconds;
            if (_sdk != null) _deadline = Now + 10000;
            State = RecordingState.Starting;
            int epoch = ++_epoch;
            try
            {
                if (!IsSupported) { Fail(epoch, -1); return; }
                if (_sdk == null)
                {
                    _startBridge();
                    Started(epoch);
                }
                else if (!_sdk.StartRecording(audio, seconds, () => Started(epoch),
                    code => Fail(epoch, code), path => Complete(epoch, path)))
                    Fail(epoch, -1);
            }
            catch (Exception) { Fail(epoch, -2); }
        }

        private void Started(int epoch)
        {
            if (epoch != _epoch || State != RecordingState.Starting) return;
            if (_sdk != null) _deadline = Now + _seconds * 1000L + 10000;
            State = RecordingState.Recording;
            if (_stopPending) StopRecording();
        }

        public void StopRecording()
        {
            if (State == RecordingState.Starting) { _stopPending = true; return; }
            if (State != RecordingState.Recording) return;
            if (_sdk != null) _deadline = Now + 10000;
            State = RecordingState.Stopping;
            int epoch = _epoch;
            try
            {
                if (_sdk == null)
                {
                    _stopBridge();
                    Complete(epoch, null);
                }
                else if (!_sdk.StopRecording(path => Complete(epoch, path), code => Fail(epoch, code)))
                    Fail(epoch, -1);
            }
            catch (Exception) { Fail(epoch, -2); }
        }

        public void DiscardRecording()
        {
            _discard = true;
            _path = null;
            if (State == RecordingState.Ready) State = RecordingState.Discarded;
            StopRecording();
        }

        private void Complete(int epoch, string path)
        {
            CheckDeadline();
            if (epoch != _epoch) return;
            if (!_discard && _sdk != null && string.IsNullOrWhiteSpace(path)) { Fail(epoch, -3); return; }
            _deadline = 0;
            ++_epoch;
            _path = _discard ? null : path;
            State = _discard ? RecordingState.Discarded : RecordingState.Ready;
        }

        private void Fail(int epoch, int code)
        {
            if (epoch != _epoch) return;
            _deadline = 0;
            ++_epoch;
            State = RecordingState.Failed;
            LastError = code;
            _path = null;
        }

        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (State != RecordingState.Ready || !IsSupported)
                return UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
            return _sdk == null ? _shareBridge(ct) : _sdk.ShareRecordingAsync(_path, ct);
        }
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
    public sealed class DouyinPurchaseChannel : IPurchaseChannel, IStoreCheckoutPreflight
    {
        private readonly DouyinAdapterConfig _config;

        public DouyinPurchaseChannel(DouyinAdapterConfig config, bool isIosMiniGame,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> checkout)
            : this(config, () => isIosMiniGame, checkout)
        {
        }

        public DouyinPurchaseChannel(DouyinAdapterConfig config, Func<bool> isIosMiniGameProvider,
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> checkout)
            : this(checkout, null, isIosMiniGameProvider)
            => _config = config ?? throw new ArgumentNullException(nameof(config));

        private bool IsIosMiniGame => _isIosProvider != null && _isIosProvider();

        public CapabilityReadiness CheckCheckout(string storeSku)
        {
            var readiness = CheckReadiness();
            if (!readiness.IsReady) return readiness;
            return !string.IsNullOrWhiteSpace(storeSku) && (_config == null || _config.CanCheckout(storeSku))
                ? readiness : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
        }

        private readonly Func<bool> _isIosProvider;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _ttBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _ackBridge;

        public string StoreId => "douyin_pay";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability =>
            IsIosMiniGame ? StorePaymentCapability.Disabled : StorePaymentCapability.DirectIap;

        public DouyinPurchaseChannel(
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> ttBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null,
            bool isIosMiniGame = false)
            : this(ttBridge, ackBridge, () => isIosMiniGame)
        {
        }

        public DouyinPurchaseChannel(
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> ttBridge,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge,
            Func<bool> isIosMiniGameProvider)
        {
            _isIosProvider = isIosMiniGameProvider;
            _ttBridge = ttBridge;
            _ackBridge = ackBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (IsIosMiniGame)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.PlatformUnsupported);
            return _ttBridge != null
                ? CapabilityReadiness.Ready()
                : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);
        }

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (IsIosMiniGame)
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
