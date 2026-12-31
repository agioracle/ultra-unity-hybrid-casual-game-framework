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
    [HCGF.Contracts.Modules.Preserve]
    public sealed class AudioPrefsModel : ISaveableModel
    {
        public const string Key = "hcgf.audio.prefs";
        public bool MusicEnabled { get; private set; } = true;
        public bool SfxEnabled { get; private set; } = true;
        public float MusicVolume { get; private set; } = 1f;
        public float SfxVolume { get; private set; } = 1f;

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.Prefs;

        public void SetPreferences(ISaveBatch prefsBatch, bool musicEnabled, bool sfxEnabled)
            => SetPreferences(prefsBatch, musicEnabled, sfxEnabled, MusicVolume, SfxVolume);

        public void SetPreferences(ISaveBatch prefsBatch, bool musicEnabled, bool sfxEnabled, float musicVolume, float sfxVolume)
        {
            if (prefsBatch == null) throw new ArgumentNullException(nameof(prefsBatch));
            if (prefsBatch.Bucket != SaveBucket.Prefs)
                throw new InvalidOperationException("AudioPrefsModel must mutate in SaveBucket.Prefs.");
            MusicEnabled = musicEnabled;
            SfxEnabled = sfxEnabled;
            MusicVolume = Clamp01(musicVolume);
            SfxVolume = Clamp01(sfxVolume);
            prefsBatch.MarkDirty(this);
        }

        public void SetVolatile(bool musicEnabled, bool sfxEnabled)
            => SetVolatile(musicEnabled, sfxEnabled, MusicVolume, SfxVolume);

        public void SetVolatile(bool musicEnabled, bool sfxEnabled, float musicVolume, float sfxVolume)
        {
            MusicEnabled = musicEnabled;
            SfxEnabled = sfxEnabled;
            MusicVolume = Clamp01(musicVolume);
            SfxVolume = Clamp01(sfxVolume);
        }

        public void ResetToDefault()
        {
            MusicEnabled = true;
            SfxEnabled = true;
            MusicVolume = 1f;
            SfxVolume = 1f;
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteBool(writer, MusicEnabled);
            SaveBinaryIO.WriteBool(writer, SfxEnabled);
            SaveBinaryIO.WriteSingle(writer, MusicVolume);
            SaveBinaryIO.WriteSingle(writer, SfxVolume);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadBool(payload, ref off, out var m)) MusicEnabled = m;
            if (SaveBinaryIO.TryReadBool(payload, ref off, out var s)) SfxEnabled = s;
            if (SaveBinaryIO.TryReadSingle(payload, ref off, out var mv)) MusicVolume = Clamp01(mv);
            if (SaveBinaryIO.TryReadSingle(payload, ref off, out var sv)) SfxVolume = Clamp01(sv);
        }

        private static float Clamp01(float v) => float.IsNaN(v) ? 1f : (v < 0f ? 0f : (v > 1f ? 1f : v));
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

    /// <summary>
    /// Configurable audio runtime policy (SFX pool capacity, per-address throttle window, and lazy first-play behavior).
    /// </summary>
    [Serializable]
    public sealed class AudioRuntimeSettings
    {
        public int MaxSfxPoolSize { get; set; } = 8;
        public long SfxThrottleMs { get; set; } = 50;
        /// <summary>When true, calling PlaySfx on an uncached clip preloads it and plays immediately upon completion.</summary>
        public bool PlayAfterLazyLoad { get; set; } = true;
    }

    public sealed class AudioService : IAudio, IMemoryPressureResponder, IDisposable
    {
        private readonly AudioRuntimeSettings _settings;
        private readonly AudioPrefsModel _prefs;
        private readonly ISaveService _save;
        private readonly IClock _clock;
        private readonly IAssets _assets;
        private readonly AudioInterruptionGuard _guard = new AudioInterruptionGuard();
        private readonly Dictionary<string, long> _lastSfxMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, IDisposable> _sfxLeases = new Dictionary<string, IDisposable>(StringComparer.Ordinal);
        private readonly HashSet<string> _preloadingSfx = new HashSet<string>(StringComparer.Ordinal);
        private readonly IDisposable _pauseSub;
        private readonly IDisposable _interruptSub;
        private string _activeMusicAddress;
        private bool _musicPlaying;
        private int _bgmTransitionGeneration;
        private int _sfxCacheGeneration;
        private bool _disposed;
#if UNITY_5_3_OR_NEWER
        private UnityEngine.GameObject _unityAudioHost;
        private UnityEngine.AudioSource _unityBgmSource;
        private UnityEngine.AudioSource _unityBgmFadeOutSource;
        private bool _bgmHasStartedPlayback;
        private IDisposable _unityBgmLease;
        private IDisposable _unityBgmFadeOutLease;
        private CancellationTokenSource _bgmFadeCts;
        private readonly List<UnityEngine.AudioSource> _unitySfxSources = new List<UnityEngine.AudioSource>(8);
        private readonly Dictionary<string, UnityEngine.AudioClip> _unitySfxClips = new Dictionary<string, UnityEngine.AudioClip>(StringComparer.Ordinal);
        private int _sfxCursor;

        public bool HasUnityAudioHost => _unityAudioHost != null;
        public int UnitySfxPoolCount => _unitySfxSources.Count;
        public bool IsUnityBgmMuted => _unityBgmSource != null && _unityBgmSource.mute;
#endif

        // Release idle clips before LocalAssetService (20) and YooAssetService (25).
        public int Order => 10;
        public AudioRuntimeSettings Settings => _settings;
        public string ActiveMusicAddress => _activeMusicAddress;
        public bool IsSuspended => _guard.ShouldSuspendPlayback;
        public int CachedSfxCount => _sfxLeases.Count;
        public int SfxPlayedCount { get; private set; }
        public bool IsMusicActive => _musicPlaying && MusicEnabled && !_guard.ShouldSuspendPlayback;

        public bool MusicEnabled
        {
            get => _prefs.MusicEnabled;
            set
            {
                if (_prefs.MusicEnabled == value) return;
                PersistPrefs(value, _prefs.SfxEnabled, _prefs.MusicVolume, _prefs.SfxVolume);
            }
        }

        public bool SfxEnabled
        {
            get => _prefs.SfxEnabled;
            set
            {
                if (_prefs.SfxEnabled == value) return;
                PersistPrefs(_prefs.MusicEnabled, value, _prefs.MusicVolume, _prefs.SfxVolume);
            }
        }

        public float MusicVolume
        {
            get => _prefs.MusicVolume;
            set
            {
                var clamped = float.IsNaN(value) ? 1f : (value < 0f ? 0f : (value > 1f ? 1f : value));
                if (Math.Abs(_prefs.MusicVolume - clamped) < 0.0001f) return;
                PersistPrefs(_prefs.MusicEnabled, _prefs.SfxEnabled, clamped, _prefs.SfxVolume);
            }
        }

        public float SfxVolume
        {
            get => _prefs.SfxVolume;
            set
            {
                var clamped = float.IsNaN(value) ? 1f : (value < 0f ? 0f : (value > 1f ? 1f : value));
                if (Math.Abs(_prefs.SfxVolume - clamped) < 0.0001f) return;
                PersistPrefs(_prefs.MusicEnabled, _prefs.SfxEnabled, _prefs.MusicVolume, clamped);
            }
        }

        public AudioService(
            AudioPrefsModel prefs,
            ISaveService save = null,
            IClock clock = null,
            IAssets assets = null,
            IEventBus eventBus = null,
            AudioRuntimeSettings settings = null)
        {
            _prefs = prefs ?? new AudioPrefsModel();
            _save = save;
            _clock = clock;
            _assets = assets;
            _settings = settings ?? new AudioRuntimeSettings();
            _pauseSub = eventBus?.Subscribe<AppPauseEvent>(e =>
            {
                _guard.SetAppPaused(e.IsPaused);
                SyncUnityBgmPlaybackState();
            });
            _interruptSub = eventBus?.Subscribe<AudioInterruptEvent>(e =>
            {
                _guard.SetAudioInterrupted(e.IsInterrupted);
                SyncUnityBgmPlaybackState();
            });
        }

        public async UniTask PlayMusicAsync(string address, float fadeSeconds = 0.4f, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(address)) return;
            var gen = ++_bgmTransitionGeneration;
            _activeMusicAddress = address;
            _musicPlaying = true;
#if UNITY_5_3_OR_NEWER
            EnsureUnityAudioHost();
            CancelBgmFade();
            if (_assets != null && _assets.ContainsAddress(address))
            {
                var lease = await _assets.LoadAsync<UnityEngine.AudioClip>(address, ct);
                if (gen != _bgmTransitionGeneration || !_musicPlaying)
                {
                    lease.Dispose();
                    return;
                }
                // Cancel any fade that started while loading
                CancelBgmFade();

                // Swap active/fade-out BGM sources & hold outgoing lease until fade-out finishes
                var prevSource = _unityBgmSource;
                _unityBgmSource = _unityBgmFadeOutSource;
                _unityBgmFadeOutSource = prevSource;

                _unityBgmFadeOutLease?.Dispose();
                _unityBgmFadeOutLease = _unityBgmLease;
                _unityBgmLease = lease;
                _unityBgmSource.clip = lease.Asset;
                _bgmHasStartedPlayback = false;
                if (IsMusicActive && _unityBgmSource.clip != null)
                {
                    _unityBgmSource.volume = fadeSeconds > 0.01f && UnityEngine.Application.isPlaying ? 0f : MusicVolume;
                    _unityBgmSource.Play();
                    _bgmHasStartedPlayback = true;
                }
                if (fadeSeconds > 0.01f && UnityEngine.Application.isPlaying)
                {
                    var fadeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    _bgmFadeCts = fadeCts;
                    try
                    {
                        await CrossfadeBgmAsync(_unityBgmFadeOutSource, _unityBgmSource, fadeSeconds, fadeCts.Token);
                    }
                    finally
                    {
                        if (ReferenceEquals(_bgmFadeCts, fadeCts))
                            _bgmFadeCts = null;
                        fadeCts.Dispose();
                    }
                }
                else
                {
                    if (_unityBgmFadeOutSource != null) { _unityBgmFadeOutSource.Stop(); _unityBgmFadeOutSource.clip = null; _unityBgmFadeOutSource.volume = 0f; }
                    _unityBgmSource.volume = MusicVolume;
                }
                if (gen == _bgmTransitionGeneration)
                {
                    _unityBgmFadeOutLease?.Dispose();
                    _unityBgmFadeOutLease = null;
                }
            }
            if (gen == _bgmTransitionGeneration)
                SyncUnityBgmPlaybackState();
#else
            await UniTask.CompletedTask;
#endif
        }

        public void StopMusic(float fadeSeconds = 0.25f)
        {
            _bgmTransitionGeneration++;
            _musicPlaying = false;
            _activeMusicAddress = null;
#if UNITY_5_3_OR_NEWER
            CancelBgmFade();
            _bgmHasStartedPlayback = false;
            if (_unityBgmFadeOutSource != null) { _unityBgmFadeOutSource.Stop(); _unityBgmFadeOutSource.clip = null; }
            _unityBgmFadeOutLease?.Dispose();
            _unityBgmFadeOutLease = null;

            if (_unityBgmSource != null)
            {
                if (fadeSeconds > 0.01f && UnityEngine.Application.isPlaying && _unityBgmSource.isPlaying)
                {
                    var fadeCts = new CancellationTokenSource();
                    _bgmFadeCts = fadeCts;
                    var leaseToRelease = _unityBgmLease;
                    _unityBgmLease = null;
                    FadeOutAndStopAsync(_unityBgmSource, fadeSeconds, leaseToRelease, fadeCts).Forget();
                }
                else
                {
                    _unityBgmSource.Stop();
                    _unityBgmSource.clip = null;
                    _unityBgmLease?.Dispose();
                    _unityBgmLease = null;
                }
            }
            else
            {
                _unityBgmLease?.Dispose();
                _unityBgmLease = null;
            }
#endif
        }

        public async UniTask PreloadSfxAsync(string address, CancellationToken ct = default)
        {
            if (_disposed || string.IsNullOrWhiteSpace(address) || _sfxLeases.ContainsKey(address) || _assets == null) return;
            if (!_assets.ContainsAddress(address) || !_preloadingSfx.Add(address)) return;
            var cacheGen = _sfxCacheGeneration;
            try
            {
#if UNITY_5_3_OR_NEWER
                var lease = await _assets.LoadAsync<UnityEngine.AudioClip>(address, ct);
                if (_disposed || cacheGen != _sfxCacheGeneration)
                {
                    lease.Dispose();
                    return;
                }
                _sfxLeases[address] = lease;
                if (lease.Asset != null)
                    _unitySfxClips[address] = lease.Asset;
#else
                var lease = await _assets.LoadAsync<object>(address, ct);
                if (_disposed || cacheGen != _sfxCacheGeneration)
                {
                    lease.Dispose();
                    return;
                }
                _sfxLeases[address] = lease;
#endif
            }
            finally
            {
                _preloadingSfx.Remove(address);
            }
        }

        public void PlaySfx(string address, float volume = 1f, float pitch = 1f)
        {
            if (_disposed || !SfxEnabled || _guard.ShouldSuspendPlayback || string.IsNullOrWhiteSpace(address)) return;
            var throttleMs = Math.Max(0L, _settings.SfxThrottleMs);
            if (_clock != null && throttleMs > 0L)
            {
                var now = _clock.MonotonicMilliseconds;
                if (_lastSfxMs.TryGetValue(address, out var prev) && now - prev < throttleMs)
                    return;
                _lastSfxMs[address] = now;
            }
            var safePitch = pitch <= 0.05f ? 1f : pitch;
#if UNITY_5_3_OR_NEWER
            EnsureUnityAudioHost();
            if (_unitySfxClips.TryGetValue(address, out var clip) && clip != null)
            {
                PlayClipOnPooledSource(clip, volume, safePitch);
            }
            else if (_assets != null && _assets.ContainsAddress(address))
            {
                if (_settings.PlayAfterLazyLoad)
                    LoadAndPlaySfxAsync(address, volume, safePitch).Forget();
                else
                    PreloadSfxAsync(address).Forget();
            }
#else
            if (_sfxLeases.ContainsKey(address))
            {
                SfxPlayedCount++;
            }
            else if (_assets != null && _assets.ContainsAddress(address))
            {
                if (_settings.PlayAfterLazyLoad)
                    LoadAndPlaySfxAsync(address, volume, safePitch).Forget();
                else
                    PreloadSfxAsync(address).Forget();
            }
#endif
        }

        private async UniTaskVoid LoadAndPlaySfxAsync(string address, float volume, float safePitch)
        {
            var cacheGen = _sfxCacheGeneration;
            try
            {
                await PreloadSfxAsync(address);
            }
            catch (OperationCanceledException) { return; }
            catch { return; }

            if (_disposed || cacheGen != _sfxCacheGeneration || !SfxEnabled || _guard.ShouldSuspendPlayback)
                return;

#if UNITY_5_3_OR_NEWER
            if (_unitySfxClips.TryGetValue(address, out var clip) && clip != null)
                PlayClipOnPooledSource(clip, volume, safePitch);
#else
            if (_sfxLeases.ContainsKey(address))
                SfxPlayedCount++;
#endif
        }

        public void ReleaseSfxCache()
        {
            _sfxCacheGeneration++;
            foreach (var kv in _sfxLeases)
                kv.Value?.Dispose();
            _sfxLeases.Clear();
            _lastSfxMs.Clear();
#if UNITY_5_3_OR_NEWER
            _unitySfxClips.Clear();
#endif
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return UniTask.CompletedTask;
#if UNITY_5_3_OR_NEWER
            // PlayOneShot can overlap on a source. Retain all SFX leases during playback or suspension.
            if (IsSuspended || UnityEngine.AudioListener.pause) return UniTask.CompletedTask;
            foreach (var source in _unitySfxSources)
                if (source != null && source.isPlaying) return UniTask.CompletedTask;
#endif
            ReleaseSfxCache();
            return UniTask.CompletedTask;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _pauseSub?.Dispose();
            _interruptSub?.Dispose();
            ReleaseSfxCache();
            StopMusic(0f);
#if UNITY_5_3_OR_NEWER
            CancelBgmFade();
            if (_unityAudioHost != null)
            {
                if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(_unityAudioHost);
                else UnityEngine.Object.DestroyImmediate(_unityAudioHost);
                _unityAudioHost = null;
                _unityBgmSource = null;
                _unityBgmFadeOutSource = null;
                _unitySfxSources.Clear();
            }
#endif
        }

        private void SyncUnityBgmPlaybackState()
        {
#if UNITY_5_3_OR_NEWER
            var suspended = _guard.ShouldSuspendPlayback;
            if (_unityBgmSource != null)
            {
                _unityBgmSource.mute = !MusicEnabled || suspended;
                if (_bgmFadeCts == null)
                    _unityBgmSource.volume = MusicVolume;
                if (IsMusicActive)
                {
                    if (_unityBgmSource.clip != null && !_unityBgmSource.isPlaying)
                    {
                        if (!_bgmHasStartedPlayback)
                        {
                            _unityBgmSource.Play();
                            _bgmHasStartedPlayback = true;
                        }
                        else
                        {
                            _unityBgmSource.UnPause();
                        }
                    }
                }
                else if (_unityBgmSource.isPlaying)
                {
                    _unityBgmSource.Pause();
                }
            }
            if (_unityBgmFadeOutSource != null)
            {
                _unityBgmFadeOutSource.mute = !MusicEnabled || suspended;
                if (suspended && _unityBgmFadeOutSource.isPlaying) _unityBgmFadeOutSource.Pause();
            }
            for (var i = 0; i < _unitySfxSources.Count; i++)
            {
                var sfx = _unitySfxSources[i];
                if (sfx == null) continue;
                sfx.mute = !SfxEnabled || suspended;
                if (suspended && sfx.isPlaying) sfx.Pause();
                else if (!suspended && SfxEnabled) sfx.UnPause();
            }
#endif
        }

