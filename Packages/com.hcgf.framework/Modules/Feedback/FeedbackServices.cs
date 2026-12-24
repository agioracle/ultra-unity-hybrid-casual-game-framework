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
        private readonly Dictionary<int, long> _lastCueMs = new Dictionary<int, long>();
        private readonly Dictionary<int, string> _soundMap = new Dictionary<int, string>();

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
            if (_lastCueMs.TryGetValue(cue.SoundId, out var last) && nowMonotonicMs - last < MinCooldownMs)
                return false;
            _lastCueMs[cue.SoundId] = nowMonotonicMs;
            PlayedCueCount++;

            if (!IsAudioMuted && _audio != null && _soundMap.TryGetValue(cue.SoundId, out var addr))
            {
                _audio.PlaySfx(addr, cue.Volume <= 0f ? 1f : cue.Volume);
                PlayedAudioCount++;
            }

            if (!IsHapticMuted && cue.Haptic != HapticIntensity.None)
                _haptics?.Play(cue.Haptic);
            return true;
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

    /// <summary>Smooth eased numeric roller for coins/score counters (Ch 14.3).</summary>
    public sealed class NumberRollController
    {
        public long StartValue { get; private set; }
        public long TargetValue { get; private set; }
        public long CurrentValue { get; private set; }
        public float DurationSeconds { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public bool IsRolling => ElapsedSeconds < DurationSeconds && CurrentValue != TargetValue;

        public void RollTo(long target, float durationSeconds = 0.45f)
        {
            StartValue = CurrentValue;
            TargetValue = target;
            DurationSeconds = durationSeconds <= 0f ? 0f : durationSeconds;
            ElapsedSeconds = 0f;
            if (DurationSeconds <= 0f) CurrentValue = target;
        }

        public long Tick(float deltaSeconds)
        {
            if (DurationSeconds <= 0f || CurrentValue == TargetValue)
            {
                CurrentValue = TargetValue;
                return CurrentValue;
            }
            ElapsedSeconds = Math.Min(DurationSeconds, ElapsedSeconds + Math.Max(0f, deltaSeconds));
            var t = ElapsedSeconds / DurationSeconds;
            var eased = 1f - (1f - t) * (1f - t); // ease-out quad
            CurrentValue = StartValue + (long)Math.Round((TargetValue - StartValue) * eased);
            return CurrentValue;
        }
    }

    /// <summary>Combo streak escalation tracker with decaying time window (Ch 14.3).</summary>
    public sealed class ComboFeedbackTracker
    {
        private readonly long _windowMs;
        private long _lastHitMs = long.MinValue;

        public int CurrentCombo { get; private set; }
        public int BestCombo { get; private set; }

        public ComboFeedbackTracker(long windowMs = 2000L) => _windowMs = Math.Max(100L, windowMs);

        public int RecordHit(long nowMonotonicMs)
        {
            if (_lastHitMs != long.MinValue && nowMonotonicMs - _lastHitMs <= _windowMs)
                CurrentCombo++;
            else
                CurrentCombo = 1;
            _lastHitMs = nowMonotonicMs;
            if (CurrentCombo > BestCombo) BestCombo = CurrentCombo;
            return CurrentCombo;
        }

        public void Reset() { CurrentCombo = 0; _lastHitMs = long.MinValue; }
    }

    public readonly struct FloatingTextSpec
    {
        public string Text { get; }
        public Vec2 ScreenPos { get; }
        public ColorRgba32 Color { get; }
        public float DurationSeconds { get; }

        public FloatingTextSpec(string text, Vec2 screenPos, ColorRgba32 color, float durationSeconds = 0.8f)
        {
            Text = text ?? string.Empty;
            ScreenPos = screenPos;
            Color = color;
            DurationSeconds = durationSeconds <= 0.1f ? 0.8f : durationSeconds;
        }
    }

    /// <summary>Queue-backed floating text spawner for damage/reward popups (Ch 14.3).</summary>
    public sealed class FloatingTextService
    {
        private readonly Queue<FloatingTextSpec> _queue = new Queue<FloatingTextSpec>(16);
        public event Action<FloatingTextSpec> Spawned;
        public int PendingCount => _queue.Count;

        public void Spawn(in FloatingTextSpec spec)
        {
            if (string.IsNullOrWhiteSpace(spec.Text)) return;
            if (_queue.Count >= 32) _queue.Dequeue();
            _queue.Enqueue(spec);
            Spawned?.Invoke(spec);
        }

        public bool TryDequeue(out FloatingTextSpec spec)
        {
            if (_queue.Count == 0) { spec = default; return false; }
            spec = _queue.Dequeue();
            return true;
        }
    }

    /// <summary>Stepped spotlight/guide mask state controller (Ch 14.3).</summary>
    public sealed class TutorialMaskController
    {
        public bool IsActive { get; private set; }
        public string TargetKey { get; private set; }
        public string HintText { get; private set; }
        public event Action<bool, string, string> MaskChanged;

        public void Focus(string targetKey, string hintText = null)
        {
            IsActive = true;
            TargetKey = targetKey ?? string.Empty;
            HintText = hintText ?? string.Empty;
            MaskChanged?.Invoke(true, TargetKey, HintText);
        }

        public void Clear()
        {
            if (!IsActive) return;
            IsActive = false;
            TargetKey = string.Empty;
            HintText = string.Empty;
            MaskChanged?.Invoke(false, string.Empty, string.Empty);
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
            registrar.RegisterSingleton<FloatingTextService>();
            registrar.RegisterSingleton<TutorialMaskController>();
        }
    }
}
