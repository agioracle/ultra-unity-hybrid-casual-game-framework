using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Runtime.Assets
{
    public readonly struct ActiveAssetLeaseDiagnostic
    {
        public string Address { get; }
        public int RefCount { get; }
        public IReadOnlyList<string> Owners { get; }

        public ActiveAssetLeaseDiagnostic(string address, int refCount, IReadOnlyList<string> owners)
        {
            Address = address;
            RefCount = refCount;
            Owners = owners ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Lightweight zero-YooAsset IAssetService with logical address mapping,
    /// safe multi-await in-flight coalescing (isolated from caller-1 cancellation),
    /// bounded concurrency, group preloading, lease reference counting, owner-tag leak diagnostics,
    /// and low-memory eviction.
    /// </summary>
    public sealed class LocalAssetService : IAssetService, IMemoryPressureResponder
    {
        private sealed class CacheEntry
        {
            public object Asset;
            public int RefCount;
            public Action<object> Unloader;
            public readonly List<string> Owners = new List<string>(4);
        }

        private readonly Dictionary<string, (Func<CancellationToken, UniTask<object>> Loader, Action<object> Unloader)> _registry =
            new Dictionary<string, (Func<CancellationToken, UniTask<object>>, Action<object>)>(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _groups =
            new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        // Task<object> guarantees safe multi-await coalescing across concurrent callers without Cysharp UniTask single-await exceptions
        private readonly Dictionary<string, Task<object>> _inFlight = new Dictionary<string, Task<object>>(StringComparer.Ordinal);
        // Main-thread FIFO concurrency gate (zero ConfigureAwait(false) thread-pool drift; 100% WebGL-safe)
        private readonly Queue<TaskCompletionSource<bool>> _waiters = new Queue<TaskCompletionSource<bool>>();
        private readonly int _maxConcurrentLoads;
        private int _activeLoads;

        public int Order => 20;
        public int CachedCount => _cache.Count;

        public LocalAssetService(int maxConcurrentLoads = 8)
        {
            _maxConcurrentLoads = Math.Max(1, maxConcurrentLoads);
        }

        public void RegisterLogicalAddress<T>(string logicalAddress, Func<CancellationToken, UniTask<T>> loader, Action<T> unloader = null)
            where T : class
        {
            if (string.IsNullOrWhiteSpace(logicalAddress)) throw new ArgumentException("Address required.", nameof(logicalAddress));
            if (loader == null) throw new ArgumentNullException(nameof(loader));
            _registry[logicalAddress] = (async ct => await loader(ct), unloader == null ? (Action<object>)null : obj => unloader((T)obj));
        }

        public void RegisterGroup(string groupId, params string[] logicalAddresses)
        {
            if (string.IsNullOrWhiteSpace(groupId) || logicalAddresses == null) return;
            if (!_groups.TryGetValue(groupId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                _groups[groupId] = set;
            }
            for (var i = 0; i < logicalAddresses.Length; i++)
                if (!string.IsNullOrWhiteSpace(logicalAddresses[i]))
                    set.Add(logicalAddresses[i]);
        }

        public bool ContainsAddress(string address)
            => !string.IsNullOrEmpty(address) && _registry.ContainsKey(address);

        public UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class
            => LoadAsync<T>(address, "unspecified", ct);

        public async UniTask<AssetLease<T>> LoadAsync<T>(string address, string ownerTag, CancellationToken ct = default) where T : class
        {
            ct.ThrowIfCancellationRequested();
            if (!_registry.TryGetValue(address, out var spec))
                throw new KeyNotFoundException($"Logical asset address not found: '{address}'.");

            if (!_cache.TryGetValue(address, out var cached))
            {
                if (!_inFlight.TryGetValue(address, out var loadTask))
                {
                    // Decouple underlying load from caller 1's CancellationToken so caller 1 cancelling never kills caller 2
                    loadTask = LoadIsolatedAsync(address, spec.Loader, spec.Unloader);
                    _inFlight[address] = loadTask;
                }

                // Wait for shared load while still allowing THIS caller to cancel its own wait
                object loaded;
                if (ct.CanBeCanceled)
                {
                    var cancelTcs = new TaskCompletionSource<bool>();
                    using (ct.Register(() => cancelTcs.TrySetResult(true)))
                    {
                        var finished = await Task.WhenAny(loadTask, cancelTcs.Task);
                        if (finished == cancelTcs.Task)
                            ct.ThrowIfCancellationRequested();
                    }
                }
                loaded = await loadTask;

                if (!_cache.TryGetValue(address, out cached))
                {
                    cached = new CacheEntry { Asset = loaded, RefCount = 0, Unloader = spec.Unloader };
                    _cache[address] = cached;
                }
            }

            if (!(cached.Asset is T typed))
                throw new InvalidCastException($"Asset at '{address}' is '{cached.Asset?.GetType().Name}', expected '{typeof(T).Name}'.");

            var tag = string.IsNullOrWhiteSpace(ownerTag) ? "unspecified" : ownerTag.Trim();
            cached.RefCount++;
            cached.Owners.Add(tag);
            return new AssetLease<T>(address, typed, () =>
            {
                if (cached.RefCount > 0) cached.RefCount--;
                cached.Owners.Remove(tag);
            });
        }

        private async Task<object> LoadIsolatedAsync(string address, Func<CancellationToken, UniTask<object>> loader, Action<object> unloader)
        {
            if (_activeLoads >= _maxConcurrentLoads)
            {
                var tcs = new TaskCompletionSource<bool>();
                _waiters.Enqueue(tcs);
                await tcs.Task;
            }
            _activeLoads++;
            try
            {
                var loaded = await loader(CancellationToken.None);
                // Always cache with RefCount=0 even if all callers cancelled so UnloadUnusedAsync can reclaim it (zero leaks!)
                if (!_cache.ContainsKey(address))
                    _cache[address] = new CacheEntry { Asset = loaded, RefCount = 0, Unloader = unloader };
                return loaded;
            }
            finally
            {
                _activeLoads--;
                _inFlight.Remove(address);
                if (_waiters.Count > 0)
                    _waiters.Dequeue().TrySetResult(true);
            }
        }

        public IReadOnlyList<ActiveAssetLeaseDiagnostic> GetActiveLeaseDiagnostics()
        {
            var list = new List<ActiveAssetLeaseDiagnostic>();
            foreach (var kv in _cache)
            {
                if (kv.Value.RefCount > 0)
                    list.Add(new ActiveAssetLeaseDiagnostic(kv.Key, kv.Value.RefCount, kv.Value.Owners.ToArray()));
            }
            return list;
        }

        public async UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(groupId) || !_groups.TryGetValue(groupId, out var set)) return;
            foreach (var addr in set)
            {
                ct.ThrowIfCancellationRequested();
                if (!_registry.ContainsKey(addr) || _cache.ContainsKey(addr)) continue;
                using var lease = await LoadAsync<object>(addr, "preload:" + groupId, ct);
            }
        }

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
                    ct.ThrowIfCancellationRequested();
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
