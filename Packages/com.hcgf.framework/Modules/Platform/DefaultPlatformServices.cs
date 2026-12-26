using System;
using System.Buffers;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace HCGF.Platform
{
    [HCGF.Contracts.Modules.Preserve]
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

    [HCGF.Contracts.Modules.Preserve]
    public sealed class DefaultHapticsDriver : IHapticsDriver
    {
        public void Trigger(HapticIntensity intensity)
        {
            if (intensity == HapticIntensity.None) return;
#if UNITY_5_3_OR_NEWER && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (intensity >= HapticIntensity.Heavy)
                UnityEngine.Handheld.Vibrate();
#endif
        }
    }

    /// <summary>
    /// Haptics preferences persisted in SaveBucket.Prefs (zero PlayerPrefs coupling).
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class HapticsPrefsModel : ISaveableModel
    {
        public const string Key = "hcgf.haptics.prefs";
        public bool Enabled { get; private set; } = true;
        public HapticStrength Strength { get; private set; } = HapticStrength.Normal;

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.Prefs;

        public void SetPreferences(ISaveBatch prefsBatch, bool enabled, HapticStrength strength)
        {
            if (prefsBatch == null) throw new ArgumentNullException(nameof(prefsBatch));
            if (prefsBatch.Bucket != SaveBucket.Prefs)
                throw new InvalidOperationException("HapticsPrefsModel must mutate in SaveBucket.Prefs.");
            Enabled = enabled;
            Strength = SanitizeStrength(strength);
            prefsBatch.MarkDirty(this);
        }

        public void SetVolatile(bool enabled, HapticStrength strength)
        {
            Enabled = enabled;
            Strength = SanitizeStrength(strength);
        }

        public void ResetToDefault()
        {
            Enabled = true;
            Strength = HapticStrength.Normal;
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteBool(writer, Enabled);
            SaveBinaryIO.WriteByte(writer, (byte)Strength);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadBool(payload, ref off, out var enabled)) Enabled = enabled;
            if (SaveBinaryIO.TryReadByte(payload, ref off, out var strength)) Strength = SanitizeStrength((HapticStrength)strength);
        }

        private static HapticStrength SanitizeStrength(HapticStrength s)
            => s <= HapticStrength.Strong ? s : HapticStrength.Normal;
    }

    /// <summary>
    /// Unified haptics service providing persisted Enabled/Strength preferences, 50ms throttling,
    /// strength intensity mapping, and delegation to the active platform IHapticsDriver.
    /// </summary>
    public sealed class HapticsService : IHapticsService, IHapticsDiagnostics
    {
        private const long MinCooldownMs = 50;
        private readonly HapticsPrefsModel _prefs;
        private readonly IHapticsDriver _driver;
        private readonly ISaveService _save;
        private readonly IClock _clock;
        private long _lastPlayMs = long.MinValue;

        public int PlayedCount { get; private set; }

        public bool Enabled
        {
            get => _prefs.Enabled;
            set
            {
                if (_prefs.Enabled == value) return;
                PersistPrefs(value, _prefs.Strength);
            }
        }

        public HapticStrength Strength
        {
            get => _prefs.Strength;
            set
            {
                if (_prefs.Strength == value) return;
                PersistPrefs(_prefs.Enabled, value);
            }
        }

        public HapticsService(
            HapticsPrefsModel prefs = null,
            IHapticsDriver driver = null,
            ISaveService save = null,
            IClock clock = null)
        {
            _prefs = prefs ?? new HapticsPrefsModel();
            _driver = driver;
            _save = save;
            _clock = clock;
        }

        public void Play(HapticIntensity intensity)
        {
            if (!Enabled || intensity == HapticIntensity.None) return;
            if (_clock != null)
            {
                var now = _clock.MonotonicMilliseconds;
                if (_lastPlayMs != long.MinValue && now - _lastPlayMs < MinCooldownMs)
                    return;
                _lastPlayMs = now;
            }
            var mapped = MapIntensity(intensity, Strength);
            PlayedCount++;
            _driver?.Trigger(mapped);
        }

        public static HapticIntensity MapIntensity(HapticIntensity intensity, HapticStrength strength)
        {
            if (intensity == HapticIntensity.None || strength == HapticStrength.Normal)
                return intensity;

            if (strength == HapticStrength.Weak)
            {
                switch (intensity)
                {
                    case HapticIntensity.Heavy: return HapticIntensity.Medium;
                    case HapticIntensity.Medium: return HapticIntensity.Light;
                    case HapticIntensity.Failure: return HapticIntensity.Warning;
                    case HapticIntensity.Warning: return HapticIntensity.Success;
                    case HapticIntensity.Success: return HapticIntensity.Light;
                    default: return intensity;
                }
            }

            // Strong
            switch (intensity)
            {
                case HapticIntensity.Light: return HapticIntensity.Medium;
                case HapticIntensity.Medium: return HapticIntensity.Heavy;
                case HapticIntensity.Success: return HapticIntensity.Medium;
                case HapticIntensity.Warning: return HapticIntensity.Heavy;
                default: return intensity;
            }
        }

        private void PersistPrefs(bool enabled, HapticStrength strength)
        {
            if (_save != null && _save.IsLoaded)
            {
                using (var batch = _save.BeginBatch(SaveBucket.Prefs))
                {
                    _prefs.SetPreferences(batch, enabled, strength);
                    _save.Commit(batch);
                }
            }
            else
            {
                _prefs.SetVolatile(enabled, strength);
            }
        }
    }

    [HCGF.Contracts.Modules.Preserve]
    public sealed class NullGameRecorderService : IGameRecorderService
    {
        public bool IsSupported => false;
        public bool IsRecording => false;
        public void StartRecording() { }
        public void StopRecording() { }
        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported));
    }

    [HCGF.Contracts.Modules.Preserve]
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

    [HcgfProvider(Contract = typeof(IHapticsDriver), Id = "hcgf.haptics.driver.default", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class DefaultHapticsDriverProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DefaultHapticsDriver, IHapticsDriver>();
    }

    [HcgfModule(Id = "hcgf.haptics", DisplayName = "HCGF Haptics Service", Order = 62, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfModuleSave(HapticsPrefsModel.Key, 1)]
    [HcgfProvidesCapability(typeof(IHapticsService))]
    internal sealed class HapticsModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<HapticsPrefsModel, ISaveableModel>();
            registrar.RegisterFactory<IHapticsService>(r =>
            {
                var prefs = r.Resolve<HapticsPrefsModel>();
                r.TryResolve<IHapticsDriver>(out var driver);
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<IClock>(out var clock);
                return new HapticsService(prefs, driver, save, clock);
            });
        }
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
