using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Lifecycle
{
    public sealed class MemoryPressureService : IMemoryPressureService, IDisposable
    {
        private readonly IReadOnlyList<IMemoryPressureResponder> _responders;
        private readonly Action<Exception> _errorHandler;
        private bool _disposed;

        public MemoryPressureService(IEnumerable<IMemoryPressureResponder> responders = null, Action<Exception> errorHandler = null)
        {
            _responders = (responders ?? Array.Empty<IMemoryPressureResponder>())
                .Where(r => r != null)
                .OrderBy(r => r.Order)
                .ToArray();
            _errorHandler = errorHandler;
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.lowMemory += OnUnityLowMemory;
#endif
        }

        public async UniTask TrimMemoryAsync(int level, CancellationToken ct = default)
        {
            for (var i = 0; i < _responders.Count; i++)
            {
                if (_disposed || ct.IsCancellationRequested) return;
                try
                {
                    await _responders[i].TrimMemoryAsync(level, ct);
                }
                catch (Exception ex)
                {
                    if (_disposed || ct.IsCancellationRequested) return;
                    try { _errorHandler?.Invoke(ex); }
                    catch (Exception) { /* Continue trimming if diagnostics also fail. */ }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.lowMemory -= OnUnityLowMemory;
#endif
        }

#if UNITY_5_3_OR_NEWER
        private void OnUnityLowMemory() => TrimMemoryAsync(1).Forget();
#endif
    }
}
