using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.Contracts.Privacy
{
    public enum ConsentState : byte
    {
        Unknown = 0,
        GrantedPersonalized = 1,
        GrantedNonPersonalized = 2,
        Denied = 3
    }

    // When true, the current restriction is in force but a durable decision is not confirmed.
    public interface IConsentPersistenceStatus
    {
        bool HasUnsavedDecision { get; }
        // Advances on each new grant after Unknown or Denied. Persist with the decision.
        long GrantEpoch { get; }
    }

    // Optional notification for long-lived displays that must close on withdrawal.
    public interface IConsentChangeSource
    {
        event System.Action ConsentChanged;
    }

    /// <summary>
    /// Fail-closed privacy compliance gate (GDPR / CCPA / ATT / PIPL) shared by
    /// StagedBootPipeline, Analytics, Attribution, Ads, and IAP.
    /// </summary>
    public interface IConsentService
    {
        ConsentState CurrentState { get; }
        bool AllowsThirdPartySdks { get; }
        void ApplyDecision(ConsentState state);
        UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default);
    }
}
