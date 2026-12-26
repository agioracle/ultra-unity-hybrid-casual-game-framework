using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Platform
{
    public enum HapticIntensity : byte
    {
        None = 0,
        Light = 1,
        Medium = 2,
        Heavy = 3,
        Success = 4,
        Warning = 5,
        Failure = 6
    }

    public enum HapticStrength : byte
    {
        Weak = 0,
        Normal = 1,
        Strong = 2
    }

    public enum PlatformKind : byte
    {
        Editor = 0,
        Android = 1,
        Ios = 2,
        WeChatMiniGame = 3,
        DouyinMiniGame = 4,
        WebGl = 5,
        Standalone = 6
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IPlatformService
    {
        PlatformKind Kind { get; }
        bool IsMiniGame { get; }
        SafeAreaRect GetSafeArea();
        UniTask InitializeAsync(CancellationToken ct = default);
        UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default);
        UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default);
        void TriggerGC();
        void SetTargetFrameRate(int fps);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IHapticsDriver
    {
        void Trigger(HapticIntensity intensity);
    }

    // Optional service diagnostics. Acceptance does not guarantee device vibration.
    public interface IHapticsDiagnostics
    {
        int PlayedCount { get; }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IHapticsService
    {
        bool Enabled { get; set; }
        HapticStrength Strength { get; set; }
        void Play(HapticIntensity intensity);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IGameRecorderService
    {
        bool IsSupported { get; }
        bool IsRecording { get; }
        void StartRecording();
        void StopRecording();
        UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default);
    }

    public enum RecordingState { Idle, Starting, Recording, Stopping, Ready, Discarded, Failed }

    /// <summary>Optional control on a recorder that confirms completion asynchronously.</summary>
    public interface IRecordingControl
    {
        RecordingState State { get; }
        int LastError { get; }
        void StartSilentRecording(int maxSeconds);
        // Drops the handle. File lifetime is controlled by the platform.
        void DiscardRecording();
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface ISidebarService
    {
        bool IsSupported { get; }
        UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default);
        UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default);
    }
}
