#if UNITY_5_3_OR_NEWER
using System;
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
                    if (go != null) UnityEngine.Object.Destroy(go);
                });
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
