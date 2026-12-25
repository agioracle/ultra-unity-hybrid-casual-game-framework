using System;
using HCGF.Contracts.Modules;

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
