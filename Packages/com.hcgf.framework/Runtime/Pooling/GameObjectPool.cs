#if UNITY_5_3_OR_NEWER
using System;
using System.Diagnostics;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using UnityEngine;

namespace HCGF.Runtime.Pooling
{
    public interface IPoolable
    {
        void OnRent();
        void OnReturn();
    }

    /// <summary>
    /// Generation-fenced Unity GameObject pool with frame-budgeted prewarm, low-memory trimming,
    /// transform-before-activation ordering, and destroyed-instance resilience.
    /// </summary>
    public sealed class GameObjectPool : IMemoryPressureResponder, IDisposable
    {
        private readonly BoundedObjectPool<GameObject> _inner;
        private readonly Transform _inactiveRoot;
        private readonly GameObject _prefab;
        private bool _disposed;

        public int Order => 35;
        public int ActiveCount => _inner.ActiveCount;
        public int IdleCount => _inner.IdleCount;

        public GameObjectPool(GameObject prefab, int maxIdle = 32, Transform inactiveRoot = null)
        {
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            _inactiveRoot = inactiveRoot;
            _inner = new BoundedObjectPool<GameObject>(
                maxIdle: maxIdle,
                factory: () =>
                {
                    var go = UnityEngine.Object.Instantiate(_prefab, _inactiveRoot);
                    go.SetActive(false);
                    return go;
                },
                onRent: null, // Activated AFTER positioning & reparenting in Rent(...)
                onReturn: go =>
                {
                    if (go == null) return;
                    if (go.TryGetComponent<IPoolable>(out var p)) p.OnReturn();
                    go.SetActive(false);
                    if (_inactiveRoot != null) go.transform.SetParent(_inactiveRoot, false);
                },
                onDestroy: go =>
                {
                    if (go != null)
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                        else UnityEngine.Object.DestroyImmediate(go);
                    }
                });
        }

        public async UniTask<int> PrewarmAsync(
            int count,
            double frameBudgetMs = 2.5,
            CancellationToken ct = default,
            Func<CancellationToken, UniTask> yieldStep = null)
        {
            if (_disposed || count <= 0) return 0;
            var budget = frameBudgetMs <= 0.0 ? 2.5 : frameBudgetMs;
            var created = 0;
            var sw = Stopwatch.StartNew();

            while (created < count)
            {
                ct.ThrowIfCancellationRequested();
                if (!_inner.PrewarmOne()) break;
                created++;
                if (created < count && sw.Elapsed.TotalMilliseconds >= budget)
                {
                    if (yieldStep != null)
                        await yieldStep(ct);
                    else if (Application.isPlaying)
                        await UniTask.Yield(PlayerLoopTiming.Update, ct);
                    sw.Restart();
                }
            }
            return created;
        }

        public PoolHandle<GameObject> Rent(Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(GameObjectPool));

            // Discard externally destroyed idle GameObjects cleanly (e.g. after scene unload)
            PoolHandle<GameObject> handle;
            do
            {
                handle = _inner.Rent();
                if (handle.Item == null)
                {
                    _inner.Discard(in handle);
                    continue;
                }
                break;
            } while (true);

            // Position & reparent BEFORE SetActive(true) and IPoolable.OnRent() so trails/particles/colliders never glitch
            var go = handle.Item;
            var t = go.transform;
            if (parent != null) t.SetParent(parent, false);
            t.SetPositionAndRotation(position, rotation);
            go.SetActive(true);
            if (go.TryGetComponent<IPoolable>(out var p)) p.OnRent();
            return handle;
        }

        public bool Return(in PoolHandle<GameObject> handle) => _inner.Return(in handle);
        public void TrimInactive(int keepCount = 0) => _inner.TrimIdle(keepCount);
        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => _inner.TrimMemoryAsync(level, ct);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _inner.TrimIdle(0);
        }
    }
}
#endif
