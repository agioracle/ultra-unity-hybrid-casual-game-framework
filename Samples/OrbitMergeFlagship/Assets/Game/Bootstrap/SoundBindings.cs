using System;
using Cysharp.Threading.Tasks;
using Game.Features.OrbitMerge;
using HCGF.Runtime.Assets;
using UnityEngine;

namespace Game.Bootstrap
{
    internal sealed class SoundBindings : ISoundDiagnostics
    {
        private readonly LocalAssetService _local;
        private bool _fail;

        public SoundBindings(LocalAssetService local)
        {
            _local = local;
            RegisterClip(SoundPanel.Music, "OrbitLoop");
            RegisterClip(SoundPanel.Effect, "OrbitPop");
            local.RegisterGroup(SoundPanel.Group, SoundPanel.Music, SoundPanel.Effect);
            local.RegisterLogicalAddress<object>(SoundPanel.Probe, ct =>
            {
                if (!_fail) return UniTask.FromResult(new object());
                _fail = false;
                throw new InvalidOperationException(SoundPanel.Probe);
            });
        }

        private void RegisterClip(string address, string resource)
        {
            _local.RegisterLogicalAddress<AudioClip>(address, async ct =>
            {
                var clip = Resources.Load<AudioClip>(resource);
                if (clip == null) throw new InvalidOperationException(resource);
                // Resources.Load can return before WebGL has decoded the audio buffer.
                // Do not publish a usable lease until the clip is ready for AudioSource.
                try
                {
                    if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
                        throw new InvalidOperationException("Cannot load " + resource);
                    var deadline = Time.realtimeSinceStartupAsDouble + 10;
                    while (clip.loadState == AudioDataLoadState.Loading)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException(resource);
                        await UniTask.Yield();
                    }
                    if (clip.loadState != AudioDataLoadState.Loaded)
                        throw new InvalidOperationException("Cannot decode " + resource);
                    return clip;
                }
                catch
                {
                    Resources.UnloadAsset(clip);
                    throw;
                }
            }, clip => Resources.UnloadAsset(clip));
        }

        public void FailNextProbe() => _fail = true;
        public string Snapshot
        {
            get
            {
                var refs = 0;
                foreach (var lease in _local.GetActiveLeaseDiagnostics()) refs += lease.RefCount;
                return $"Cache {_local.CachedCount}   Refs {refs}";
            }
        }
    }
}
