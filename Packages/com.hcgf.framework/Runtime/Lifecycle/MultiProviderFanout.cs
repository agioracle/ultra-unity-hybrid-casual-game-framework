using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.Runtime.Lifecycle
{
    /// <summary>
    /// Fault-isolated 1:N fanout helper for ProviderCardinality.Multiple capabilities
    /// (e.g., IAnalyticsSink, IMemoryPressureResponder). One failing provider never blocks siblings.
    /// </summary>
    public static class MultiProviderFanout
    {
        public static int InvokeEach<TProvider>(
            IReadOnlyList<TProvider> providers,
            Action<TProvider> action,
            Action<TProvider, Exception> onError = null) where TProvider : class
        {
            if (providers == null || action == null) return 0;
            var succeeded = 0;
            for (var i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                if (p == null) continue;
                try
                {
                    action(p);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    onError?.Invoke(p, ex);
                }
            }
            return succeeded;
        }

        public static async UniTask<int> InvokeEachAsync<TProvider>(
            IReadOnlyList<TProvider> providers,
            Func<TProvider, CancellationToken, UniTask> action,
            Action<TProvider, Exception> onError = null,
            CancellationToken ct = default) where TProvider : class
        {
            if (providers == null || action == null) return 0;
            var succeeded = 0;
            for (var i = 0; i < providers.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var p = providers[i];
                if (p == null) continue;
                try
                {
                    await action(p, ct);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    onError?.Invoke(p, ex);
                }
            }
            return succeeded;
        }
    }
}
