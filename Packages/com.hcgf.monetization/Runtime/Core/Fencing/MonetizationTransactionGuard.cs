using System.Threading;
using HCGF.Contracts.Lifecycle;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Monetization.Core.Fencing
{
    /// <summary>
    /// Shared monetization transaction guard enforcing:
    /// 1. Detachment from caller UI CancellationToken onto LifecycleScopeRegistry.TransactionScope.
    /// 2. Snapshot-based player session ownership fencing across async boundaries.
    /// </summary>
    public sealed class MonetizationTransactionGuard
    {
        private readonly LifecycleScopeRegistry _scopes;
        private readonly IPlayerSession _session;

        public MonetizationTransactionGuard(LifecycleScopeRegistry scopes = null, IPlayerSession session = null)
        {
            _scopes = scopes;
            _session = session;
        }

        public CancellationToken TransactionToken => _scopes?.TransactionScope?.Token ?? CancellationToken.None;
        public bool TracksSession => _session != null;
        public PlayerSessionSnapshot CaptureOwner() => _session != null ? _session.Current : default;
        public bool IsOwnerStillCurrent(in PlayerSessionSnapshot snapshot) => _session == null || _session.IsCurrent(snapshot);
    }
}
