using System;
using System.Collections.Generic;
using HCGF.Contracts.Audio;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;

[assembly: HcgfModuleAssembly]

namespace HCGF.Feedback
{
    /// <summary>
    /// Coordinated feedback dispatcher linking 50ms-throttled audio SFX cues and haptics (Ch 14.3).
    /// </summary>
    public sealed class FeedbackService : IFeedbackService
    {
        private const long MinCooldownMs = 50;
        private readonly IHapticsService _haptics;
        private readonly IAudioService _audio;
        private readonly Dictionary<int, long> _lastAudioCueMs = new Dictionary<int, long>();
        private readonly Dictionary<int, string> _soundMap = new Dictionary<int, string>();
        private long _lastHapticMs = long.MinValue;

        public bool IsAudioMuted { get; set; }
        public bool IsHapticMuted { get; set; }
        public int PlayedCueCount { get; private set; }
        public int PlayedAudioCount { get; private set; }

        public FeedbackService(IHapticsService haptics = null, IAudioService audio = null)
        {
            _haptics = haptics;
            _audio = audio;
        }

        public void RegisterSoundAddress(int soundId, string audioAddress)
        {
            if (!string.IsNullOrWhiteSpace(audioAddress))
                _soundMap[soundId] = audioAddress.Trim();
        }

        public bool TryPlay(in FeedbackCue cue, long nowMonotonicMs)
        {
            var playedAny = false;

            if (!IsAudioMuted && _audio != null && _soundMap.TryGetValue(cue.SoundId, out var addr))
            {
                if (!_lastAudioCueMs.TryGetValue(cue.SoundId, out var lastAudio) || nowMonotonicMs - lastAudio >= MinCooldownMs)
                {
                    _lastAudioCueMs[cue.SoundId] = nowMonotonicMs;
                    _audio.PlaySfx(addr, cue.Volume <= 0f ? 1f : cue.Volume);
                    PlayedAudioCount++;
                    playedAny = true;
                }
            }
            else if (!IsAudioMuted && _audio == null && cue.SoundId != 0)
            {
                // Pure headless cue throttling when audio service isn't wired
                if (!_lastAudioCueMs.TryGetValue(cue.SoundId, out var lastAudio) || nowMonotonicMs - lastAudio >= MinCooldownMs)
                {
                    _lastAudioCueMs[cue.SoundId] = nowMonotonicMs;
                    playedAny = true;
                }
            }

            if (!IsHapticMuted && cue.Haptic != HapticIntensity.None)
            {
                if (_lastHapticMs == long.MinValue || nowMonotonicMs - _lastHapticMs >= MinCooldownMs)
                {
                    _lastHapticMs = nowMonotonicMs;
                    playedAny = true;
                    _haptics?.Play(cue.Haptic);
                }
            }

            if (playedAny) PlayedCueCount++;
            return playedAny;
        }
    }

    public readonly struct ToastItem
    {
        public string Message { get; }
        public float DurationSeconds { get; }
        public ToastItem(string message, float durationSeconds)
        {
            Message = message;
            DurationSeconds = durationSeconds;
        }
    }

    public sealed class ToastService : IToastService
    {
        private const int MaxQueued = 16;
        private readonly Queue<ToastItem> _queue = new Queue<ToastItem>(MaxQueued);
        public event Action<ToastItem> ToastShown;
        public int QueuedCount => _queue.Count;

        public void Show(string message, float durationSeconds = 1.6f)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (_queue.Count >= MaxQueued) _queue.Dequeue();
            var item = new ToastItem(message, durationSeconds <= 0.1f ? 1.6f : durationSeconds);
            _queue.Enqueue(item);
            ToastShown?.Invoke(item);
        }

        public bool TryDequeue(out ToastItem item)
        {
            if (_queue.Count == 0) { item = default; return false; }
            item = _queue.Dequeue();
            return true;
        }
    }

    public sealed class FlyingRewardService : IFlyingRewardService
    {
        public event Action<FlyingRewardSpec> BurstRequested;
        public int TotalBurstsPlayed { get; private set; }

        public static Vec2 EvaluateQuadraticBezier(Vec2 p0, Vec2 control, Vec2 p2, float t)
        {
            var clamped = t < 0f ? 0f : (t > 1f ? 1f : t);
            var u = 1f - clamped;
            var x = u * u * p0.X + 2f * u * clamped * control.X + clamped * clamped * p2.X;
            var y = u * u * p0.Y + 2f * u * clamped * control.Y + clamped * clamped * p2.Y;
            return new Vec2(x, y);
        }

        public void PlayBurst(in FlyingRewardSpec request)
        {
            if (request.Count <= 0) return;
            TotalBurstsPlayed++;
            if (BurstRequested != null)
            {
                BurstRequested.Invoke(request);
                return;
            }
            for (var i = 0; i < request.Count; i++)
                request.OnEachArrived?.Invoke();
            request.OnAllArrived?.Invoke();
        }
    }

    [HcgfModule(Id = "hcgf.feedback", DisplayName = "HCGF Casual UI Feedback", Order = 65, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfProvidesCapability(typeof(IFeedbackService))]
    [HcgfProvidesCapability(typeof(IToastService))]
    [HcgfProvidesCapability(typeof(IFlyingRewardService))]
    internal sealed class FeedbackModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<IFeedbackService>(r =>
            {
                r.TryResolve<IHapticsService>(out var haptics);
                r.TryResolve<IAudioService>(out var audio);
                return new FeedbackService(haptics, audio);
            });
            registrar.RegisterSingletonAsSelfAnd<ToastService, IToastService>();
            registrar.RegisterSingletonAsSelfAnd<FlyingRewardService, IFlyingRewardService>();
        }
    }
}
