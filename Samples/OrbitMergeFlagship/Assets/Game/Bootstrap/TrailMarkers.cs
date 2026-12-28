using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Assets;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Pooling;
using UnityEngine;

namespace Game.Bootstrap
{
    internal sealed class TrailMarkers
    {
        private const string Address = "trail/marker";
        private readonly OrbitMergeHudViewBehaviour _view;
        private readonly IAssetService _assets;
        private readonly string _address;
        private readonly PoolHandle<GameObject>[] _rented = new PoolHandle<GameObject>[16];
        private PrefabPoolRegistry _registry;
        private GameObjectPool _pool;
        private AssetLease<GameObject> _lease;
        private int _count;

        public TrailMarkers(IAssetService assets, OrbitMergeHudViewBehaviour view, string address)
        {
            _address = address;
            _view = view;
            _assets = assets;
        }

        public TrailMarkers(LocalAssetService assets, OrbitMergeHudViewBehaviour view) : this(assets, view, Address)
        {
            assets.RegisterLogicalAddress<GameObject>(Address, async ct =>
            {
                var request = Resources.LoadAsync<GameObject>("OrbitTrailMarker");
                while (!request.isDone) await UniTask.Yield();
                return request.asset as GameObject;
            });
        }

        public string Stats => $"Pool {_pool?.ActiveCount ?? 0}/{_pool?.IdleCount ?? 0}   Refs {(_lease.IsValid ? 1 : 0)}";

        public async UniTask OpenAsync(Transform storage, CancellationToken ct)
        {
            _lease = _assets is LocalAssetService local
                ? await local.LoadAsync<GameObject>(_address, "Trail", ct)
                : await _assets.LoadAsync<GameObject>(_address, ct);
            _registry = new PrefabPoolRegistry(6, storage);
            _pool = _registry.GetOrCreatePool(_lease.Asset);
            await _registry.PrewarmAsync(_lease.Asset, 4, 1.0, ct);
            ct.ThrowIfCancellationRequested();
        }

        public void Place(int tile)
        {
            var cell = _view.CellAnchor(tile);
            var handle = _registry.Rent(_lease.Asset, cell.position, Quaternion.Euler(0, 0, 45), cell);
            _rented[_count++] = handle;
        }

        public void Clear()
        {
            while (_count > 0)
            {
                var handle = _rented[--_count];
                _rented[_count] = default;
                _registry.Return(_lease.Asset, handle);
            }
        }

        public void Trim() => _registry?.TrimAllInactive();

        public void Release()
        {
            Clear();
            _registry?.Dispose();
            _registry = null;
            _pool = null;
            _lease.Dispose();
            _lease = default;
        }

        public UniTask UnloadUnusedAsync() => _assets.UnloadUnusedAsync();
    }
}