#if UNITY_5_3_OR_NEWER
        private void CancelBgmFade()
        {
            if (_bgmFadeCts == null) return;
            _bgmFadeCts.Cancel();
            _bgmFadeCts.Dispose();
            _bgmFadeCts = null;
        }

        private void EnsureUnityAudioHost()
        {
            if (_unityAudioHost != null) return;
            _unityAudioHost = new UnityEngine.GameObject("[HCGF.AudioHost]");
            if (UnityEngine.Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(_unityAudioHost);
            _unityBgmSource = _unityAudioHost.AddComponent<UnityEngine.AudioSource>();
            _unityBgmSource.loop = true;
            _unityBgmSource.playOnAwake = false;
            _unityBgmFadeOutSource = _unityAudioHost.AddComponent<UnityEngine.AudioSource>();
            _unityBgmFadeOutSource.loop = true;
            _unityBgmFadeOutSource.playOnAwake = false;
        }

        private async UniTask CrossfadeBgmAsync(UnityEngine.AudioSource fadeOut, UnityEngine.AudioSource fadeIn, float duration, CancellationToken ct)
        {
            var elapsed = 0f;
            var startOut = fadeOut != null ? fadeOut.volume : 0f;
            while (elapsed < duration)
            {
                if (ct.IsCancellationRequested) break;
                elapsed += UnityEngine.Time.unscaledDeltaTime;
                var t = UnityEngine.Mathf.Clamp01(elapsed / duration);
                if (fadeOut != null) fadeOut.volume = UnityEngine.Mathf.Lerp(startOut, 0f, t);
                if (fadeIn != null) fadeIn.volume = UnityEngine.Mathf.Lerp(0f, MusicVolume, t);
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
            if (fadeOut != null) { fadeOut.Stop(); fadeOut.clip = null; fadeOut.volume = 0f; }
            if (fadeIn != null) fadeIn.volume = MusicVolume;
        }

        private async UniTaskVoid FadeOutAndStopAsync(UnityEngine.AudioSource src, float duration, IDisposable leaseToRelease, CancellationTokenSource fadeCts)
        {
            var ct = fadeCts.Token;
            try
            {
                var elapsed = 0f;
                var startVol = src.volume;
                while (elapsed < duration && src != null && src.isPlaying && !ct.IsCancellationRequested)
                {
                    elapsed += UnityEngine.Time.unscaledDeltaTime;
                    src.volume = UnityEngine.Mathf.Lerp(startVol, 0f, UnityEngine.Mathf.Clamp01(elapsed / duration));
                    await UniTask.Yield(PlayerLoopTiming.Update);
                }
                if (src != null) { src.Stop(); src.clip = null; src.volume = 1f; }
            }
            finally
            {
                leaseToRelease?.Dispose();
                if (ReferenceEquals(_bgmFadeCts, fadeCts))
                    _bgmFadeCts = null;
                fadeCts.Dispose();
            }
        }

        private void PlayClipOnPooledSource(UnityEngine.AudioClip clip, float volume, float safePitch)
        {
            var src = RentUnitySfxSource(safePitch);
            if (src == null || clip == null) return;
            src.pitch = safePitch;
            src.PlayOneShot(clip, UnityEngine.Mathf.Clamp01(volume) * SfxVolume);
            SfxPlayedCount++;
        }

        private UnityEngine.AudioSource RentUnitySfxSource(float targetPitch)
        {
            if (_unityAudioHost == null) return null;
            for (var i = 0; i < _unitySfxSources.Count; i++)
                if (!_unitySfxSources[i].isPlaying) return _unitySfxSources[i];
            var maxPool = Math.Max(1, _settings.MaxSfxPoolSize);
            if (_unitySfxSources.Count < maxPool)
            {
                var src = _unityAudioHost.AddComponent<UnityEngine.AudioSource>();
                src.playOnAwake = false;
                _unitySfxSources.Add(src);
                return src;
            }
            // Prefer sharing a playing source whose pitch already matches to avoid pitch-shifting active one-shots.
            for (var i = 0; i < _unitySfxSources.Count; i++)
                if (Math.Abs(_unitySfxSources[i].pitch - targetPitch) < 0.01f)
                    return _unitySfxSources[i];
            _sfxCursor = (_sfxCursor + 1) % _unitySfxSources.Count;
            var recycled = _unitySfxSources[_sfxCursor];
            recycled.Stop();
            return recycled;
        }
#endif

        private void PersistPrefs(bool music, bool sfx, float musicVolume, float sfxVolume)
        {
            if (_save != null && _save.IsLoaded)
            {
                using (var batch = _save.BeginBatch(SaveBucket.Prefs))
                {
                    _prefs.SetPreferences(batch, music, sfx, musicVolume, sfxVolume);
                    _save.Commit(batch);
                }
            }
            else
            {
                _prefs.SetVolatile(music, sfx, musicVolume, sfxVolume);
            }
            SyncUnityBgmPlaybackState();
        }
    }

    [HcgfModule(Id = "hcgf.audio", DisplayName = "HCGF Audio Service", Order = 60, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfModuleSave(AudioPrefsModel.Key, 1)]
    [HcgfProvidesCapability(typeof(IAudio))]
    internal sealed class AudioModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<AudioRuntimeSettings>();
            registrar.RegisterInstance(settings);
            registrar.RegisterSingletonAsSelfAnd<AudioPrefsModel, ISaveableModel>();
            registrar.RegisterFactory<AudioService>(r =>
            {
                var prefs = r.Resolve<AudioPrefsModel>();
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<IClock>(out var clock);
                r.TryResolve<IAssets>(out var assets);
                r.TryResolve<IEventBus>(out var bus);
                return new AudioService(prefs, save, clock, assets, bus, settings);
            });
            registrar.RegisterFactory<IAudio>(r => r.Resolve<AudioService>());
            registrar.RegisterFactory<IMemoryPressureResponder>(r => r.Resolve<AudioService>());
        }
    }
}
