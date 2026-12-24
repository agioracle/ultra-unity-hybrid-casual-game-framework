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
    /// Generation-fenced Unity GameObject pool with low-memory trimming and optional IPoolable callbacks.
    /// </summary>
    public sealed class GameObjectPool : IMemoryPressureResponder, IDisposable
    {
        private readonly BoundedObjectPool<GameObject> _inner;
        private readonly Transform _inactiveRoot;
        private readonly GameObject _prefab;

        public int Order => 35;
        public int ActiveCount => _inner.ActiveCount;
        public int IdleCount => _inner.IdleCount;

        public GameObjectPool(GameObject prefab, int maxIdle = 32, Transform inactiveRoot = null)
        {
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            _inactiveRoot = inactiveRoot;
            _inner = new BoundedObjectPool<GameObject>(
                maxIdle: maxIdle,
                factory: () => UnityEngine.Object.Instantiate(_prefab, _inactiveRoot),
                onRent: go =>
                {
                    if (go == null) return;
                    go.SetActive(true);
                    if (go.TryGetComponent<IPoolable>(out var p)) p.OnRent();
                },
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

        /// <summary>
        /// Frame-budgeted prewarm (default 2.5ms per frame) preventing frame spikes on mobile/MiniGame.
        /// In PlayMode yields via UniTask.Yield(PlayerLoopTiming.Update); outside PlayMode (e.g. EditMode
        /// tools/tests) completes without blocking on an unpumped PlayerLoop unless a custom yieldStep is supplied.
        /// </summary>
        public async UniTask<int> PrewarmAsync(
            int count,
            double frameBudgetMs = 2.5,
            CancellationToken ct = default,
            Func<CancellationToken, UniTask> yieldStep = null)
        {
            if (count <= 0) return 0;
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
            var handle = _inner.Rent();
            var t = handle.Item.transform;
            if (parent != null) t.SetParent(parent, false);
            t.SetPositionAndRotation(position, rotation);
            return handle;
        }

        public bool Return(in PoolHandle<GameObject> handle) => _inner.Return(in handle);
        public void TrimInactive(int keepCount = 0) => _inner.TrimIdle(keepCount);
        public UniTask TrimMemoryAsync(int level, CancellationToken ct) => _inner.TrimMemoryAsync(level, ct);
        public void Dispose() => _inner.TrimIdle(0);
    }
}
#endif
