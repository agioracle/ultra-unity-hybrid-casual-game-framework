using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Adapter.Native
{
    public sealed class NativePlatformService : IPlatformService
    {
        private readonly Func<CancellationToken, UniTask<OperationResult<string>>> _loginBridge;
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult>> _shareBridge;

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

        [HCGF.Contracts.Modules.Preserve]
        public NativePlatformService(
            Func<CancellationToken, UniTask<OperationResult<string>>> loginBridge = null,
            Func<string, string, CancellationToken, UniTask<OperationResult>> shareBridge = null)
        {
            _loginBridge = loginBridge;
            _shareBridge = shareBridge;
        }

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
            => _loginBridge != null
                ? _loginBridge(ct)
                : UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => _shareBridge != null
                ? _shareBridge(title, imageUrl, ct)
                : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady));

        public void TriggerGC() => GC.Collect();

        public void SetTargetFrameRate(int fps)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.targetFrameRate = Math.Max(15, fps);
#endif
        }
    }

    /// <summary>Protocol Family A (ReceiptPull) channel descriptor for Apple App Store / Google Play.</summary>
    public sealed class NativeReceiptPullPurchaseChannel : IPurchaseChannel, IStoreProductMetadataProvider
    {
        private readonly Func<string, string, CancellationToken, UniTask<OperationResult<string>>> _storeBridge;
        private readonly Func<string, CancellationToken, UniTask<OperationResult>> _ackBridge;
        private readonly Func<IReadOnlyList<string>, CancellationToken, UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>>> _metadataBridge;
        public string StoreId { get; }
        public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
        public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;

        public NativeReceiptPullPurchaseChannel(
            string storeId = "google_play",
            Func<string, string, CancellationToken, UniTask<OperationResult<string>>> storeBridge = null,
            Func<string, CancellationToken, UniTask<OperationResult>> ackBridge = null,
            Func<IReadOnlyList<string>, CancellationToken, UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>>> metadataBridge = null)
        {
            StoreId = string.IsNullOrWhiteSpace(storeId) ? "google_play" : storeId;
            _storeBridge = storeBridge;
            _ackBridge = ackBridge;
            _metadataBridge = metadataBridge;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _storeBridge != null ? CapabilityReadiness.Ready() : CapabilityReadiness.Of(CapabilityReadinessStatus.NotInstalled, ErrorCode.NotReady);

        public UniTask<OperationResult<IReadOnlyList<StoreProductMetadata>>> FetchProductsAsync(
            IReadOnlyList<string> storeSkus,
            CancellationToken ct = default)
        {
            if (_metadataBridge == null)
                return UniTask.FromResult(OperationResult<IReadOnlyList<StoreProductMetadata>>.Unavailable(ErrorCode.NotReady));
            return _metadataBridge(storeSkus ?? Array.Empty<string>(), ct);
        }

        public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku, string serverOrderIdOrNonce, CancellationToken ct = default)
        {
            if (_storeBridge == null)
                return UniTask.FromResult(OperationResult<string>.Unavailable(ErrorCode.NotReady));
            return _storeBridge(storeSku, serverOrderIdOrNonce, ct);
        }

        public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            => _ackBridge != null
                ? _ackBridge(storeTransactionToken, ct)
                : (_storeBridge != null
                    ? UniTask.FromResult(OperationResult.Completed(storeTransactionToken))
                    : UniTask.FromResult(OperationResult.Unavailable(ErrorCode.NotReady)));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.native", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.NativeApp)]
    internal sealed class NativePlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NativePlatformService, IPlatformService>();
    }
}
