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
        private readonly Func<CancellationToken, UniTask<OperationResult<string>>> _loginBridge;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult>> _shareBridge;

        public PlatformKind Kind => PlatformKind.DouyinMiniGame;
        public bool IsMiniGame => true;

        public DouyinPlatformService(
            Func<CancellationToken, UniTask<OperationResult<string>>> loginBridge = null,
            Func<string, string, CancellationToken, UniTask<OperationResult>> shareBridge = null)
        {
            _loginBridge = loginBridge;
            _shareBridge = shareBridge;
        }

        public SafeAreaRect GetSafeArea() => new SafeAreaRect(0f, 0f, 750f, 1334f);

        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;

        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => _loginBridge != null
                ? _loginBridge(ct)
                : UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => _shareBridge != null
                ? _shareBridge(title, imageUrl, ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

        public void TriggerGC() => GC.Collect();
        public void SetTargetFrameRate(int fps) { }
    }

    public sealed class DouyinGameRecorderService : IGameRecorderService
    {
        private readonly Func<CancellationToken, UniTask<OperationResult>> _shareBridge;
        public bool IsSupported => _shareBridge != null;
        public bool IsRecording { get; private set; }

        public DouyinGameRecorderService(Func<CancellationToken, UniTask<OperationResult>> shareBridge = null)
            => _shareBridge = shareBridge;

        public void StartRecording() { if (IsSupported) IsRecording = true; }
        public void StopRecording() => IsRecording = false;
        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => _shareBridge != null
                ? _shareBridge(ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
    }

    public sealed class DouyinSidebarService : ISidebarService
    {
        private readonly Func<CancellationToken, UniTask<OperationResult>> _navigateBridge;
        public bool IsSupported => _navigateBridge != null;
        public bool EnteredFromSidebar { get; set; }

        public DouyinSidebarService(Func<CancellationToken, UniTask<OperationResult>> navigateBridge = null)
            => _navigateBridge = navigateBridge;

        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default) => UniTask.FromResult(EnteredFromSidebar);
        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
            => _navigateBridge != null
                ? _navigateBridge(ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));
    }

    public sealed class DouyinPurchaseChannel : IPurchaseChannel
    {
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _ttBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _ackBridge;
        public string StoreId => "douyin_pay";
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.OrderPrecreatePushPoll;
        public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;

        public DouyinPurchaseChannel(
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> ttBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null)
        {
            _ttBridge = ttBridge;
            _ackBridge = ackBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _ttBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
            => _ttBridge == null ? UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady)) : _ttBridge(storeSku, serverOrderIdOrNonce, ct);

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => _ackBridge != null
                ? _ackBridge(storeTransactionToken, ct)
                : (_ttBridge != null
                    ? UniTask.FromResult(OperationResult.Completed(storeTransactionToken))
                    : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady)));
    }

    /// <summary>Calls HcgfSyncStorage.jslib (hostKind=1 for tt) on WebGL MiniGame with WASM heap cleanup.</summary>
    public sealed class DouyinJslibStorageBridge : JslibSyncStorageBridge
    {
        public DouyinJslibStorageBridge(Func<int, int, string, string, string> customInvoker = null)
            : base(hostKind: 1, customInvoker: customInvoker) { }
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
