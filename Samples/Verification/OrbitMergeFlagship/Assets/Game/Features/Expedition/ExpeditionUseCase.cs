using System;
using Game.Core;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Time;
using Snapshot = Game.Features.Expedition.ExpeditionProgress.Snapshot;

namespace Game.Features.Expedition
{
    public sealed class ExpeditionUseCase
    {
        private readonly ExpeditionProgress _progress;
        private readonly IClock _clock;
        private readonly ISaveService _save;
        private readonly IRewardFulfillmentPort _grant;
        private readonly IEconomyExchangePort _shop;
        private readonly IEconomyQueryPort _wallet;
        private const long RecoveryMs = 60000;
        internal const string Resting = "Resting. Try again in a minute.";
        private const string ArmorItem = "forge.armor";

        public ExpeditionUseCase(ExpeditionProgress progress, IClock clock, ISaveService save,
            IRewardFulfillmentPort grant, IEconomyExchangePort shop, IEconomyQueryPort wallet)
        {
            _progress = progress;
            _clock = clock;
            _save = save;
            _grant = grant;
            _shop = shop;
            _wallet = wallet;
        }

        public long Armor => _wallet.GetTotal(ArmorItem);
        public long Coins => _wallet.GetBalance("coins").Free;

        internal Snapshot Read()
        {
            var s = _progress.Current;
            long now = _clock.UtcNowMilliseconds;
            long day = now / 86400000 + 1;
            if (day > s.Day)
            {
                s.Day = day;
                s.DailyWins = 0;
            }
            long ticks = Math.Min(s.Spent, Math.Max(0, now - s.Anchor) / RecoveryMs);
            s.Spent -= (int)ticks;
            s.Anchor = s.Spent == 0 ? now : s.Anchor + ticks * RecoveryMs;
            return s;
        }

        internal const string Pending = "Save pending. Retry after storage recovers.";
        internal string Recover()
        {
            if (!_save.RecoveryRequired) return null;
            _save.RetryPendingRecovery();
            return _save.RecoveryRequired ? Pending : "Save recovered. Ready to play.";
        }

        public string Start()
        {
            if (Recover() is string notice) return notice;
            var s = Read();
            if (s.Active) return "Battle in progress";
            if (s.Spent >= 3) return Resting;
            s.Spent++;
            s.Moves = 0;
            s.Battle = new ForgeRound(s.Stage).State;
            s.Battle.Health += (int)Armor * 2;
            return Commit(s, "Choose three moves before each attack");
        }

        public string Move(ForgeMove move)
        {
            if (Recover() is string notice) return notice;
            var s = Read();
            if (!s.Active) return "Start a battle first";
            var round = new ForgeRound(s.Stage);
            round.Restore(s.Battle);
            if (!round.TryApply(move)) return "Charge first";
            if (++s.Moves == 3)
            {
                round.Retaliate();
                s.Moves = 0;
            }
            s.Battle = round.State;
            if (!round.Finished) return Commit(s, "Your move");
            s.Moves = 0;
            if (!round.Won) return Commit(s, "Defeat. Shield before the attack!");
            int reward = 20 * s.Stage;
            s.Wins++;
            s.DailyWins = Math.Min(2, s.DailyWins + 1);
            return Commit(s, $"Victory! +{reward} coins", reward, "forge.win", s.Wins);
        }

        public string Claim()
        {
            if (Recover() is string notice) return notice;
            var s = Read();
            if (s.DailyWins < 2 || s.ClaimedDay >= s.Day) return "No chest available";
            s.ClaimedDay = s.Day;
            return Commit(s, "Daily chest! +50 coins", 50, "forge.daily", s.Day);
        }

        public string Upgrade()
        {
            if (Recover() is string notice) return notice;
            if (Read().Active || Armor >= 3) return "Shop closed";
            var result = _shop.TryAtomicExchange(new[] { new ItemAmount("coins", 20) },
                SpendOrder.FreeOnly, RewardSpec.Local(ArmorItem, 1), "forge.shop",
                OperationId.Compose("forge.armor", (Armor + 1).ToString()));
            return result.Succeeded ? "Armor upgraded! +2 starting HP" : "Shop: " + result.Status;
        }

        private string Commit(Snapshot s, string message, int coins = 0, string source = null, long id = 0)
        {
            using var batch = _save.BeginBatch(SaveBucket.HotProgress);
            _progress.Store(batch, s);
            if (coins > 0 && !_grant.PrepareGrantLocal(batch, RewardSpec.Local("coins", coins),
                source, OperationId.Compose(source, id.ToString())).Succeeded) return "Reward failed";
            var result = _save.Commit(batch);
            if (result.Status == SaveCommitStatus.Indeterminate)
                return Recover() == Pending ? Pending : message;
            return result.Succeeded ? message : "Save failed. Check storage.";
        }
    }
}
