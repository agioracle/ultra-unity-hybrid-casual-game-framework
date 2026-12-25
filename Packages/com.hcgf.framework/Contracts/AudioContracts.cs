using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Contracts.Audio
{
    [HcgfCapability(ProviderCardinality.Single)]
    public interface IAudioService
    {
        bool MusicEnabled { get; set; }
        bool SfxEnabled { get; set; }
        float MusicVolume { get; set; }
        float SfxVolume { get; set; }
        UniTask PlayMusicAsync(string address, float fadeSeconds = 0.4f, CancellationToken ct = default);
        void StopMusic(float fadeSeconds = 0.25f);
        UniTask PreloadSfxAsync(string address, CancellationToken ct = default);
        void PlaySfx(string address, float volume = 1f, float pitch = 1f);
        void ReleaseSfxCache();
    }
}
