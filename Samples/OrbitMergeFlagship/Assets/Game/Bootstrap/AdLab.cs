using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Results;
using HCGF.Platform;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Debug;
using HCGF.Economy;
using HCGF.Kernel.Identity;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    // Only the development provider installer offers this factory. Never use live session services.
    internal sealed class AdLab : IAdLab
    {
        private readonly Func<Run> _factory;
        private Run _run;

        public AdLab(Func<Run> factory) => _factory = factory;
        public string Stats => _run?.Stats ?? "Simulation unavailable";
        public string Open()
        {
            Dispose();
            if (_factory == null) return "Requires development ad simulation";
            _run = _factory();
            return "Private wallet. Allow then try Lost and Retry.";
        }

        public async UniTask<string> TapAsync(int index, CancellationToken ct)
        {
            if (index == 15) return Open();
            var run = _run;
            if (run == null || ct.IsCancellationRequested) return null;
            var message = await run.TapAsync(index, ct);
            return _run == run ? message : null;
        }

        public void Dispose()
        {
            var run = _run;
            _run = null;
            run?.Dispose();
        }

        // Feed simulated SDK signals into the same completion gate used by both mini-game bridges.
        internal sealed class CallbackProbe : IAdMediationProvider, IBannerAdProvider
        {
            private readonly IAdMediationProvider _provider;
            public int Ignored { get; private set; }
            public CallbackProbe(IAdMediationProvider provider) => _provider = provider;
            public event Action<AdRevenueInfo> RevenueObserved
            {
                add => _provider.RevenueObserved += value;
                remove => _provider.RevenueObserved -= value;
            }

            public CapabilityReadiness CheckReadiness(string operation = null) => _provider.CheckReadiness(operation);
            public bool ShowBanner(string placement) => _provider is IBannerAdProvider b && b.ShowBanner(placement);
            public void HideBanner() => (_provider as IBannerAdProvider)?.HideBanner();
            public UniTask<OperationResult> ShowInterstitialAsync(string placement, CancellationToken ct = default)
                => _provider.ShowInterstitialAsync(placement, ct);

            public async UniTask<OperationResult> ShowRewardedAsync(string placement, OperationId id, CancellationToken ct = default)
            {
                var signal = await _provider.ShowRewardedAsync(placement, id, ct);
                using var callback = new AdCallback(OperationResult.PendingRecovery(new ErrorCode("ad_timeout"), id.Value), 350);
                if (!signal.IsPendingRecovery) callback.TrySetResult(signal);
                var first = await callback.Task;
                // Deliberately deliver a second, successful close even after cancel or timeout.
                if (!callback.TrySetResult(OperationResult.Completed(id.Value))) Ignored++;
                return first;
            }
        }

        internal sealed class Run : IDisposable
        {
            private readonly PlayerSessionService _owner;
            private readonly RuntimeSimulationFaultSource _faults;
            private readonly DualLedgerInventoryModel _items;
            private readonly FrozenQuoteLedgerModel _quotes;
            private readonly LocalClaimLedgerModel _claims;
            private readonly LocalConsentService _consent;
            private readonly EntitlementService _rights;
            private readonly AdPresentationCoordinator _presentation;
            private readonly BannerAdService _banner;
            private readonly RewardedAdService _rewarded;
            private bool _waiting;
            private bool _retired;
            private OperationId _last;
            private int _sequence, _events;

            public Run(PlayerSessionService owner, RuntimeSimulationFaultSource faults,
                DualLedgerInventoryModel items, FrozenQuoteLedgerModel quotes, LocalClaimLedgerModel claims,
                LocalConsentService consent, EntitlementService rights, AdPresentationCoordinator presentation,
                BannerAdService banner, RewardedAdService rewarded)
            {
                _owner = owner;
                _faults = faults;
                _items = items;
                _quotes = quotes;
                _claims = claims;
                _consent = consent;
                _rights = rights;
                _presentation = presentation;
                _banner = banner;
                _rewarded = rewarded;
                _presentation.Provider.RevenueObserved += Count;
            }

            private void Count(AdRevenueInfo info) => _events++;
            private long Coins => _items.GetTotal("coins");
            public string Stats => $"Coins {Coins}   Banner {(_banner.IsVisible ? "On" : "Off")}   Events {_events}   Consent {(_consent.AllowsThirdPartySdks ? "On" : "Off")}";

            public async UniTask<string> TapAsync(int index, CancellationToken ct)
            {
                if (_retired) return null;
                if (_waiting) return "Still waiting";
                switch (index)
                {
                    case 0: _consent.ApplyDecision(ConsentState.GrantedNonPersonalized); return "Lab consent on";
                    case 1: _consent.ApplyDecision(ConsentState.Denied); return "Lab consent off";
                    case 2: return _banner.TryShow() ? "Simulated banner shown" : "Banner blocked";
                    case 3: _banner.Hide(); return "Banner hidden";
                    case 11:
                        var quote = _last.IsValid ? _quotes.Find(_last.Value) : null;
                        return quote == null ? "No frozen quote" : $"Frozen {quote.Items[0].Amount}   {quote.State}";
                    case 12: return _rights.Grant("no_ads").Succeeded ? "NoAds granted locally" : "Grant failed";
                    case 10:
                        if (!_last.IsValid || !_claims.HasClaimed(_last)) return "Complete a reward first";
                        break;
                    case 13:
                        if (!_last.IsValid || _quotes.Find(_last.Value) == null || _claims.HasClaimed(_last))
                            return "Try Lost or Cancel first";
                        break;
                    default: _last = OperationId.Compose("adlab", (++_sequence).ToString()); break;
                }

                var outcome = index == 4 ? SimulatedAdOutcome.Cancel : index == 5 ? SimulatedAdOutcome.Failed :
                    index == 6 ? SimulatedAdOutcome.NoFill : SimulatedAdOutcome.Success;
                var callback = index == 7 ? SimulatedAdCallbackMode.Lost :
                    index == 9 ? SimulatedAdCallbackMode.Duplicate : SimulatedAdCallbackMode.Normal;
                _faults.SetSnapshot(new SimulationFaultSnapshot(index == 14, 0, false, false, false, 0,
                    default, false, outcome, callback, default, default, default, default, default));
                try
                {
                    long before = Coins;
                    var request = RewardedAdRequest.Single("lab", _last, "coins", index == 13 ? 999 : 10,
                        multiplierPercent: 200, extraAmount: 0);
                    _waiting = true;
                    var result = await _rewarded.ShowQuotedAsync(request, ct);
                    var ignored = ((CallbackProbe)_presentation.Provider).Ignored;
                    return result.Succeeded ? $"Paid +{Coins - before}   Ignored {ignored}" :
                        $"{result.Status}   {result.Reason}   Ignored {ignored}";
                }
                finally
                {
                    _waiting = false;
                    if (_retired) ReleaseSession();
                    else _faults.ClearAll();
                }
            }

            public void Dispose()
            {
                if (_retired) return;
                _retired = true;
                _banner.Dispose();
                _presentation.Provider.RevenueObserved -= Count;
                // A lost callback still has to persist Unconfirmed in this run's private save.
                if (!_waiting) ReleaseSession();
            }

            private void ReleaseSession()
            {
                _presentation.Dispose();
                _faults.Dispose();
                _owner.Dispose();
            }
        }
    }
}
