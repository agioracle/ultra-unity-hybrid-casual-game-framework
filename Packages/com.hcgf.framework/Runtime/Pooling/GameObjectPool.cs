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
        private GameObject _staging;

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
                    // An active prefab must not run OnEnable before Rent assigns its parent and position.
                    var root = _inactiveRoot;
                    if (_prefab.activeSelf && (root == null || root.gameObject.activeInHierarchy))
                    {
                        if (_staging == null)
                        {
                            _staging = new GameObject("Pool staging");
                            _staging.SetActive(false);
                            _staging.transform.SetParent(_inactiveRoot, false);
                        }
                        root = _staging.transform;
                    }
                    var go = UnityEngine.Object.Instantiate(_prefab, root);
                    go.SetActive(false);
                    if (root != _inactiveRoot) go.transform.SetParent(_inactiveRoot, false);
                    return go;
                },
                onRent: null, // Activated AFTER positioning & reparenting in Rent(...)
                onReturn: go =>
                {
                    if (go == null) return;
                    if (go.TryGetComponent<IPoolable>(out var p)) p.OnReturn();
                    go.SetActive(false);
                    go.transform.SetParent(_inactiveRoot, false);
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

            while (!_disposed && created < count)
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
            try
            {
                var go = handle.Item;
                var t = go.transform;
                t.SetParent(parent, false);
                t.SetPositionAndRotation(position, rotation);
                go.SetActive(true);
                if (go.TryGetComponent<IPoolable>(out var p)) p.OnRent();
                return handle;
            }
            catch
            {
                _inner.Discard(in handle);
                throw;
            }
        }

        public bool Return(in PoolHandle<GameObject> handle)
        {
            if (!_inner.Return(in handle)) return false;
            if (_disposed) _inner.TrimIdle(0);
            return true;
        }
        public void TrimInactive(int keepCount = 0) => _inner.TrimIdle(keepCount);
        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => _inner.TrimMemoryAsync(level, ct);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _inner.TrimIdle(0);
            if (_staging != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_staging);
                else UnityEngine.Object.DestroyImmediate(_staging);
            }
        }
    }
}
#endif
