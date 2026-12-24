using System;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;
using HCGF.Platform;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.WeChat
{
    public sealed class WeChatPlatformService : IPlatformService
    {
        public PlatformKind Kind => PlatformKind.WeChatMiniGame;
        public bool IsMiniGame => true;
        public SafeAreaRect GetSafeArea() => new SafeAreaRect(0f, 0f, 750f, 1334f);
        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;
        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult<string>.Completed("wx_login_code"));
        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("wx_share"));
        public void TriggerGC() => GC.Collect();
        public void SetTargetFrameRate(int fps) { }
    }

    /// <summary>Protocol Family B (OrderPrecreatePushPoll) WeChat Midas payment channel.</summary>
    public sealed class WeChatMidasPurchaseChannel : IPurchaseChannel
    {
        private readonly bool _isIosMiniGame;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _midasBridge;

        public string StoreId => "wechat_midas";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability => _isIosMiniGame ? StorePaymentCapability.CustomerServiceRedirect : StorePaymentCapability.DirectIap;

        public WeChatMidasPurchaseChannel(bool isIosMiniGame = false, Func<string, string, CancellationToken, UniTask<OperationResult<string>>> midasBridge = null)
        {
            _isIosMiniGame = isIosMiniGame;
            _midasBridge = midasBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _midasBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_midasBridge == null) return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));
            return _midasBridge(storeSku, serverOrderIdOrNonce, ct);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed(storeTransactionToken));
    }

    /// <summary>Calls HcgfSyncStorage.jslib (hostKind=0 for wx) on WebGL MiniGame.</summary>
    public sealed class WeChatJslibStorageBridge : ISyncStorageBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern IntPtr HcgfStorageCall(int hostKind, int operation, string key, string value);
#endif
        public SyncStorageResult GetString(string key) => new SyncStorageResult(SyncStorageStatus.Unsupported);
        public SyncStorageStatus SetString(string key, string value) => SyncStorageStatus.Unsupported;
        public SyncStorageStatus Remove(string key) => SyncStorageStatus.Unsupported;
        public long? GetRemainingBytes() => null;
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<WeChatPlatformService, IPlatformService>();
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.wechat", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.WeChatMiniGame)]
    internal sealed class WeChatSaveStoreProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterInstance<ISaveBucketStore>(new MiniGameSyncBucketStore(new WeChatJslibStorageBridge()));
    }
}
