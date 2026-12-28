using System;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

namespace Game.Features.OrbitMerge
{
    public interface ILiveOps
    {
        int Progress { get; }
        int Points { get; }
        int Season { get; }
        long Score { get; }
        int Days { get; }
        int Gifts { get; }
        string Phase(TimeRange range, long grace);
        OperationResult Check(OperationId id);
        OperationResult Quest(OperationId id);
        OperationResult Gift(TimeRange day, OperationId id);
        OperationResult Tier(bool premium, OperationId id);
        OperationResult Prize(TimeRange range, long grace, OperationId id);
        OperationResult AddQuest();
        OperationResult AddPoints();
        OperationResult AddScore(TimeRange range);
    }

    public sealed class LiveOpsPanel
    {
        internal static readonly string[] Labels =
        {
            "Daily", "Quest", "Pass", "Gift",
            "+Run", "Prize", "VIP", "Stats",
            "Early", "Open", "Grace", "End",
            "Free", "Swap", "Bag", "Snake"
        };
        private const long DayMs = 86400000;
        private const long Grace = 600000;
        private readonly ILiveOps _ops;
        private readonly IClock _clock;
        private readonly IEconomyQueryPort _wallet;
        private readonly ILocalClaimLedger _ledger;
        private readonly IMonetizationOpportunityService _offers;
        private readonly bool _allowDevMutators;
        private TimeRange _window;
        private bool _busy;

        public LiveOpsPanel(ILiveOps ops, IClock clock, IEconomyQueryPort wallet,
            ILocalClaimLedger ledger, IMonetizationOpportunityService offers,
            bool allowDevMutators = true)
        {
            _ops = ops;
            _clock = clock;
            _wallet = wallet;
            _ledger = ledger;
            _offers = offers;
            _allowDevMutators = allowDevMutators;
            SetWindow(9);
        }

        // Change the sample event window only. Never modify the device or shared clock.
        private void SetWindow(int index)
        {
            var now = _clock.UtcNowMilliseconds;
            var end = now + (index == 8 ? 2 * DayMs : index == 9 ? DayMs / 2 : index == 10 ? -1 : -DayMs);
            _window = new TimeRange(end - DayMs, end);
        }

        public string Stats => $"Coins {_wallet.GetTotal("coins")}   Quest {_ops.Progress}/2   XP {_ops.Points}   Event {_ops.Score} {_ops.Phase(_window, Grace)}";
        public string RecordRun()
        {
            // These are independent template writes. Report partial progress, never replay all on failure.
            var quest = _ops.AddQuest();
            var pass = _ops.AddPoints();
            var score = _ops.AddScore(_window);
            return $"Quest {(quest.Succeeded ? "+1" : "failed")}   XP {(pass.Succeeded ? "+50" : "failed")}   Event {(score.Succeeded ? "+1" : score.Reason.ToString())}";
        }

        public async UniTask<string> TapAsync(int cell, CancellationToken ct)
        {
            if (_busy) return "Finishing previous action";
            if (cell < 0 || cell >= Labels.Length) return "Unknown action";
            if (cell >= 8 && cell <= 11)
            {
                if (!_allowDevMutators) return "Development build only";
                SetWindow(cell);
                return "Event window: " + _ops.Phase(_window, Grace);
            }
            if (cell == 4) return _allowDevMutators ? RecordRun() : "Development build only";
            if (cell == 7) return $"Check-ins {_ops.Days}   Gifts today {_ops.Gifts}   Season {_ops.Season}";
            if (cell == 14) return $"Coins {_wallet.GetTotal("coins")}   Energy {_wallet.GetTotal("energy")}";
            if (cell == 15) return "Select Snake from Live Ops.";

            var day = _clock.UtcNowMilliseconds / DayMs;
            var period = cell == 2 || cell == 6 ? _ops.Season : cell == 5 ? 1 : day;
            var id = OperationId.Compose("orbit.live." + Labels[cell], period.ToString(CultureInfo.InvariantCulture));
            if (_ledger.HasClaimed(id)) return Labels[cell] + " already claimed";

            _busy = true;
            try
            {
                ct.ThrowIfCancellationRequested();
                OperationResult result;
                switch (cell)
                {
                    case 0: result = _ops.Check(id); break;
                    case 1: result = _ops.Quest(id); break;
                    case 2: result = _ops.Tier(false, id); break;
                    case 3: result = _ops.Gift(new TimeRange(day * DayMs, (day + 1) * DayMs), id); break;
                    case 5: result = _ops.Prize(_window, Grace, id); break;
                    case 6: result = _ops.Tier(true, id); break;
                    default:
                        var option = cell == 12
                            ? new OpportunityOption("free", OfferOptionKind.Free, "", RewardSpec.Local("energy", 1))
                            : new OpportunityOption("swap", OfferOptionKind.SoftCurrency, "", RewardSpec.Local("energy", 2),
                                "coins", 10, SpendOrder.FreeOnly);
                        var evaluation = _offers.Evaluate(new OpportunityRequest("orbit.energy"), new[] { option })[0];
                        if (!evaluation.Eligible) return evaluation.Reason;
                        result = await _offers.ExecuteAsync(option, id, ct);
                        break;
                }
                return result.Succeeded ? Labels[cell] + " claimed" : result.Reason.ToString();
            }
            finally { _busy = false; }
        }
    }
}
