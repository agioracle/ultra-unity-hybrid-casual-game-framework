using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Audio;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Audio
{
    /// <summary>
    /// Audio preferences persisted in SaveBucket.Prefs (zero PlayerPrefs coupling).
    /// </summary>
    public sealed class AudioPrefsModel : ISaveableModel
    {
        public const string Key = "hcgf.audio.prefs";
        public bool MusicEnabled { get; private set; } = true;
        public bool SfxEnabled { get; private set; } = true;

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.Prefs;

        public void SetPreferences(ISaveBatch prefsBatch, bool musicEnabled, bool sfxEnabled)
        {
            if (prefsBatch == null) throw new ArgumentNullException(nameof(prefsBatch));
            if (prefsBatch.Bucket != SaveBucket.Prefs)
                throw new InvalidOperationException("AudioPrefsModel must mutate in SaveBucket.Prefs.");
            MusicEnabled = musicEnabled;
            SfxEnabled = sfxEnabled;
            prefsBatch.MarkDirty(this);
        }

        public void SetVolatile(bool musicEnabled, bool sfxEnabled)
        {
            MusicEnabled = musicEnabled;
            SfxEnabled = sfxEnabled;
        }

        public void ResetToDefault()
        {
            MusicEnabled = true;
            SfxEnabled = true;
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteBool(writer, MusicEnabled);
            SaveBinaryIO.WriteBool(writer, SfxEnabled);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadBool(payload, ref off, out var m)) MusicEnabled = m;
            if (SaveBinaryIO.TryReadBool(payload, ref off, out var s)) SfxEnabled = s;
        }
    }

    /// <summary>
    /// Dual-flag AppPause + AudioInterrupt guard preventing false BGM resume when an ad ends
    /// while the app is still backgrounded (or vice versa).
    /// </summary>
    public sealed class AudioInterruptionGuard
    {
        public bool IsAppPaused { get; private set; }
        public bool IsAudioInterrupted { get; private set; }
        public bool ShouldSuspendPlayback => IsAppPaused || IsAudioInterrupted;

        public bool SetAppPaused(bool paused)
        {
            IsAppPaused = paused;
            return ShouldSuspendPlayback;
        }

        public bool SetAudioInterrupted(bool interrupted)
        {
            IsAudioInterrupted = interrupted;
            return ShouldSuspendPlayback;
        }
    }

    public sealed class AudioService : IAudioService, IMemoryPressureResponder, IDisposable
    {
        private const long SfxThrottleMs = 50;
        private readonly AudioPrefsModel _prefs;
        private readonly ISaveService _save;
        private readonly IClock _clock;
        private readonly IAssetService _assets;
        private readonly AudioInterruptionGuard _guard = new AudioInterruptionGuard();
        private readonly Dictionary<string, long> _lastSfxMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, IDisposable> _sfxLeases = new Dictionary<string, IDisposable>(StringComparer.Ordinal);
        private readonly IDisposable _pauseSub;
        private readonly IDisposable _interruptSub;
        private string _activeMusicAddress;
        private bool _musicPlaying;

        public int Order => 40;
        public string ActiveMusicAddress => _activeMusicAddress;
        public bool IsSuspended => _guard.ShouldSuspendPlayback;
        public int CachedSfxCount => _sfxLeases.Count;
        public bool IsMusicActive => _musicPlaying && MusicEnabled && !_guard.ShouldSuspendPlayback;

        public bool MusicEnabled
        {
            get => _prefs.MusicEnabled;
            set
            {
                if (_prefs.MusicEnabled == value) return;
                PersistPrefs(value, _prefs.SfxEnabled);
            }
        }

        public bool SfxEnabled
        {
            get => _prefs.SfxEnabled;
            set
            {
                if (_prefs.SfxEnabled == value) return;
                PersistPrefs(_prefs.MusicEnabled, value);
            }
        }

        public AudioService(
            AudioPrefsModel prefs,
            ISaveService save = null,
            IClock clock = null,
            IAssetService assets = null,
            IEventBus eventBus = null)
        {
            _prefs = prefs ?? new AudioPrefsModel();
            _save = save;
            _clock = clock;
            _assets = assets;
            _pauseSub = eventBus?.Subscribe<AppPauseEvent>(e => _guard.SetAppPaused(e.IsPaused));
            _interruptSub = eventBus?.Subscribe<AudioInterruptEvent>(e => _guard.SetAudioInterrupted(e.IsInterrupted));
        }

        public UniTask PlayMusicAsync(string address, float fadeSeconds = 0.4f, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(address)) return UniTask.CompletedTask;
            _activeMusicAddress = address;
            _musicPlaying = true;
            return UniTask.CompletedTask;
        }

        public void StopMusic(float fadeSeconds = 0.25f)
        {
            _musicPlaying = false;
            _activeMusicAddress = null;
        }

        public async UniTask PreloadSfxAsync(string address, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(address) || _sfxLeases.ContainsKey(address) || _assets == null) return;
            if (!_assets.ContainsAddress(address)) return;
            var lease = await _assets.LoadAsync<object>(address, ct);
            _sfxLeases[address] = lease;
        }

        public void PlaySfx(string address, float volume = 1f, float pitch = 1f)
        {
            if (!SfxEnabled || _guard.ShouldSuspendPlayback || string.IsNullOrWhiteSpace(address)) return;
            var now = _clock?.MonotonicMilliseconds ?? 0L;
            if (_lastSfxMs.TryGetValue(address, out var prev) && now - prev < SfxThrottleMs)
                return;
            _lastSfxMs[address] = now;
        }

        public void ReleaseSfxCache()
        {
            foreach (var kv in _sfxLeases)
                kv.Value?.Dispose();
            _sfxLeases.Clear();
            _lastSfxMs.Clear();
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct)
        {
            ReleaseSfxCache();
            return UniTask.CompletedTask;
        }

        public void Dispose()
        {
            _pauseSub?.Dispose();
            _interruptSub?.Dispose();
            ReleaseSfxCache();
            StopMusic(0f);
        }

        private void PersistPrefs(bool music, bool sfx)
        {
            if (_save != null && _save.IsLoaded)
            {
                using (var batch = _save.BeginBatch(SaveBucket.Prefs))
                {
                    _prefs.SetPreferences(batch, music, sfx);
                    _save.Commit(batch);
                }
            }
            else
            {
                _prefs.SetVolatile(music, sfx);
            }
        }
    }

    [HcgfModule(Id = "hcgf.audio", DisplayName = "HCGF Audio Service", Order = 60, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfModuleSave(AudioPrefsModel.Key, 1)]
    [HcgfProvidesCapability(typeof(IAudioService))]
    internal sealed class AudioModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<AudioPrefsModel, ISaveableModel>();
            registrar.RegisterFactory<IAudioService>(r =>
            {
                var prefs = r.Resolve<AudioPrefsModel>();
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<IClock>(out var clock);
                r.TryResolve<IAssetService>(out var assets);
                r.TryResolve<IEventBus>(out var bus);
                return new AudioService(prefs, save, clock, assets, bus);
            });
        }
    }
}
