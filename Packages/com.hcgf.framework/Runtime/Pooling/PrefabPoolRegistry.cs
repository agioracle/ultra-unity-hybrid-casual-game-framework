#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using UnityEngine;

namespace HCGF.Runtime.Pooling
{
    /// <summary>
    /// Multi-prefab GameObjectPool registry routing Rent, Return, PrewarmAsync, and unified
    /// memory-pressure trimming across all registered prefabs without per-prefab boilerplate.
    /// </summary>
    public sealed class PrefabPoolRegistry : IMemoryPressureResponder, IDisposable
    {
        private readonly Dictionary<int, GameObjectPool> _pools = new Dictionary<int, GameObjectPool>(16);
        private readonly int _defaultMaxIdle;
        private readonly Transform _inactiveRoot;
        private bool _disposed;

        public int Order => 36;
        public int PoolCount => _pools.Count;

        public PrefabPoolRegistry(int defaultMaxIdle = 32, Transform inactiveRoot = null)
        {
            _defaultMaxIdle = defaultMaxIdle > 0 ? defaultMaxIdle : 32;
            _inactiveRoot = inactiveRoot;
        }

        public GameObjectPool GetOrCreatePool(GameObject prefab, int? maxIdleOverride = null)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PrefabPoolRegistry));
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));

            var key = prefab.GetInstanceID();
            if (!_pools.TryGetValue(key, out var pool))
            {
                pool = new GameObjectPool(prefab, maxIdleOverride ?? _defaultMaxIdle, _inactiveRoot);
                _pools[key] = pool;
            }
            return pool;
        }

        public PoolHandle<GameObject> Rent(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
            => GetOrCreatePool(prefab).Rent(position, rotation, parent);

        public bool Return(GameObject prefab, in PoolHandle<GameObject> handle)
        {
            if (_disposed || prefab == null) return false;
            return _pools.TryGetValue(prefab.GetInstanceID(), out var pool) && pool.Return(in handle);
        }

        public UniTask<int> PrewarmAsync(
            GameObject prefab,
            int count,
            double frameBudgetMs = 2.5,
            CancellationToken ct = default,
            Func<CancellationToken, UniTask> yieldStep = null)
            => GetOrCreatePool(prefab).PrewarmAsync(count, frameBudgetMs, ct, yieldStep);

        public void TrimAllInactive(int keepCount = 0)
        {
            foreach (var pool in _pools.Values)
                pool.TrimInactive(keepCount);
        }

        public async UniTask TrimMemoryAsync(int level, CancellationToken ct)
        {
            foreach (var pool in _pools.Values)
            {
                ct.ThrowIfCancellationRequested();
                await pool.TrimMemoryAsync(level, ct);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var pool in _pools.Values)
                pool.Dispose();
            _pools.Clear();
        }
    }
}
#endif
