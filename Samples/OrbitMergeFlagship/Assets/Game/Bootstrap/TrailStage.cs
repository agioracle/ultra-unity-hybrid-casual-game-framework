using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Assets;
using UnityEngine.SceneManagement;

namespace Game.Bootstrap
{
    // The optional Editor integration installs a factory only for Trail.
    public sealed class TrailContent
    {
        public static Func<HCGF.Runtime.Lifecycle.LifecycleScopeRegistry, TrailContent> Create;
        public IAssetService Assets;
        public ISceneService Scenes;
        public Func<CancellationToken, UniTask> Prepare;
        public Func<int> LeaseCount;
        public string Marker;
    }

    internal sealed class TrailStage : ITrailStage, HCGF.Contracts.Lifecycle.IMemoryPressureResponder
    {
        private const string Path = "Assets/Game/Scenes/OrbitTrail.unity";
        private readonly ISceneService _scenes;
        private CancellationTokenSource _pending;
        private TrailMap _map;
        private readonly TrailMarkers _markers;
        public TrailStage(ISceneService scenes, TrailMarkers markers)
        {
            _scenes = scenes;
            _markers = markers;
        }

        private readonly TrailContent _content;
        public TrailStage(TrailContent content, OrbitMergeHudViewBehaviour view)
            : this(content.Scenes, new TrailMarkers(content.Assets, view, content.Marker))
        {
            _content = content;
        }

        public string MarkerStats => (_content == null ? "" : $"Yoo {_content.LeaseCount()}   ") + _markers.Stats;
        public void Mark(int tile) => _markers.Place(tile);
        public void Trim() => _markers.Trim();
        public int Order => 5;
        public UniTask TrimMemoryAsync(int level, CancellationToken ct)
        {
            if (!Busy && !ct.IsCancellationRequested) Trim();
            return UniTask.CompletedTask;
        }
        public bool Loaded => SceneManager.GetSceneByPath(Path).isLoaded;
        public bool Busy { get; private set; }
        public TrailRound CreateRound()
        {
            _markers.Clear();
            return new TrailRound(_map.StartCell, _map.ExitCell, _map.Walls);
        }

        private sealed class AbortOnProgress : IProgress<float>
        {
            private readonly CancellationTokenSource _owner;
            public AbortOnProgress(CancellationTokenSource owner) => _owner = owner;
            public void Report(float progress) => _owner.Cancel();
        }

        public async UniTask<string> SlideAsync(CancellationToken ct)
        {
            if (Busy || Loaded) return "Close Trail first.";
            Busy = true;
            using var owner = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _pending = owner;
            try
            {
                if (_content != null) await _content.Prepare(owner.Token);
                // Destruction of the old HUD cancels owner. A dispatched Single load must
                // still finish installing the new scene, independently of that HUD.
                await _scenes.LoadSceneAsync(Path, SceneLoadMode.Single, ct: owner.Token);
                var scene = SceneManager.GetSceneByPath(Path);
                foreach (var obj in scene.GetRootGameObjects())
                {
                    if (!obj.TryGetComponent<TrailMap>(out var map)) continue;
                    map.OpenSlide(new HCGF.Runtime.Assets.LocalSceneService());
                    return null;
                }
                throw new InvalidOperationException("TrailMap missing.");
            }
            catch (OperationCanceledException) { return "Cancelled. Ready to retry."; }
            catch (Exception ex)
            {
                if (!Loaded) return "Slide unavailable. Retry.";
                UnityEngine.Debug.LogException(ex);
                await new HCGF.Runtime.Assets.LocalSceneService().LoadSceneAsync(TrailMap.Home);
                return null;
            }
            finally { Busy = false; _pending = null; }
        }

        public async UniTask<string> OpenAsync(bool abort, CancellationToken ct)
        {
            if (Busy || Loaded) return "Stage already active.";
            Busy = true;
            using var owner = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _pending = owner;
            try
            {
                if (_content != null) await _content.Prepare(owner.Token);
                await _scenes.LoadSceneAsync(Path, SceneLoadMode.Additive,
                    abort ? new AbortOnProgress(owner) : null, owner.Token);
                try
                {
                    foreach (var obj in SceneManager.GetSceneByPath(Path).GetRootGameObjects())
                    {
                        if (!obj.TryGetComponent(out _map)) continue;
                        await _markers.OpenAsync(_map.transform, owner.Token);
                        return "Cover every dot, then reach EXIT.";
                    }
                    throw new InvalidOperationException("Map missing.");
                }
                catch
                {
                    await ReleaseStageAsync();
                    throw;
                }
            }
            catch (OperationCanceledException) { return "Cancelled. Ready to retry."; }
            catch (Exception ex) { return "Load failed: " + ex.Message; }
            finally { Busy = false; _pending = null; }
        }

        private async UniTask ReleaseStageAsync()
        {
            _markers.Release();
            await _scenes.UnloadSceneAsync(Path);
            _map = null;
            // The scene still pins its bundle until the scene service finishes unloading.
            await _markers.UnloadUnusedAsync();
        }

        public async UniTask<string> CloseAsync()
        {
            _pending?.Cancel();
            if (Busy || !Loaded) return "Closing stage.";
            Busy = true;
            try
            {
                await ReleaseStageAsync();
                return "Unloaded. Tap Load to play again.";
            }
            catch (Exception ex) { return "Unload failed: " + ex.Message; }
            finally { Busy = false; }
        }
    }
}
