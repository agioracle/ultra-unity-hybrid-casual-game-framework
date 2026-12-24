using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Contracts.UI
{
    public readonly struct SafeAreaRect : IEquatable<SafeAreaRect>
    {
        public float X { get; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }

        public SafeAreaRect(float x, float y, float width, float height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public bool Equals(SafeAreaRect other)
            => X.Equals(other.X) && Y.Equals(other.Y) && Width.Equals(other.Width) && Height.Equals(other.Height);
        public override bool Equals(object obj) => obj is SafeAreaRect other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Width, Height);
    }

    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public float X { get; }
        public float Y { get; }
        public Vec2(float x, float y) { X = x; Y = y; }
        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    public readonly struct ColorRgba32 : IEquatable<ColorRgba32>
    {
        public uint Value { get; }
        public ColorRgba32(uint value) => Value = value;
        public static readonly ColorRgba32 White = new ColorRgba32(0xFFFFFFFFu);
        public bool Equals(ColorRgba32 other) => Value == other.Value;
        public override bool Equals(object obj) => obj is ColorRgba32 other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
    }

    public interface IWindowView
    {
        void SetVisible(bool visible);
        void DestroyView();
    }

    public interface IWindowPresenter : IDisposable
    {
        UILayer Layer { get; }
        bool CacheOnClose { get; }
        bool Fullscreen { get; }
        bool CloseOnBack { get; }
        bool IsOpen { get; }
        UniTask OpenInternalAsync(object args, CancellationToken ct);
        void BeginClose();
        void CloseInternal();
    }

    public interface IUIService
    {
        int OpenCount { get; }
        UniTask<TPresenter> OpenAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter;
        UniTask<TPresenter> OpenAsync<TPresenter, TArgs>(TArgs args, CancellationToken ct = default) where TPresenter : class, IWindowPresenter;
        bool Close<TPresenter>() where TPresenter : class, IWindowPresenter;
        bool HandleBackPressed();
    }

    public interface IRedDotService
    {
        void SetCount(string path, int count);
        int GetCount(string path);
        IDisposable Subscribe(string path, Action<int> onChanged);
    }

    public interface IPopupQueue
    {
        void Enqueue(int priority, Func<bool> canShow, Func<CancellationToken, UniTask> showAction);
        void Pause();
        void Resume();
        void Clear();
    }
}

namespace HCGF.Contracts.Audio
{
    [HcgfCapability(ProviderCardinality.Single)]
    public interface IAudioService
    {
        bool MusicEnabled { get; set; }
        bool SfxEnabled { get; set; }
        UniTask PlayMusicAsync(string address, float fadeSeconds = 0.4f, CancellationToken ct = default);
        void StopMusic(float fadeSeconds = 0.25f);
        UniTask PreloadSfxAsync(string address, CancellationToken ct = default);
        void PlaySfx(string address, float volume = 1f, float pitch = 1f);
        void ReleaseSfxCache();
    }
}

namespace HCGF.Contracts.Feedback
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

    public readonly struct FeedbackCue
    {
        public int SoundId { get; }
        public HapticIntensity Haptic { get; }
        public float Volume { get; }

        public FeedbackCue(int soundId, HapticIntensity haptic = HapticIntensity.Light, float volume = 1f)
        {
            SoundId = soundId;
            Haptic = haptic;
            Volume = volume;
        }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IFeedbackService
    {
        bool IsAudioMuted { get; set; }
        bool IsHapticMuted { get; set; }
        bool TryPlay(in FeedbackCue cue, long nowMonotonicMs);
    }

    public interface IToastService
    {
        void Show(string message, float durationSeconds = 1.6f);
    }

    public readonly struct FlyingRewardSpec
    {
        public UI.Vec2 FromPos { get; }
        public UI.Vec2 ToPos { get; }
        public UI.ColorRgba32 Tint { get; }
        public int Count { get; }
        public string IconAddress { get; }
        public Action OnEachArrived { get; }
        public Action OnAllArrived { get; }

        public FlyingRewardSpec(UI.Vec2 fromPos, UI.Vec2 toPos, UI.ColorRgba32 tint, int count, string iconAddress, Action onEachArrived = null, Action onAllArrived = null)
        {
            FromPos = fromPos;
            ToPos = toPos;
            Tint = tint;
            Count = count < 1 ? 1 : (count > 20 ? 20 : count);
            IconAddress = iconAddress ?? string.Empty;
            OnEachArrived = onEachArrived;
            OnAllArrived = onAllArrived;
        }
    }

    public interface IFlyingRewardService
    {
        void PlayBurst(in FlyingRewardSpec request);
    }
}
