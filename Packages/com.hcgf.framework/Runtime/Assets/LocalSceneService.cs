using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Runtime.Lifecycle;

#if UNITY_5_3_OR_NEWER
using UnityEngine.SceneManagement;
#endif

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

#if UNITY_5_3_OR_NEWER
            if (mode == SceneLoadMode.Additive && FindScene(location).isLoaded)
                throw new InvalidOperationException($"Scene '{location}' is already loaded.");
#endif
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
                // Unity cannot abort an in-flight load. Keep ownership until the operation
                // and any compensating additive unload have both finished.
                Exception observerFailure = null;
                do
                {
                    if (!ct.IsCancellationRequested && observerFailure == null)
                    {
                        try { progress?.Report(op.progress); }
                        catch (Exception ex) { observerFailure = ex; }
                    }
                    if (!op.isDone) await UniTask.Yield();
                } while (!op.isDone);

                if (!ct.IsCancellationRequested && observerFailure == null)
                {
                    try { progress?.Report(1f); }
                    catch (Exception ex) { observerFailure = ex; }
                }
                if (mode == SceneLoadMode.Additive &&
                    (ct.IsCancellationRequested || _shuttingDown || observerFailure != null))
                {
                    await UnloadUnitySceneAsync(location);
                    if (observerFailure != null) throw observerFailure;
                    throw new OperationCanceledException(ct);
                }
                if (_shuttingDown) return;
                if (observerFailure != null)
                {
                    _loadedScenes.Add(location);
                    throw observerFailure;
                }
#else
                await UniTask.CompletedTask;
                progress?.Report(1f);
#endif
                _loadedScenes.Add(location);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

#if UNITY_5_3_OR_NEWER
        private static Scene FindScene(string location)
        {
            if (location.IndexOf('/') < 0)
                return SceneManager.GetSceneByName(location.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                    ? location.Substring(0, location.Length - 6) : location);
            return SceneManager.GetSceneByPath(location.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                ? location : location + ".unity");
        }

        private static async UniTask UnloadUnitySceneAsync(string location)
        {
            var scene = FindScene(location);
            if (!scene.IsValid() || !scene.isLoaded) return;
            var op = SceneManager.UnloadSceneAsync(scene);
            if (op == null) throw new InvalidOperationException($"Scene '{location}' could not be unloaded.");
            while (!op.isDone) await UniTask.Yield();
        }
#endif

        public async UniTask UnloadSceneAsync(string location, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (_isTransitioning) throw new InvalidOperationException("A scene transition is already in progress.");
            if (!_loadedScenes.Contains(location)) return;
            _isTransitioning = true;
            try
            {
#if UNITY_5_3_OR_NEWER
                await UnloadUnitySceneAsync(location);
#else
                await UniTask.CompletedTask;
#endif
                _loadedScenes.Remove(location);
            }
            finally { _isTransitioning = false; }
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
