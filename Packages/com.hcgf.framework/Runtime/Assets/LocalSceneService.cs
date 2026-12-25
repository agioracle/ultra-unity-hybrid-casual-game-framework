using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Runtime.Assets
{
    /// <summary>
    /// Serial local scene coordinator preventing duplicate additive scene loads,
    /// resetting LifecycleScopeRegistry.SceneScope on single-scene transitions, and supporting clean shutdown.
    /// </summary>
    public sealed class LocalSceneService : ISceneService
    {
        private readonly LifecycleScopeRegistry _scopes;
        private readonly HashSet<string> _loadedScenes = new HashSet<string>(StringComparer.Ordinal);
        private bool _shuttingDown;
        private bool _isTransitioning;

        public IReadOnlyCollection<string> LoadedScenes => _loadedScenes;

        public LocalSceneService(LifecycleScopeRegistry scopes = null)
        {
            _scopes = scopes;
        }

        public async UniTask LoadSceneAsync(string location, SceneLoadMode mode = SceneLoadMode.Single, IProgress<float> progress = null, CancellationToken ct = default)
        {
            if (_shuttingDown) throw new InvalidOperationException("SceneService is shutting down.");
            if (_isTransitioning) throw new InvalidOperationException("A scene transition is already in progress.");
            if (string.IsNullOrWhiteSpace(location)) throw new ArgumentException("Scene location required.", nameof(location));
            ct.ThrowIfCancellationRequested();

            if (mode == SceneLoadMode.Additive && _loadedScenes.Contains(location))
                throw new InvalidOperationException($"Scene '{location}' is already loaded.");

            _isTransitioning = true;
            try
            {
                if (mode == SceneLoadMode.Single)
                {
                    _scopes?.BeginSceneTransition();
                    _loadedScenes.Clear();
                }

#if UNITY_5_3_OR_NEWER
                var unityMode = mode == SceneLoadMode.Additive
                    ? UnityEngine.SceneManagement.LoadSceneMode.Additive
                    : UnityEngine.SceneManagement.LoadSceneMode.Single;
                var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(location, unityMode);
                if (op == null)
                    throw new InvalidOperationException($"Scene '{location}' could not be loaded (check Build Settings).");
                while (!op.isDone)
                {
                    if (ct.IsCancellationRequested)
                    {
                        if (mode == SceneLoadMode.Additive)
                            CleanupCancelledAdditiveSceneAsync(location, op).Forget();
                        ct.ThrowIfCancellationRequested();
                    }
                    progress?.Report(op.progress);
                    await UniTask.Yield();
                }
#else
                await UniTask.CompletedTask;
#endif
                _loadedScenes.Add(location);
                progress?.Report(1f);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

#if UNITY_5_3_OR_NEWER
        private static async UniTaskVoid CleanupCancelledAdditiveSceneAsync(string location, UnityEngine.AsyncOperation loadOp)
        {
            while (loadOp != null && !loadOp.isDone)
                await UniTask.Yield();
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(location);
            if (scene.IsValid() && scene.isLoaded)
                UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        }
#endif

        public async UniTask UnloadSceneAsync(string location, CancellationToken ct = default)
        {
            if (!_loadedScenes.Remove(location)) return;
#if UNITY_5_3_OR_NEWER
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(location);
            if (scene.IsValid() && scene.isLoaded)
            {
                var op = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                if (op != null)
                    while (!op.isDone) await UniTask.Yield();
            }
#else
            await UniTask.CompletedTask;
#endif
        }

        public UniTask ShutdownAsync(CancellationToken ct = default)
        {
            _shuttingDown = true;
            _scopes?.BeginSceneTransition();
            _loadedScenes.Clear();
            return UniTask.CompletedTask;
        }
    }
}
