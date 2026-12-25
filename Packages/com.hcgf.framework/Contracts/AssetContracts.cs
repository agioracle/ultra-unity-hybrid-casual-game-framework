using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Contracts.Assets
{
    public enum SceneLoadMode : byte
    {
        Single = 0,
        Additive = 1
    }

    public readonly struct AssetLease<T> : IDisposable where T : class
    {
        private readonly T _asset;
        private readonly Action _releaser;
        private readonly LeaseState _state;

        public string Address { get; }
        public bool IsValid => _state != null && !_state.IsDisposed && _asset != null;

        public T Asset
        {
            get
            {
                if (_state == null || _state.IsDisposed)
                    throw new ObjectDisposedException($"AssetLease<{typeof(T).Name}>('{Address}')");
                return _asset;
            }
        }

        public AssetLease(string address, T asset, Action releaser)
        {
            Address = address ?? string.Empty;
            _asset = asset ?? throw new ArgumentNullException(nameof(asset));
            _releaser = releaser;
            _state = new LeaseState();
        }

        public void Dispose()
        {
            if (_state == null || _state.IsDisposed) return;
            _state.IsDisposed = true;
            _releaser?.Invoke();
        }

        private sealed class LeaseState { public bool IsDisposed; }
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface IAssetService
    {
        bool ContainsAddress(string address);
        UniTask<AssetLease<T>> LoadAsync<T>(string address, CancellationToken ct = default) where T : class;
        UniTask PreloadGroupAsync(string groupId, CancellationToken ct = default);
        UniTask UnloadUnusedAsync(CancellationToken ct = default);
    }

    [HcgfCapability(ProviderCardinality.Single)]
    public interface ISceneService
    {
        UniTask LoadSceneAsync(string location, SceneLoadMode mode = SceneLoadMode.Single, IProgress<float> progress = null, CancellationToken ct = default);
        UniTask UnloadSceneAsync(string location, CancellationToken ct = default);
        UniTask ShutdownAsync(CancellationToken ct = default);
    }

    public interface IPreloadService
    {
        void EnqueueTags(IReadOnlyList<string> tags);
        void Pause();
        void Resume();
    }
}
