using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Kernel.Time;

namespace HCGF.Contracts.Time
{
    public enum ClockTrustState : byte
    {
        LocalUnverified = 0,
        ServerAnchored = 1,
        RollbackDetected = 2
    }

    public interface ITrustedClock : IClock
    {
        ClockTrustState TrustState { get; }
        long LastServerAnchorUtcMs { get; }
        UniTask<bool> RefreshServerAnchorAsync(CancellationToken ct = default);
    }
}
