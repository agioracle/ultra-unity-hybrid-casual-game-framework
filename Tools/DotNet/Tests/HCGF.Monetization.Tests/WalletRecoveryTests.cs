using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Economy;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Monetization.Tests
{
    internal static partial class Program
    {
        private static void Wallet_ReplayWaitsForDurableClaim()
        {
            using var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.wallet.test", "app", PlayerId.Parse("alice")), true);
            using var faults = new RuntimeSimulationFaultSource();
            var inventory = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            using var save = new ShardedSaveService(new InMemoryBucketStore(), session,
                new ISaveableModel[] { inventory, claims }, faults: faults);
            save.LoadForCurrentSession();
            using var wallet = new EconomyService(save, inventory, claims);
            var reward = RewardSpec.Local("coins", 10);
            const string key = "test:reward";
            faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                default, false, default, default, default, default, default, SimulatedStorageCommitMode.Indeterminate, default));
            Assert(wallet.Grant(reward, idempotencyKey: key).IsPendingRecovery &&
                wallet.Grant(reward, idempotencyKey: key).IsPendingRecovery && save.RecoveryRequired &&
                wallet.Get("coins") == 10, "Wallet acknowledged an unconfirmed claim");
            Assert(wallet.GrantIdempotent("coins", 10, false, "test", OperationId.Compose("test", "reward")).IsPendingRecovery,
                "Direct grant bypassed recovery");
            faults.ClearAll();
            Assert(wallet.Grant(reward, idempotencyKey: key).Succeeded && !save.RecoveryRequired,
                "Wallet did not recover the pending grant");
            save.LoadForCurrentSession();
            Assert(wallet.Grant(reward, idempotencyKey: key).Succeeded && wallet.Get("coins") == 10 &&
                save.GetSequence(SaveBucket.HotProgress) == 1, "Wallet duplicated or lost the grant across reload");
            using var missing = new EconomyService(save, inventory);
            Assert(!missing.Grant(reward, idempotencyKey: key).Succeeded && wallet.Get("coins") == 10,
                "Keyed grant bypassed the claim ledger");
        }
    }
}
