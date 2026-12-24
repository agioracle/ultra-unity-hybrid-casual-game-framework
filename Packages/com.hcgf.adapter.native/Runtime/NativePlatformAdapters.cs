using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.Native
{
    public sealed class NativePlatformService : IPlatformService
    {
        public PlatformKind Kind
        {
            get
            {
#if UNITY_IOS
                return PlatformKind.Ios;
#else
                return PlatformKind.Android;
#endif
            }
        }

        public bool IsMiniGame => false;

        public SafeAreaRect GetSafeArea()
        {
#if UNITY_5_3_OR_NEWER
            var sa = UnityEngine.Screen.safeArea;
            return new SafeAreaRect(sa.x, sa.y, sa.width, sa.height);
#else
            return new SafeAreaRect(0f, 0f, 1080f, 1920f);
#endif
        }

        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;
        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult<string>.Completed("native_device_account"));
        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("native_share"));
        public void TriggerGC() => GC.Collect();

        public void SetTargetFrameRate(int fps)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.targetFrameRate = fps;
#endif
        }
    }

    /// <summary>Protocol Family A (ReceiptPull) channel descriptor for Apple App Store / Google Play.</summary>
    public sealed class NativeReceiptPullPurchaseChannel : IPurchaseChannel
    {
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _storeBridge;
        public string StoreId { get; }
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
        public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;

        public NativeReceiptPullPurchaseChannel(string storeId = "google_play", Func<string, string, CancellationToken, UniTask<OperationResult<string>>> storeBridge = null)
        {
            StoreId = string.IsNullOrWhiteSpace(storeId) ? "google_play" : storeId;
            _storeBridge = storeBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _storeBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_storeBridge == null)
                return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));
            return _storeBridge(storeSku, serverOrderIdOrNonce, ct);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed(storeTransactionToken));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.native", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp)]
    internal sealed class NativePlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NativePlatformService, IPlatformService>();
    }
}
