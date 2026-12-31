using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

namespace Game.Features.OrbitMerge
{
    public sealed class SummitPanel : IDisposable
    {
        public sealed class WeatherRule : IOpportunityEligibilityRule
        {
            public string RuleName => "Fog";
            public bool IsEligible(OpportunityContext ctx, OpportunityOption option, out string reason)
            {
                reason = "flare locked at camp 1";
                return ctx.OpportunityId != "summit" || ctx.PlayerLevel > 1 || option.Kind != OfferOptionKind.HardCurrency;
            }
        }

        public sealed class Expedition : IDisposable
        {
            internal readonly IEconomyQueryPort Wallet;
            internal readonly ILocalClaimLedger Claims;
            internal readonly IMonetizationOpportunityService Offers;
            internal readonly Action<int> ChangeMode;
            private readonly Action _close;
            public Expedition(IEconomyQueryPort wallet, ILocalClaimLedger claims,
                IMonetizationOpportunityService offers, Action<int> changeMode, Action close)
            {
                Wallet = wallet;
                Claims = claims;
                Offers = offers;
                ChangeMode = changeMode;
                _close = close;
            }
            public void Dispose() => _close();
        }

        private readonly Func<Expedition> _factory;
        private Expedition _run;
        private int _camp, _selected, _taken;
        private bool _busy;
        private int Ropes => (int)_run.Wallet.GetBalance("gear").Free;
        private int Flares => (int)_run.Wallet.GetBalance("gear").Paid;
        private long Height => _run.Wallet.GetTotal("height");
        public SummitPanel(Func<Expedition> factory) => _factory = factory;
        public string Stats => $"Height {Height}/{SummitRoutes.Target}   Rope {Ropes}   Flare {Flares}   Camps {_camp}/4";
        public string Open()
        {
            Dispose();
            _run = _factory();
            _supplyMode = 0;
            _preview = -1;
            _pending = false;
            _camp = _taken = 0;
            _selected = -1;
            return "Pick in cyan column, then Climb. Hint plans ahead.";
        }

        public int Cell(int index)
        {
            if (index >= 12) return index == 13 && _selected < 0 ? 0 : 1;
            if ((_taken & (1 << index)) != 0) return 3;
            if (index % 4 != _camp) return 0;
            return index == _selected ? 2 : 1;
        }

        private static OpportunityOption Route(int index)
        {
            var row = index / 4;
            var kind = row == 0 ? OfferOptionKind.Free :
                row == 1 ? OfferOptionKind.SoftCurrency : OfferOptionKind.HardCurrency;
            return new OpportunityOption("route_" + index, kind, "", RewardSpec.Local("height", SummitRoutes.Gain(index)),
                "gear", SummitRoutes.Cost(index), row == 2 ? SpendOrder.PaidOnly : SpendOrder.FreeOnly);
        }

        private int _supplyMode, _preview;
        private bool _pending;
        private static readonly OperationId SupplyClaim = OperationId.Compose("summit", "supply");
        private static readonly OpportunityOption[] Supplies =
        {
            new OpportunityOption("pack", OfferOptionKind.Free, "", RewardSpec.Local("gear", 1)),
            new OpportunityOption("video", OfferOptionKind.RewardedAd, "summit_video", RewardSpec.Local("gear", 2)),
            new OpportunityOption("store", OfferOptionKind.IapProduct, "gems_500", RewardSpec.PaidLocal("gems", 500))
        };

