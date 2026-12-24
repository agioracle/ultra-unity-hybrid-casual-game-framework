using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Assets
{
    /// <summary>
    /// Lightweight zero-YooAsset IAssetService with logical address mapping,
    /// in-flight duplicate-load coalescing, lease reference counting, and low-memory eviction.
    /// </summary>
    public sealed class LocalAssetService : IAssetService, IMemoryPressureResponder
    {
        private sealed class CacheEntry
        {
            public object Asset;
            public int RefCount;
            public Action<object> Unloader;
        }

        private readonly Dictionary<string, (Func<CancellationToken, UniTask<object>> Loader, Action<object> Unloader)> _registry =
            new Dictionary<string, (Func<CancellationToken, UniTask<object>>, Action<object>)>(StringComparer.Ordinal);
        private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, UniTask<object>> _inFlight = new Dictionary<string, UniTask<object>>(StringComparer.Ordinal);

        public int Order => 20;
        public int CachedCount => _cache.Count;

        public void RegisterLogicalAddress<T>(string logicalAddress, Func<CancellationToken, UniTask<T>> loader, Action<T> unloader = null)
            where T : class
        {
            if (string.IsNullOrWhiteSpace(logicalAddress)) throw new ArgumentException("Address required.", nameof(logicalAddress));
            if (loader == null) throw new ArgumentNullException(nameof(loader));
            _registry[logicalAddress] = (async ct => await loader(ct), unloader == null ? (Action<object>)null : obj => unloader((T)obj));
        }

        public bool ContainsAddress(string address)
            => !string.IsNullOrEmpty(address) && _registry.ContainsKey(address);

        public async UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class
        {
            ct.ThrowIfCancellationRequested();
            if (!_registry.TryGetValue(address, out var spec))
                throw new KeyNotFoundException($"Logical asset address not found: '{address}'.");

            if (!_cache.TryGetValue(address, out var cached))
            {
                if (!_inFlight.TryGetValue(address, out var loadTask))
                {
                    loadTask = spec.Loader(ct);
                    _inFlight[address] = loadTask;
                }

                object loaded;
                try
                {
                    loaded = await loadTask;
                }
                finally
                {
                    _inFlight.Remove(address);
                }

                if (!_cache.TryGetValue(address, out cached))
                {
                    cached = new CacheEntry { Asset = loaded, RefCount = 0, Unloader = spec.Unloader };
                    _cache[address] = cached;
                }
            }

            if (!(cached.Asset is T typed))
                throw new InvalidCastException($"Asset at '{address}' is '{cached.Asset?.GetType().Name}', expected '{typeof(T).Name}'.");

            cached.RefCount++;
            return new AssetLease<T>(address, typed, () =>
            {
                if (cached.RefCount > 0) cached.RefCount--;
            });
        }

        public UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default) => UniTask.CompletedTask;

        public UniTask UnloadUnusedAsync(CancellationToken ct = default)
        {
            var toRemove = new List<string>();
            foreach (var kv in _cache)
                if (kv.Value.RefCount == 0) toRemove.Add(kv.Key);

            for (var i = 0; i < toRemove.Count; i++)
            {
                var key = toRemove[i];
                var entry = _cache[key];
                _cache.Remove(key);
                entry.Unloader?.Invoke(entry.Asset);
            }
            return UniTask.CompletedTask;
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => UnloadUnusedAsync(ct);
    }

    /// <summary>
    /// Serial local scene coordinator preventing duplicate additive scene loads and supporting clean shutdown.
    /// </summary>
    public sealed class LocalSceneService : ISceneService
    {
        private readonly HashSet<string> _loadedScenes = new HashSet<string>(StringComparer.Ordinal);
        private bool _shuttingDown;

        public IReadOnlyCollection<string> LoadedScenes => _loadedScenes;

        public async UniTask LoadSceneAsync(string location, SceneLoadMode mode = SceneLoadMode.Single, IProgress<float> progress = null, CancellationToken ct = default)
        {
            if (_shuttingDown) throw new InvalidOperationException("SceneService is shutting down.");
            if (string.IsNullOrWhiteSpace(location)) throw new ArgumentException("Scene location required.", nameof(location));
            ct.ThrowIfCancellationRequested();

            if (mode == SceneLoadMode.Additive && _loadedScenes.Contains(location))
                throw new InvalidOperationException($"Scene '{location}' is already loaded.");

            if (mode == SceneLoadMode.Single)
                _loadedScenes.Clear();

#if UNITY_5_3_OR_NEWER
            var unityMode = mode == SceneLoadMode.Additive
                ? UnityEngine.SceneManagement.LoadSceneMode.Additive
                : UnityEngine.SceneManagement.LoadSceneMode.Single;
            var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(location, unityMode);
            if (op != null)
            {
                while (!op.isDone)
                {
                    progress?.Report(op.progress);
                    await UniTask.Yield();
                }
            }
#else
            await UniTask.CompletedTask;
#endif
            _loadedScenes.Add(location);
            progress?.Report(1f);
        }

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
            _loadedScenes.Clear();
            return UniTask.CompletedTask;
        }
    }
}
