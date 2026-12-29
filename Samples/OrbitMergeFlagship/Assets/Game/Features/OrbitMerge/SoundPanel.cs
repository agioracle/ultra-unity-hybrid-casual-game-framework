using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Audio;

namespace Game.Features.OrbitMerge
{
    public interface ISoundDiagnostics
    {
        string Snapshot { get; }
        void FailNextProbe();
    }

    public sealed class SoundPanel : IDisposable
    {
        public const string Music = "orbit.loop", Effect = "orbit.pop", Group = "orbit.sound", Probe = "orbit.probe";
        internal static readonly string[] Labels =
        {
            "Warm", "Loop", "Pop", "Stop",
            "Music", "SFX", "M Vol", "S Vol",
            "Hold", "Free", "Trim", "Drop",
            "Fail", "Retry", "Cancel", "Status"
        };

        private readonly IAssetService _assets;
        private readonly IAudioService _audio;
        private readonly ISoundDiagnostics _diagnostics;
        private AssetLease<object> _held;
        private bool _busy;
        private int _visit;
        private bool _disposed;

        public SoundPanel(IAssetService assets, IAudioService audio, ISoundDiagnostics diagnostics)
        {
            _assets = assets;
            _audio = audio;
            _diagnostics = diagnostics;
        }

        public string Stats => $"Music {Level(_audio.MusicEnabled, _audio.MusicVolume)}   SFX {Level(_audio.SfxEnabled, _audio.SfxVolume)}   {_diagnostics.Snapshot}";
        private static string Level(bool enabled, float volume) => enabled ? $"{volume * 100:0}%" : "off";
        private static float Next(float v) => v > .75f ? .5f : v > .25f ? .25f : 1f;

        public async UniTask<string> TapAsync(int cell, CancellationToken ct)
        {
            if (_busy || _disposed) return "Sound panel unavailable";
            _busy = true;
            var visit = _visit;
            try
            {
                ct.ThrowIfCancellationRequested();
                switch (cell)
                {
                    case 0:
                        await _assets.PreloadGroupAsync(Group, ct);
                        return "Loop and Pop cached without leases";
                    case 1:
                        await _audio.PlayMusicAsync(Music, 0f, ct);
                        return _audio.MusicEnabled ? "Loop requested" : "Loop loaded. Tap Music to unmute.";
                    case 2:
                        if (!_audio.SfxEnabled) return "SFX muted";
                        await _audio.PreloadSfxAsync(Effect, ct);
                        if (visit != _visit || ct.IsCancellationRequested) return "Cancelled";
                        _audio.PlaySfx(Effect);
                        return "Pop requested";
                    case 3: _audio.StopMusic(0f); return "Loop stopped";
                    case 4: _audio.MusicEnabled = !_audio.MusicEnabled; break;
                    case 5: _audio.SfxEnabled = !_audio.SfxEnabled; break;
                    case 6: _audio.MusicVolume = Next(_audio.MusicVolume); break;
                    case 7: _audio.SfxVolume = Next(_audio.SfxVolume); break;
                    case 8:
                        if (_held.IsValid) return "Already holding Pop";
                        var lease = await _assets.LoadAsync<object>(Effect, ct);
                        if (_disposed || visit != _visit || ct.IsCancellationRequested) { lease.Dispose(); return "Cancelled"; }
                        _held = lease;
                        return "Holding Pop. Trim keeps leased assets.";
                    case 9: _held.Dispose(); return "Manual lease released";
                    case 10: await _assets.UnloadUnusedAsync(ct); return "Unused assets evicted";
                    case 11:
                        _audio.StopMusic(0f);
                        _audio.ReleaseSfxCache();
                        _held.Dispose();
                        await _assets.UnloadUnusedAsync(ct);
                        return "Stopped and released";
                    case 12:
                        await _assets.UnloadUnusedAsync(ct);
                        if (visit != _visit || ct.IsCancellationRequested) return "Cancelled";
                        _diagnostics.FailNextProbe();
                        try { using var failed = await _assets.LoadAsync<object>(Probe, ct); }
                        catch (InvalidOperationException e) when (e.Message == Probe) { return "Injected load failure. Tap Retry."; }
                        return "Failure injection missed";
                    case 13:
                        using (var probe = await _assets.LoadAsync<object>(Probe, ct))
                            return probe.IsValid ? "Probe ready" : "Invalid probe";
                    case 14:
                        try { using var cancelled = await _assets.LoadAsync<object>(Effect, new CancellationToken(true)); }
                        catch (OperationCanceledException) { return "Cancelled before load"; }
                        return "Cancellation missed";
                    case 15: return _held.IsValid ? "Holding a manual Pop lease" : "No manual lease";
                    default: return "Unknown sound action";
                }
                return "Preferences updated";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return "Cancelled"; }
            catch (Exception error) { return "Sound error: " + error.GetType().Name; }
            finally { _busy = false; }
        }

        public void Close()
        {
            _visit++;
            _held.Dispose();
            _held = default;
        }

        public void Dispose()
        {
            _disposed = true;
            Close();
        }
    }
}
