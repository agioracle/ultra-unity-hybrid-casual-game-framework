using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Platform
{
    public sealed class DefaultPlatformService : IPlatformService
    {
        public PlatformKind Kind
        {
            get
            {
#if UNITY_EDITOR
                return PlatformKind.Editor;
#elif WECHAT_MINIGAME
                return PlatformKind.WeChatMiniGame;
#elif DOUYIN_MINIGAME
                return PlatformKind.DouyinMiniGame;
#elif UNITY_ANDROID
                return PlatformKind.Android;
#elif UNITY_IOS
                return PlatformKind.Ios;
#elif UNITY_WEBGL
                return PlatformKind.WebGl;
#else
                return PlatformKind.Standalone;
#endif
            }
        }

        public bool IsMiniGame => Kind == PlatformKind.WeChatMiniGame || Kind == PlatformKind.DouyinMiniGame;

        public SafeAreaRect GetSafeArea()
        {
#if UNITY_5_3_OR_NEWER
            var r = UnityEngine.Screen.safeArea;
            return new SafeAreaRect(r.x, r.y, r.width, r.height);
#else
            return new SafeAreaRect(0f, 0f, 1080f, 1920f);
#endif
        }

        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;

        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult<string>.Completed("guest_local"));

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("local_share"));

        public void TriggerGC() => GC.Collect();

        public void SetTargetFrameRate(int fps)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.targetFrameRate = Math.Max(15, fps);
#endif
        }
    }

    public sealed class DefaultHapticsService : IHapticsService
    {
        public bool Enabled { get; set; } = true;
        public void Play(HapticIntensity intensity)
        {
            if (!Enabled || intensity == HapticIntensity.None) return;
#if UNITY_5_3_OR_NEWER && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (intensity >= HapticIntensity.Heavy)
                UnityEngine.Handheld.Vibrate();
#endif
        }
    }

    public sealed class NullGameRecorderService : IGameRecorderService
    {
        public bool IsSupported => false;
        public bool IsRecording => false;
        public void StartRecording() { }
        public void StopRecording() { }
        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported));
    }

    public sealed class NullSidebarService : ISidebarService
    {
        public bool IsSupported => false;
        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default) => UniTask.FromResult(false);
        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.default", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class DefaultPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DefaultPlatformService, IPlatformService>();
    }

    [HcgfProvider(Contract = typeof(IHapticsService), Id = "hcgf.haptics.default", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class DefaultHapticsProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DefaultHapticsService, IHapticsService>();
    }

    [HcgfProvider(Contract = typeof(IGameRecorderService), Id = "hcgf.recorder.null", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class NullRecorderProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NullGameRecorderService, IGameRecorderService>();
    }

    [HcgfProvider(Contract = typeof(ISidebarService), Id = "hcgf.sidebar.null", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class NullSidebarProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NullSidebarService, ISidebarService>();
    }
}