        private async UniTask<string> SupplyAsync(int index, CancellationToken ct)
        {
            var run = _run;
            if (run.ChangeMode == null) return "Needs development simulation.";
            if (_pending) return "Pending. Other supplies locked.";
            if (run.Claims.HasClaimed(SupplyClaim)) return "Supply already taken.";
            if (index == 16)
            {
                _preview = -1;
                _supplyMode = (_supplyMode + 1) % 3;
                run.ChangeMode(_supplyMode);
                return _supplyMode == 0 ? "Sim: ads denied, store disabled." :
                    _supplyMode == 1 ? "Sim: ad cancels, store declines." : "Sim: ad and store ready.";
            }
            int choice = index - 17;
            var options = run.Offers.Evaluate(new OpportunityRequest("supplies", _camp + 1), Supplies);
            var offer = options[choice];
            bool confirm = _preview == choice;
            _preview = -1;
            if (!offer.Eligible) return offer.Reason;
            if (!confirm)
            {
                _preview = choice;
                return choice == 0 ? "Tap Free again: +1 rope." : choice == 1 ?
                    "Tap Sim Ad again: +2 rope." : "Tap Sim Shop again: 500 gems to 3 rope.";
            }

            _busy = true;
            try
            {
                var result = await run.Offers.ExecuteAsync(offer.Option, SupplyClaim, ct);
                if (_run != run) return null;
                if (choice == 2 && result.Succeeded)
                {
                    // The store grants by order id. Only spend the verified paid balance, once.
                    var exchange = new OpportunityOption("supply_exchange", OfferOptionKind.HardCurrency, "",
                        RewardSpec.Local("gear", 3), "gems", 500, SpendOrder.PaidOnly);
                    _pending = true;
                    result = await run.Offers.ExecuteAsync(exchange, SupplyClaim, ct);
                    if (_run != run) return null;
                    _pending = !result.Succeeded;
                }
                if (result.IsPendingRecovery) _pending = true;
                if (_pending) return "Pending. Other supplies locked.";
                if (!result.Succeeded) return "Sim: " + result.Status;
                if (!run.Claims.HasClaimed(SupplyClaim)) return "Supply not committed.";
                _selected = -1;
                return $"Supply +{choice + 1} rope. Tap Hint.";
            }
            finally { _busy = false; }
        }

        public async UniTask<string> TapAsync(int index, CancellationToken ct)
        {
            if (_busy || index < 0 || index >= 20 || _run == null || ct.IsCancellationRequested) return null;
            if (index >= 16) return _camp == 4 ? Outcome() : await SupplyAsync(index, ct);
            _preview = -1;
            if (index == 15) return Open();
            if (index == 14) return "Rows: Walk / Rope / Flare. One per column.";
            if (_camp == 4) return Outcome();
            if (index < 12 && index % 4 != _camp) return "Choose the current camp";
            var run = _run;
            var options = run.Offers.Evaluate(new OpportunityRequest("summit", _camp + 1),
                new[] { Route(_camp), Route(_camp + 4), Route(_camp + 8) });
            if (index == 12)
            {
                int best = -1;
                for (int row = 0; row < 3; row++)
                {
                    if (!options[row].Eligible) continue;
                    int route = _camp + 4 * row;
                    int value = SummitRoutes.RouteValue(route, Ropes, Flares);
                    if (value <= best) continue;
                    best = value;
                    _selected = route;
                }
                return best < 0 ? "No route available" : $"Hint: best possible {Height + best}. Climb to confirm.";
            }
            int pick = index == 13 ? _selected : index;
            if (pick < 0) return "Pick a route first";
            var option = options[pick / 4];
            if (!option.Eligible)
            {
                _selected = -1;
                return option.Reason;
            }
            if (index != 13)
            {
                _selected = index;
                string cost = index < 4 ? "Walk free" : index < 8 ? $"Use {SummitRoutes.Cost(index)} rope" : "Use 1 flare";
                return $"{cost} for +{SummitRoutes.Gain(index)} height. Tap Climb.";
            }

            // Every route at this camp shares one persistent claim, including a free walk.
            var id = OperationId.Compose("summit.camp", _camp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (run.Claims.HasClaimed(id)) return "Camp already climbed";
            _busy = true;
            try
            {
                var result = await run.Offers.ExecuteAsync(option.Option, id, ct);
                if (run != _run) return null;
                if (!result.Succeeded) return result.Reason.ToString();
                _taken |= 1 << pick;
                _selected = -1;
                _camp++;
                return _camp == 4 ? Outcome() : $"Camp {_camp + 1}. Pick a route or tap Hint.";
            }
            finally { _busy = false; }
        }

        private string Outcome() => Height >= SummitRoutes.Target ? "Summit reached! Retry for a new climb." : "Short of summit. Retry and save gear.";
        public void Dispose()
        {
            _run?.Dispose();
            _run = null;
        }
    }
}
