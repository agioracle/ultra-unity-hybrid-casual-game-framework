using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;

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
    /// Lightweight zero-YooAsset IAssets with logical address mapping,
    /// safe multi-await in-flight coalescing (isolated from caller-1 cancellation),
    /// bounded concurrency, group preloading, lease reference counting, owner-tag leak diagnostics,
    /// and low-memory eviction.
    /// </summary>
    public sealed class LocalAssetService : IAssets, IMemoryPressureResponder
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
        private readonly Dictionary<string, int> _inFlightWaiters = new Dictionary<string, int>(StringComparer.Ordinal);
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
            {
#if UNITY_5_3_OR_NEWER
                if (typeof(UnityEngine.Object).IsAssignableFrom(typeof(T)) && !string.IsNullOrWhiteSpace(address))
                {
                    var req = UnityEngine.Resources.LoadAsync(address, typeof(T));
                    while (req != null && !req.isDone)
                    {
                        ct.ThrowIfCancellationRequested();
                        await UniTask.Yield();
                    }
                    if (req?.asset is T resAsset)
                    {
                        var resTag = string.IsNullOrWhiteSpace(ownerTag) ? "unspecified" : ownerTag.Trim();
                        if (!_cache.TryGetValue(address, out var resEntry))
                        {
                            resEntry = new CacheEntry
                            {
                                Asset = resAsset,
                                RefCount = 0,
                                Unloader = obj =>
                                {
                                    if (obj is UnityEngine.Object uo && !(uo is UnityEngine.GameObject) && !(uo is UnityEngine.Component))
                                        UnityEngine.Resources.UnloadAsset(uo);
                                }
                            };
                            _cache[address] = resEntry;
                        }
                        resEntry.RefCount++;
                        resEntry.Owners.Add(resTag);
                        return new AssetLease<T>(address, resAsset, () =>
                        {
                            if (resEntry.RefCount > 0) resEntry.RefCount--;
                            resEntry.Owners.Remove(resTag);
                        });
                    }
                }
#endif
                throw new KeyNotFoundException($"Logical asset address not found: '{address}'.");
            }

            CacheEntry cached;
            while (!_cache.TryGetValue(address, out cached))
            {
                if (!_inFlight.TryGetValue(address, out var loadTask))
                {
                    // Decouple underlying load from caller 1's CancellationToken so caller 1 cancelling never kills caller 2
                    loadTask = LoadIsolatedAsync(address, spec.Loader, spec.Unloader);
                    // A synchronous loader already ran its finally block. Publishing that
                    // completed task would resurrect evicted objects or cache a failure forever.
                    if (!loadTask.IsCompleted) _inFlight[address] = loadTask;
                }

                _inFlightWaiters[address] = (_inFlightWaiters.TryGetValue(address, out var wc) ? wc : 0) + 1;
                try
                {
                    // Wait for shared load while still allowing THIS caller to cancel its own wait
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
                    await loadTask;
                    ct.ThrowIfCancellationRequested();
                }
                finally
                {
                    if (_inFlightWaiters.TryGetValue(address, out var rem))
                    {
                        if (rem <= 1) _inFlightWaiters.Remove(address);
                        else _inFlightWaiters[address] = rem - 1;
                    }
                }
                // Never re-insert `loaded` directly: if UnloadUnusedAsync already evicted and unloaded it,
                // loop back to load a fresh instance instead of resurrecting a destroyed object (double-free).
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
                if (loaded == null) throw new InvalidOperationException($"Loader returned null for '{address}'.");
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
            ct.ThrowIfCancellationRequested();
            var toRemove = new List<KeyValuePair<string, CacheEntry>>();
            foreach (var kv in _cache)
                if (kv.Value.RefCount == 0 && (!_inFlightWaiters.TryGetValue(kv.Key, out var w) || w <= 0))
                    toRemove.Add(kv);

            for (var i = 0; i < toRemove.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var key = toRemove[i].Key;
                // Earlier unloaders can acquire a lease, replace an entry or trim recursively.
                if (!_cache.TryGetValue(key, out var entry) || !ReferenceEquals(entry, toRemove[i].Value) ||
                    entry.RefCount != 0 || (_inFlightWaiters.TryGetValue(key, out var w) && w > 0)) continue;
                _cache.Remove(key);
                entry.Unloader?.Invoke(entry.Asset);
            }
            return UniTask.CompletedTask;
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => UnloadUnusedAsync(ct);
    }
}
