#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HCGF.Runtime.Assets
{
    /// <summary>
    /// Automatically releases attached AssetLease handles when the owning GameObject is destroyed,
    /// eliminating dangling asset reference leaks on scene or prefab teardown.
    /// </summary>
    [ExecuteAlways]
    public sealed class AssetReleaseOnDestroy : MonoBehaviour
    {
        private readonly List<IDisposable> _leases = new List<IDisposable>(2);
        private bool _destroyed;

        public int AttachedLeaseCount => _leases.Count;

        public void Attach(IDisposable lease)
        {
            if (lease == null) return;
            if (_destroyed)
            {
                lease.Dispose();
                return;
            }
            _leases.Add(lease);
        }

        public static AssetReleaseOnDestroy Bind(GameObject target, IDisposable lease)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var comp = target.GetComponent<AssetReleaseOnDestroy>();
            if (comp == null) comp = target.AddComponent<AssetReleaseOnDestroy>();
            comp.Attach(lease);
            return comp;
        }

        private void OnDestroy()
        {
            _destroyed = true;
            for (var i = _leases.Count - 1; i >= 0; i--)
                _leases[i]?.Dispose();
            _leases.Clear();
        }
    }
}
#endif
