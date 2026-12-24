using System;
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

namespace HCGF.Adapter.Douyin
{
    public sealed class DouyinPlatformService : IPlatformService
    {
        public PlatformKind Kind => PlatformKind.DouyinMiniGame;
        public bool IsMiniGame => true;
        public SafeAreaRect GetSafeArea() => new SafeAreaRect(0f, 0f, 750f, 1334f);
        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;
        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult<string>.Completed("tt_login_code"));
        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("tt_share"));
        public void TriggerGC() => GC.Collect();
        public void SetTargetFrameRate(int fps) { }
    }

    public sealed class DouyinGameRecorderService : IGameRecorderService
    {
        public bool IsSupported => true;
        public bool IsRecording { get; private set; }
        public void StartRecording() => IsRecording = true;
        public void StopRecording() => IsRecording = false;
        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("tt_video_shared"));
    }

    public sealed class DouyinSidebarService : ISidebarService
    {
        public bool IsSupported => true;
        public bool EnteredFromSidebar { get; set; }
        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default) => UniTask.FromResult(EnteredFromSidebar);
        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("tt_sidebar_navigated"));
    }

    public sealed class DouyinPurchaseChannel : IPurchaseChannel
    {
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _ttBridge;
        public string StoreId => "douyin_pay";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;

        public DouyinPurchaseChannel(Func<string, string, CancellationToken, UniTask<OperationResult<string>>> ttBridge = null) => _ttBridge = ttBridge;

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _ttBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
            => _ttBridge == null ? UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady)) : _ttBridge(storeSku, serverOrderIdOrNonce, ct);

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed(storeTransactionToken));
    }

    public sealed class DouyinJslibStorageBridge : ISyncStorageBridge
    {
        public SyncStorageResult GetString(string key) => new SyncStorageResult(SyncStorageStatus.Unsupported);
        public SyncStorageStatus SetString(string key, string value) => SyncStorageStatus.Unsupported;
        public SyncStorageStatus Remove(string key) => SyncStorageStatus.Unsupported;
        public long? GetRemainingBytes() => null;
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DouyinPlatformService, IPlatformService>();
    }

    [HcgfProvider(Contract = typeof(IGameRecorderService), Id = "hcgf.recorder.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinRecorderProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DouyinGameRecorderService, IGameRecorderService>();
    }

    [HcgfProvider(Contract = typeof(ISidebarService), Id = "hcgf.sidebar.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSidebarProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DouyinSidebarService, ISidebarService>();
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.douyin", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.DouyinMiniGame)]
    internal sealed class DouyinSaveStoreProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterInstance<ISaveBucketStore>(new MiniGameSyncBucketStore(new DouyinJslibStorageBridge()));
    }
}
