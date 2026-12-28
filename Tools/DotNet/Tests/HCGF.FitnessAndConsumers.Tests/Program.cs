using HCGF.Kernel.Random;
using HCGF.Kernel.Math;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Acme.BattlePass;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Config;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using Game.Features.BattlePass;
using Game.Features.CheckIn;
using Game.Features.LimitedEvent;
using Game.Features.Offer;
using Game.Features.Quest;
using HCGF.Algorithms.UtilityAI;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Economy;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Monetization.Purchases.Services;
using HCGF.Online.CloudSave;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Commands;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Upgrade;

namespace HCGF.FitnessAndConsumers.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(GameplayKit_UtilityAI_ShortCircuit_ExceptionRetry_And_ZeroGc1000Ticks), GameplayKit_UtilityAI_ShortCircuit_ExceptionRetry_And_ZeroGc1000Ticks);
            Run(nameof(GameplayKit_Rewind_Preview_Commit_Cancel_Branch_And_ZeroGc1000Cycles), GameplayKit_Rewind_Preview_Commit_Cancel_Branch_And_ZeroGc1000Cycles);
            Run(nameof(GameplayKit_RewindSeekBranch_And_UndoRedoHistory), GameplayKit_RewindSeekBranch_And_UndoRedoHistory);
            Run(nameof(Kernel_SnapshotReplay_And_Saturation), Kernel_SnapshotReplay_And_Saturation);
            Run(nameof(LiveOps_SixRetainedKits_EndToEnd_And_AntiReplay), LiveOps_SixRetainedKits_EndToEnd_And_AntiReplay);
            Run(nameof(ScenarioC_RealMergeAndIdleGenres_ShareSameCommerceEconomyLiveOpsRuntime), ScenarioC_RealMergeAndIdleGenres_ShareSameCommerceEconomyLiveOpsRuntime);
            Run(nameof(ScenarioD_ThirdPartyAcmeBattlePass_RuntimeIntegration_ZeroFrameworkChanges), ScenarioD_ThirdPartyAcmeBattlePass_RuntimeIntegration_ZeroFrameworkChanges);
            Run(nameof(StandaloneSample_OrbitMergeBoard_RewindAndScoringInvariants), StandaloneSample_OrbitMergeBoard_RewindAndScoringInvariants);
            Run(nameof(Performance_ShardedSaveP95P99_RealDiskFileBucketStore), Performance_ShardedSaveP95P99_RealDiskFileBucketStore);
            Run(nameof(WindowCloseDoesNotCancelCommercialTransaction), WindowCloseDoesNotCancelCommercialTransaction);
            Run(nameof(PurchaseAckFailureRetry_NeverReVerifiesOrDoubleGrants), PurchaseAckFailureRetry_NeverReVerifiesOrDoubleGrants);
            Run(nameof(CloudSyncAuthorityModes_And_LocalGuestMigration), CloudSyncAuthorityModes_And_LocalGuestMigration);
            Run(nameof(ConfigPipeline_RefField_TypeValidation_And_RemoteConfigFaults), ConfigPipeline_RefField_TypeValidation_And_RemoteConfigFaults);
            Run(nameof(ToolingCore_PreservesProfile_ConditionalIf_And_Upgrade), ToolingCore_PreservesProfile_ConditionalIf_And_Upgrade);
            Run(nameof(ReconcilerOver64_RestartCooldown_OwnerFence_PoisonPill_And_ToolingJsonBraces), ReconcilerOver64_RestartCooldown_OwnerFence_PoisonPill_And_ToolingJsonBraces);

            Console.WriteLine($"HCGF Fitness, Consumers & Hardening Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private struct AiCtx { public float Threat; public int Chosen; }
        private sealed class ThreatCond : IUtilityConsideration<AiCtx> { public float Evaluate(in AiCtx c) => c.Threat; }
        private sealed class NaNCond : IUtilityConsideration<AiCtx> { public float Evaluate(in AiCtx c) => float.NaN; }
        private sealed class ThrowingAct : IUtilityAction<AiCtx>
        {
            public string Id => "broken";
            public float Weight => 10f;
            public IUtilityConsideration<AiCtx>[] Considerations { get; } = { new ThreatCond() };
            public void Enter(ref AiCtx c) => throw new InvalidOperationException("enter_fail");
            public void Tick(ref AiCtx c, float dt) { }
            public void Exit(ref AiCtx c) { }
        }
        private sealed class SafeAct : IUtilityAction<AiCtx>
        {
            public string Id { get; }
            public float Weight { get; }
            public IUtilityConsideration<AiCtx>[] Considerations { get; }
            private readonly int _code;
            public SafeAct(string id, int code, float w, IUtilityConsideration<AiCtx>[] cs) { Id = id; _code = code; Weight = w; Considerations = cs; }
            public void Enter(ref AiCtx c) => c.Chosen = _code;
            public void Tick(ref AiCtx c, float dt) => c.Chosen = _code;
            public void Exit(ref AiCtx c) { }
        }

        private static void GameplayKit_UtilityAI_ShortCircuit_ExceptionRetry_And_ZeroGc1000Ticks()
        {
            var nanAct = new SafeAct("nan", 9, 1f, new IUtilityConsideration<AiCtx>[] { new NaNCond() });
            var ctx = new AiCtx { Threat = 0.8f };
            Assert(UtilityAiAgent<AiCtx>.ScoreAction(nanAct, in ctx) == 0f, "NaN consideration must short-circuit to 0");

            var agent = new UtilityAiAgent<AiCtx>(new IUtilityAction<AiCtx>[]
            {
                new ThrowingAct(),
                new SafeAct("fallback", 7, 1f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() })
            });
            agent.Tick(ref ctx, 0.016f);
            Assert(agent.EnterExceptionCount == 1 && ctx.Chosen == 7 && agent.CurrentAction.Id == "fallback", "Enter() exception fallback failed");

            var steady = new UtilityAiAgent<AiCtx>(new IUtilityAction<AiCtx>[]
            {
                new SafeAct("a", 1, 1f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() }),
                new SafeAct("b", 2, 0.5f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() })
            });
            steady.Tick(ref ctx, 0.016f);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
                steady.Tick(ref ctx, 0.016f);
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"    [BENCH] UtilityAI 1,000 steady-state ticks allocated: {alloc} bytes");
            Assert(alloc == 0, $"UtilityAI steady-state allocated {alloc} bytes!");
        }

        private struct RewindState { public int Tick; public int X; }

        private static void GameplayKit_Rewind_Preview_Commit_Cancel_Branch_And_ZeroGc1000Cycles()
        {
            var buf = new RewindBuffer<RewindState>(16);
            buf.Record(new RewindState { Tick = 1, X = 10 });
            buf.Record(new RewindState { Tick = 2, X = 20 });
            buf.Record(new RewindState { Tick = 3, X = 30 });

            Assert(buf.TryStepBackPreview(out var p1) && p1.Tick == 2, "Preview step 1 failed");
            Assert(buf.CancelPreview(out var latest) && latest.Tick == 3 && !buf.IsPreviewing, "CancelPreview failed");

            Assert(buf.TryStepBackPreview(out _) && buf.TryStepBackPreview(out var p2) && p2.Tick == 1, "Preview step 2 failed");
            buf.Record(new RewindState { Tick = 4, X = 99 });
            Assert(buf.Count == 2 && buf.TryPeekLatest(out var branched) && branched.Tick == 4, "Timeline branch failed");

            buf.Record(new RewindState { Tick = 5, X = 100 });
            Assert(buf.TryStepBackPreview(out var preCommit) && preCommit.Tick == 4, "Pre-commit preview failed");
            Assert(buf.CommitPreview(out var committed) && committed.Tick == 4 && buf.Count == 2, "CommitPreview failed");

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                var st = new RewindState { Tick = i, X = i * 2 };
                buf.Record(in st);
                buf.TryUndo(out _);
            }
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"    [BENCH] RewindBuffer 1,000 record/undo cycles allocated: {alloc} bytes");
            Assert(alloc == 0, $"RewindBuffer allocated {alloc} bytes!");
        }

        private sealed class BoardCellCommand : IUndoableCommand
        {
            private readonly int[] _board;
            private readonly int _index;
            private readonly int _prev;
            private readonly int _next;

            public BoardCellCommand(int[] board, int index, int next)
            {
                _board = board;
                _index = index;
                _prev = board[index];
                _next = next;
            }

            public void Execute() => _board[_index] = _next;
            public void Undo() => _board[_index] = _prev;
        }

        private static void GameplayKit_RewindSeekBranch_And_UndoRedoHistory()
        {
            // 1. RewindBuffer.Seek + Branch + 0 GC
            var buf = new RewindBuffer<RewindState>(8);
            for (var i = 1; i <= 5; i++)
                buf.Record(new RewindState { Tick = i, X = i * 10 });

            var branch0 = buf.Branch;
            Assert(buf.Seek(3, out var s3) && s3.Tick == 2 && buf.IsPreviewing && buf.PreviewStepsBack == 3, "Seek(3) failed");
            Assert(!buf.Seek(5, out _) && !buf.Seek(-1, out _), "Out-of-range Seek must return false");

            // Branch-on-record from Seek position increments Branch and truncates future frames
            buf.Record(new RewindState { Tick = 99, X = 990 });
            Assert(buf.Branch == branch0 + 1 && buf.Count == 3 && buf.TryPeekLatest(out var tip) && tip.Tick == 99,
                $"Branch-on-record after Seek failed: branch={buf.Branch}, count={buf.Count}");

            // CommitPreview from Seek increments Branch
            Assert(buf.Seek(1, out var s1) && s1.Tick == 2, "Seek(1) failed");
            Assert(buf.CommitPreview(out var committed) && committed.Tick == 2 && buf.Branch == branch0 + 2, "CommitPreview branch failed");

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                var st = new RewindState { Tick = i, X = i };
                buf.Record(in st);
                buf.Seek(0, out _);
                buf.CancelPreview(out _);
            }
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert(alloc == 0, $"RewindBuffer.Seek allocated {alloc} bytes!");

            // 2. CommandHistory bounded ring + branch-on-execute + Changed event
            var board = new int[4];
            var history = new CommandHistory(capacity: 3);
            var changes = 0;
            history.Changed += () => changes++;

            history.Execute(new BoardCellCommand(board, 0, 10));
            history.Execute(new BoardCellCommand(board, 1, 20));
            history.Execute(new BoardCellCommand(board, 2, 30));
            history.Execute(new BoardCellCommand(board, 3, 40)); // evicts oldest (cell 0)
            Assert(history.UndoCount == 3 && !history.CanRedo && board[3] == 40, "Bounded UndoRedoHistory capacity failed");

            Assert(history.Undo() && board[3] == 0 && history.CanRedo && history.RedoCount == 1, "Undo failed");
            Assert(history.Redo() && board[3] == 40 && !history.CanRedo, "Redo failed");

            var histBranch = history.Branch;
            Assert(history.Undo() && history.Undo() && board[2] == 0 && history.RedoCount == 2, "Double undo failed");
            history.Execute(new BoardCellCommand(board, 2, 77)); // branches timeline, clears redo stack
            Assert(!history.CanRedo && history.Branch == histBranch + 1 && board[2] == 77 && changes > 0,
                "UndoRedoHistory branch-on-execute failed");

            history.Clear();
            Assert(!history.CanUndo && !history.CanRedo, "Clear failed");
        }

        private static void Kernel_SnapshotReplay_And_Saturation()
        {
            var a = new DeterministicRng(42);
            var b = new DeterministicRng(42);
            for (int i = 0; i < 128; i++) Assert(a.NextUInt64() == b.NextUInt64(), "seed drift");
            var draw = a.NextDouble01();
            Assert(draw >= 0 && draw < 1 && draw == b.NextDouble01(), "unit interval draw");
            var bytes = new SaveByteBufferWriter();
            bytes.GetMemory(256).Span[0] = 42;
            bytes.Advance(1);
            Assert(bytes.WrittenSpan.Length == 1 && bytes.WrittenSpan[0] == 42, "buffer growth");
            var saved = a.Capture();
            var expected = a.NextInt(-100, 100);
            a.Restore(saved);
            Assert(a.NextInt(-100, 100) == expected && new DeterministicRng(saved).NextInt(-100, 100) == expected, "snapshot drift");
            a.Restore(default);
            Assert(a.Capture() != default && a.NextUInt64() == new DeterministicRng(default(RngSnapshot)).NextUInt64(), "invalid zero snapshot fallback");
            var before = a.Capture();
            try { a.NextInt(4, 4); throw new Exception("invalid bounds accepted"); }
            catch (ArgumentOutOfRangeException) { Assert(before == a.Capture(), "rejected draw consumed entropy"); }
            Assert(SafeMath.SaturatingAdd(long.MaxValue - 1, 2) == long.MaxValue &&
                   SafeMath.SaturatingAdd(long.MinValue + 1, -2) == long.MinValue &&
                   SafeMath.SaturatingAdd(long.MaxValue, long.MinValue) == -1, "signed saturation");
        }

        private static void LiveOps_SixRetainedKits_EndToEnd_And_AntiReplay()
        {
            var clock = new ManualClock(86_400_000L * 30, 1000);
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("liveops_p1")), true);

            var claims = LocalClaimLedgerModel.CreateWithCapacity(32);
            var inv = new DualLedgerInventoryModel();
            var ciM = new CheckInSaveModel();
            var qM = new QuestSaveModel();
            var oM = new OfferSaveModel();
            var bpM = new OfficialBattlePassModel();
            var evM = new LimitedEventSaveModel();

            var save = new ShardedSaveService(store, session, new ISaveableModel[]
            {
                claims, inv, ciM, qM, oM, bpM, evM
            });
            save.LoadForCurrentSession();
            var fulfill = new EconomyFulfillmentPort(inv, clock);

            using (var batch = save.BeginBatch(SaveBucket.HotProgress))
            {
                for (int i = 0; i <= 32; i++)
                    Assert(claims.TryReserveOnce(batch, OperationId.Compose("demo", i.ToString())), "reserve");
                Assert(save.Commit(batch).Succeeded, "claim batch");
            }
            Assert(claims.Count == 32 && !claims.HasClaimed(OperationId.Compose("demo", "0")) &&
                   claims.HasClaimed(OperationId.Compose("demo", "32")), "bounded claims");

            // 1. CheckIn + retroactive Make-Up (blocks future days, allows strictly past missed days, never skips unclaimed days!)
            var checkIn = new CheckInService(ciM, save, claims, clock, fulfill);
            Assert(checkIn.ClaimToday(RewardSpec.Local("coins", 10), OperationId.Compose("ci", "1")).Succeeded, "CheckIn day 1 failed");
            Assert(checkIn.ClaimToday(RewardSpec.Local("coins", 10), OperationId.Compose("ci", "1")).Succeeded &&
                   !checkIn.ClaimToday(RewardSpec.Local("coins", 10), OperationId.Compose("ci", "again")).Succeeded &&
                   inv.GetTotal("coins") == 10, "check-in replay");
            Assert(!checkIn.ClaimMakeUpDay(3, RewardSpec.Local("coins", 30), OperationId.Compose("ci", "mu_future")).Succeeded, "CheckIn MakeUp MUST reject future day 3 on day 1!");
            clock.AdvanceMilliseconds(86_400_000L * 3); // jump to day 4 of cycle -> day 2 & 3 are past missed days
            Assert(checkIn.ClaimMakeUpDay(3, RewardSpec.Local("coins", 20), OperationId.Compose("ci", "mu3")).Succeeded && checkIn.IsDayClaimed(3) && checkIn.ClaimedDays == 2,
                "CheckIn MakeUp for past missed day 3 should set ClaimedDays=2 (true claimed count)");
            Assert(checkIn.ClaimToday(RewardSpec.Local("coins", 30), OperationId.Compose("ci", "2")).Succeeded && checkIn.IsDayClaimed(2) && checkIn.ClaimedDays == 3,
                "Next ClaimToday after out-of-order MakeUp must claim day 2 and advance ClaimedDays to 3 without regressing!");
            // Verify schema version / truncated read safety on LiveOps SaveModels
            var corruptCheckIn = new CheckInSaveModel();
            corruptCheckIn.Deserialize(new byte[] { 1, 2, 3 }, 1);
            Assert(corruptCheckIn.ClaimedDays == 0 && corruptCheckIn.LastClaimDayIndex == -1, "Truncated CheckIn payload must reset to default");
            corruptCheckIn.Deserialize(new byte[28], 99);
            Assert(corruptCheckIn.ClaimedDays == 0, "Unknown schemaVersion CheckIn payload must reset to default");

            // 2. Quest daily reset
            var quest = new QuestService(qM, save, claims, fulfill, clock);
            quest.AddProgress("daily_win", 3, QuestPeriod.Daily);
            Assert(quest.Claim("daily_win", 3, RewardSpec.Local("coins", 20), OperationId.Compose("q", "d1"), QuestPeriod.Daily).Succeeded, "Quest claim failed");
            save.LoadForCurrentSession();
            foreach (var key in new[] { "d1", "again" })
                Assert(quest.Claim("daily_win", 3, RewardSpec.Local("coins", 20), OperationId.Compose("q", key), QuestPeriod.Daily).Succeeded &&
                       inv.GetTotal("coins") == 80, "quest replay after reload");
            clock.AdvanceMilliseconds(86_400_000L);
            Assert(quest.GetProgress("daily_win", QuestPeriod.Daily) == 0 && !quest.IsClaimed("daily_win", QuestPeriod.Daily), "Quest daily reset failed");
            quest.AddProgress("daily_win", int.MaxValue, QuestPeriod.Daily);
            quest.AddProgress("daily_win", 1, QuestPeriod.Daily);
            Assert(quest.GetProgress("daily_win", QuestPeriod.Daily) == int.MaxValue, "quest counter overflow");

            // 3. Offer with eligibility + periodic cap reset
            var offer = new OfferService(oM, save, claims, clock, fulfill);
            var win = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 86_400_000L * 5);
            Assert(!offer.IsOfferAvailable("vip_pack", win, 1, eligibility: () => false), "Offer eligibility predicate ignored");
            Assert(offer.RedeemOffer("vip_pack", win, 1, RewardSpec.Local("coins", 50), OperationId.Compose("off", "1"), () => true, resetPeriodDays: 1).Succeeded, "Offer redeem failed");
            Assert(!offer.IsOfferAvailable("vip_pack", win, 1, () => true, resetPeriodDays: 1), "Offer cap not enforced");
            Assert(offer.RedeemOffer("vip_pack", win, 1, RewardSpec.Local("coins", 50), OperationId.Compose("off", "1"), () => true, resetPeriodDays: 1).Succeeded &&
                   !offer.RedeemOffer("vip_pack", win, 1, RewardSpec.Local("coins", 50), OperationId.Compose("off", "again"), () => true, resetPeriodDays: 1).Succeeded &&
                   inv.GetTotal("coins") == 130, "offer replay");
            clock.AdvanceMilliseconds(86_400_000L);
            Assert(offer.IsOfferAvailable("vip_pack", win, 1, () => true, resetPeriodDays: 1), "offer cap reset");

            // 4. BattlePass + season-scoped entitlement sync + season rotation
            var bp = new OfficialBattlePassService(bpM, save, claims, fulfill);
            bp.AddPoints(150);
            Assert(bp.SyncPremiumWithEntitlement(id => id == "battlepass_premium_s1").Succeeded && bp.PremiumUnlocked, "Season-scoped BP entitlement sync failed");
            Assert(bp.ClaimTier(1, true, RewardSpec.Local("gems", 10), OperationId.Compose("bp", "s1t1")).Succeeded, "BP premium claim failed");
            foreach (var key in new[] { "s1t1", "again" })
                Assert(bp.ClaimTier(1, true, RewardSpec.Local("gems", 10), OperationId.Compose("bp", key)).Succeeded &&
                       inv.GetTotal("gems") == 10, "premium replay");
            bp.AddPoints(int.MaxValue);
            Assert(bp.Points == int.MaxValue, "pass points overflow");
            Assert(bp.RotateSeason(2).Succeeded && bp.SeasonId == 2 && !bp.PremiumUnlocked && bp.Points == 0, "BP season rotate failed");

            // 5. LimitedEvent ANTI-REPLAY even with a brand-new OperationId!
            var ev = new LimitedEventService(evM, save, claims, clock, fulfill);
            var evWin = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 10_000);
            ev.RecordScore("summer_cup", evWin, 500);
            var coinsBefore = inv.GetTotal("coins");
            Assert(ev.ClaimMilestone("summer_cup", evWin, 5000, 300, RewardSpec.Local("coins", 100), OperationId.Compose("ev", "first")).Succeeded, "Event claim 1 failed");
            save.LoadForCurrentSession();
            Assert(ev.ClaimMilestone("summer_cup", evWin, 5000, 300, RewardSpec.Local("coins", 100), OperationId.Compose("ev", "first")).Succeeded, "event retry after reload");
            Assert(ev.ClaimMilestone("summer_cup", evWin, 5000, 300, RewardSpec.Local("coins", 100), OperationId.Compose("ev", "brand_new_op")).Succeeded, "Event replay should return Completed");
            Assert(inv.GetTotal("coins") == coinsBefore + 100, "LimitedEvent double-granted milestone with new OperationId!");
            Assert(ev.RecordScore("summer_cup", evWin, long.MaxValue).Succeeded &&
                   ev.GetScore("summer_cup") == long.MaxValue, "event score overflow");

            // 6. Economy dual-ledger + offline energy regen (replaces redundant standalone Energy kit!)
            inv.ConfigureOfflineRegen(new RegenResourceConfig("energy", 5, 60_000));
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                inv.Grant(b, "energy", 5, false, "init", OperationId.Compose("en", "0"), clock.UtcNowMilliseconds);
                inv.TrySpendBundle(b, new[] { new ItemAmount("energy", 2) }, SpendOrder.FreeFirst, "play", OperationId.Compose("en", "1"), clock.UtcNowMilliseconds);
                save.Commit(b);
            }
            clock.AdvanceMilliseconds(120_000);
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                var gained = inv.SyncOfflineRegen(b, "energy", clock.UtcNowMilliseconds);
                save.Commit(b);
                Assert(gained == 2 && inv.GetTotal("energy") == 5, "Economy offline regen failed");
            }
        }

        private static void ScenarioC_RealMergeAndIdleGenres_ShareSameCommerceEconomyLiveOpsRuntime()
        {
            // Real Scenario C proof: TWO distinct game genres (Merge + Idle) share the EXACT SAME
            // ShardedSaveService + LocalConsentService + CommercialAdService + CommercialPurchaseService + Economy + CheckIn + Quest
            // with ZERO framework modifications!
            static (long Coins, long PaidGems, bool NoAds) RunGenreSession(string genreId, Action<ISaveService, ILocalClaimLedger, IRewardFulfillmentPort, QuestService> playGenreLoop)
            {
                var clock = new ManualClock(86_400_000L * 40, 10_000L);
                var store = new InMemoryBucketStore();
                var session = new PlayerSessionService();
                session.SignIn(new PlatformScope("com.studio." + genreId, "app", PlayerId.Parse("p_" + genreId)), true);

                var consentPrefs = new ConsentPrefsModel();
                var claims = new LocalClaimLedgerModel();
                var pending = new PendingFulfillmentLedgerModel();
                var quotes = new FrozenQuoteLedgerModel();
                var orders = new PendingOrderLedgerModel();
                var ents = new EntitlementLedgerModel();
                var inv = new DualLedgerInventoryModel();
                var ciM = new CheckInSaveModel();
                var qM = new QuestSaveModel();
                var save = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefs, claims, pending, quotes, orders, ents, inv, ciM, qM });
                save.LoadForCurrentSession();

                var consent = new LocalConsentService(consentPrefs, save);
                consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
                var fulfill = new EconomyFulfillmentPort(inv, clock);
                var monFulfill = new MonetizationFulfillmentService(save, pending, claims, fulfill);
                var entSvc = new EntitlementService(save, ents);
                var adPres = new AdPresentationCoordinator(new SampleAdProvider(), consent);
                var adFreq = new AdFrequencyTracker(save, null, clock, session);
                var rvSvc = new RewardedAdService(adPres, save, claims, quotes, monFulfill, adFreq);
                var chan = new SamplePurchaseChannel();
                var gw = new SampleVerificationGateway();
                var proc = new PurchaseOrderProcessor(chan, gw, save, orders, entSvc, monFulfill);
                var iap = new PurchaseService(chan, gw, session, save, orders, proc, entSvc, monFulfill);
                var checkIn = new CheckInService(ciM, save, claims, clock, fulfill);
                var quest = new QuestService(qM, save, claims, fulfill, clock);

                // Shared LiveOps + Genre Loop + Shared Monetization
                Assert(checkIn.ClaimToday(RewardSpec.Local("coins", 50), OperationId.Compose("ci", genreId)).Succeeded, genreId + " checkin failed");
                playGenreLoop(save, claims, fulfill, quest);
                var rvReq = RewardedAdRequest.Single("rv_double", OperationId.Compose("rv", genreId), "coins", 100);
                Assert(rvSvc.ShowQuotedAsync(rvReq).GetAwaiter().GetResult().Succeeded, genreId + " rv failed");
                Assert(iap.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Succeeded, genreId + " iap failed");

                return (inv.GetTotal("coins"), inv.GetBalance("gems").Paid, ents.HasEntitlement("no_ads"));
            }

            // Genre 1: Orbit Merge (uses real OrbitMergeBoard + Rewind)
            var mergeRes = RunGenreSession("merge", (save, claims, fulfill, quest) =>
            {
                var board = new OrbitMergeBoard();
                Assert(board.TryMergeFirstMatchingPair(out _, out var pts) && pts > 0, "Merge pair failed");
                using var b = save.BeginBatch(SaveBucket.HotProgress);
                var op = OperationId.Compose("merge", "1");
                if (claims.TryReserveOnce(b, op))
                    fulfill.PrepareGrantLocal(b, RewardSpec.Local("coins", pts), "merge", op);
                save.Commit(b);
                quest.AddProgress("play_core", 1);
                Assert(quest.Claim("play_core", 1, RewardSpec.Local("coins", 25), OperationId.Compose("q", "merge")).Succeeded, "Merge quest failed");
            });

            // Genre 2: Idle Factory (uses offline production ticks + Economy)
            var idleRes = RunGenreSession("idle", (save, claims, fulfill, quest) =>
            {
                var offlineGained = OfflineRegenClock.Compute(0, 1000, 0, 600_000, 60_000).Gained * 10; // 100 coins offline production
                using var b = save.BeginBatch(SaveBucket.HotProgress);
                var op = OperationId.Compose("idle", "1");
                if (claims.TryReserveOnce(b, op))
                    fulfill.PrepareGrantLocal(b, RewardSpec.Local("coins", offlineGained), "idle_collect", op);
                save.Commit(b);
                quest.AddProgress("play_core", 1);
                Assert(quest.Claim("play_core", 1, RewardSpec.Local("coins", 25), OperationId.Compose("q", "idle")).Succeeded, "Idle quest failed");
            });

            Assert(mergeRes.NoAds && mergeRes.PaidGems == 100 && mergeRes.Coins == 50 + 30 + 25 + 100, $"Merge genre mismatch: {mergeRes}");
            Assert(idleRes.NoAds && idleRes.PaidGems == 100 && idleRes.Coins == 50 + 100 + 25 + 100, $"Idle genre mismatch: {idleRes}");
        }

        private static void ScenarioD_ThirdPartyAcmeBattlePass_RuntimeIntegration_ZeroFrameworkChanges()
        {
            // Real Scenario D runtime proof: execute external third-party com.acme.hcgf.battlepass
            // directly against framework ISaveService + ILocalClaimLedger + EconomyFulfillmentPort!
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("acme_u1")), true);
            var claims = new LocalClaimLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var bpModel = new BattlePassSaveModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, inv, bpModel });
            save.LoadForCurrentSession();

            var bpSvc = new BattlePassService(bpModel, save, claims, new EconomyFulfillmentPort(inv));
            Assert(bpSvc.AddXp(120, OperationId.Compose("acme_xp", "1")).Succeeded, "Third-party AcmeBattlePass AddXp failed");
            var op = OperationId.Compose("acme_bp", "t1");
            Assert(bpSvc.ClaimTier(1, op).Succeeded, "Third-party AcmeBattlePass claim failed");
            Assert(inv.GetTotal("coins") == 50 && bpSvc.IsTierClaimed(1), "Third-party reward/state mismatch");
            // Replay must be idempotent!
            Assert(bpSvc.ClaimTier(1, op).Succeeded && inv.GetTotal("coins") == 50,
                "Third-party AcmeBattlePass claim was not idempotent!");
        }

        private static void StandaloneSample_OrbitMergeBoard_RewindAndScoringInvariants()
        {
            var board = new OrbitMergeBoard();
            Assert(board.GetCell(0) == 1 && board.GetCell(1) == 1 && board.Score == 0, "Initial seed mismatch");
            Assert(board.TryMerge(0, 1, out var tier, out var pts) && tier == 2 && pts == 30 && board.Score == 30, "Merge failed");
            Assert(board.CanUndo && board.TryUndo() && board.Score == 0 && board.GetCell(0) == 1 && board.GetCell(1) == 1, "Rewind undo failed");
        }

        private static void Performance_ShardedSaveP95P99_RealDiskFileBucketStore()
        {
            var tmpDir = Path.Combine(Path.GetTempPath(), "hcgf-disk-bench-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                // REAL on-disk FileBucketStore with fs.Flush(true) + atomic File.Replace!
                var store = new FileBucketStore(tmpDir);
                var session = new PlayerSessionService();
                session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bench_disk_p1")), true);
                var inv = new DualLedgerInventoryModel();
                var save = new ShardedSaveService(store, session, new ISaveableModel[] { inv });
                save.LoadForCurrentSession();

                for (var i = 0; i < 5; i++)
                {
                    using var b = save.BeginBatch(SaveBucket.HotProgress);
                    inv.Grant(b, "coins", 1, false, "warm", OperationId.Compose("w", i.ToString()), i);
                    save.Commit(b);
                }

                var samplesMs = new double[100];
                var directMs = new double[100];
                // Same file store and durability on an independent A/B pair. Exclude sizing from both timers.
                var control = new byte[4096];
                var sw = new Stopwatch();
                for (var i = 0; i < samplesMs.Length; i++)
                {
                    sw.Restart();
                    using (var b = save.BeginBatch(SaveBucket.HotProgress))
                    {
                        inv.Grant(b, "coins", 1, false, "bench", OperationId.Compose("b", i.ToString()), 1000 + i);
                        var commit = save.Commit(b);
                        Assert(commit.Succeeded, "Disk commit failed");
                    }
                    sw.Stop();
                    samplesMs[i] = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    var direct = store.WriteSlotBytes("control", SaveBucket.HotProgress, i & 1, control);
                    sw.Stop();
                    directMs[i] = sw.Elapsed.TotalMilliseconds;
                    Assert(direct == BucketWriteOutcome.Succeeded, "Direct disk write failed");
                }
                Array.Sort(samplesMs);
                Array.Sort(directMs);
                Console.WriteLine($"[PERF] FileBucketStore 4KiB control p95={directMs[94]:F2} p99={directMs[98]:F2} ms");
                var p95 = samplesMs[94];
                var p99 = samplesMs[98];
                Console.WriteLine($"    [BENCH] REAL On-Disk FileBucketStore (fsync+atomic swap) HotProgress Commit: P95={p95:F2} ms, P99={p99:F2} ms");
                // Shared runners have variable fsync latency. Dedicated performance runs enforce the device budget.
                bool strict = Environment.GetEnvironmentVariable("HCGF_STRICT_PERF") == "1";
                if (p95 >= 5) Console.WriteLine("[PERF] HotProgress P95 missed the 5 ms target");
                Assert(p95 < (strict ? 5 : 25), $"HotProgress P95 {p95:F2}ms exceeds runner budget");
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        private static void WindowCloseDoesNotCancelCommercialTransaction()
        {
            var clock = new ManualClock(100_000, 1000);
            var store = new InMemoryBucketStore();
            var scopes = new LifecycleScopeRegistry();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("tx_p1")), true);
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var pendingGrants = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();

            var consentPrefs = new ConsentPrefsModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefs, claims, quotes, pendingGrants, orders, ents, inv });
            save.LoadForCurrentSession();
            var consent = new LocalConsentService(consentPrefs, save);
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var monFulfill = new MonetizationFulfillmentService(save, pendingGrants, claims, fulfill);
            var entSvc = new EntitlementService(save, ents);
            var guard = new MonetizationTransactionGuard(scopes, session);

            // Simulate UI Window closing mid-async ad AND mid-async purchase!
            var uiCts = new CancellationTokenSource();
            var delayedAd = new MidFlightCancellingAdProvider(uiCts);
            var adPres = new AdPresentationCoordinator(delayedAd, consent, guard: guard);
            var adFreq = new AdFrequencyTracker(save, null, clock, session);
            var rvSvc = new RewardedAdService(adPres, save, claims, quotes, monFulfill, adFreq);
            var rvReq = RewardedAdRequest.Single("rv_mid", OperationId.Compose("rv", "mid1"), "coins", 200);
            var adRes = rvSvc.ShowQuotedAsync(rvReq, uiCts.Token).GetAwaiter().GetResult();
            Assert(uiCts.IsCancellationRequested && adRes.Succeeded && inv.GetTotal("coins") == 200,
                "Closing UI Window mid-ad must NOT cancel commercial rewarded fulfillment!");

            var uiCts2 = new CancellationTokenSource();
            var delayedIap = new MidFlightCancellingPurchaseChannel(uiCts2);
            var gw = new SampleVerificationGateway();
            var proc = new PurchaseOrderProcessor(delayedIap, gw, save, orders, entSvc, monFulfill, guard);
            var purchases = new PurchaseService(delayedIap, gw, session, save, orders, proc, entSvc, monFulfill, guard);
            var iapRes = purchases.PurchaseAsync("no_ads_pack", uiCts2.Token).GetAwaiter().GetResult();
            Assert(uiCts2.IsCancellationRequested && iapRes.Succeeded && ents.HasEntitlement("no_ads") && inv.GetBalance("gems").Paid == 100,
                "Closing UI Window mid-purchase must NOT cancel commercial IAP settlement!");
        }

        private static void PurchaseAckFailureRetry_NeverReVerifiesOrDoubleGrants()
        {
            var clock = new ManualClock(100_000, 1000);
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("ack_p1")), true);
            var claims = new LocalClaimLedgerModel();
            var pendingGrants = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pendingGrants, orders, ents, inv });
            save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var monFulfill = new MonetizationFulfillmentService(save, pendingGrants, claims, fulfill);
            var entSvc = new EntitlementService(save, ents);
            var flakyAckChannel = new FailFirstAckChannel();
            var countingGw = new CountingVerificationGateway();
            var proc = new PurchaseOrderProcessor(flakyAckChannel, countingGw, save, orders, entSvc, monFulfill);

            var svc = new PurchaseService(flakyAckChannel, countingGw, session, save, orders, proc, entSvc, monFulfill);
            var r1 = svc.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(r1.IsPendingRecovery, "First purchase with failed ack must return PendingRecovery");
            Assert(countingGw.VerifyCalls == 1 && inv.GetBalance("gems").Paid == 100 && ents.HasEntitlement("no_ads"),
                "Reward/entitlement should already be persisted after verify before ack");

            // RecoverPendingAsync retries ONLY AcknowledgeOrConsumeAsync -> MUST NOT re-verify or double-grant!
            var rec = svc.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(rec.Succeeded, "Ack recovery failed");
            Assert(countingGw.VerifyCalls == 1, $"Expected exactly 1 BFF verify call across ack retry, got {countingGw.VerifyCalls}!");
            Assert(inv.GetBalance("gems").Paid == 100, $"Expected 100 paid gems (no double grant), got {inv.GetBalance("gems").Paid}!");
            Assert(flakyAckChannel.AckCalls == 2, "Expected second ack attempt to succeed");
        }

        private sealed class BusyGuestStore : ISaveBucketStore
        {
            private readonly ISaveBucketStore _inner;
            public BusyGuestStore(ISaveBucketStore inner) => _inner = inner;
            public long? GetRemainingCapacityBytes() => null;
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot) => _inner.ReadSlotBytes(scope, bucket, slot);
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, ReadOnlySpan<byte> bytes)
                => _inner.WriteSlotBytes(scope, bucket, slot, bytes);
            public void DeleteScope(string scope) => throw new System.IO.IOException("Deletion refused");
        }

        private static void CloudSyncAuthorityModes_And_LocalGuestMigration()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            var guestScope = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("guest_77"));
            var authScope = new PlatformScope("com.studio.ultra", "wx", PlayerId.Parse("auth_77"));

            session.SignIn(guestScope, isAuthenticated: false);
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { inv });
            save.LoadForCurrentSession();
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                inv.Grant(b, "coins", 777, false, "guest_play", OperationId.Compose("g", "1"), 1000);
                save.Commit(b);
            }

            var transport = new SampleCloudTransport();
            var cloud = new CloudSaveSyncService(transport, session);
            var migration = new GuestAccountMigrationService(transport, session, localStore: store);

            // Mode C blocks client overwrite of CommercialLedger
            cloud.Mode = DataAuthorityMode.ModeC_HybridAuthoritative;
            var blockedC = cloud.PushBucketWithCasAsync(SaveBucket.CommercialLedger, "AQID").GetAwaiter().GetResult();
            Assert(!blockedC.Succeeded, "Mode C must reject direct client overwrite of CommercialLedger");

            // Mode D requires serverAuthorityToken
            cloud.Mode = DataAuthorityMode.ModeD_ServerAuthoritative;
            var blockedD = cloud.PushBucketWithCasAsync(SaveBucket.HotProgress, "AQID").GetAwaiter().GetResult();
            Assert(!blockedD.Succeeded, "Mode D must reject push without serverAuthorityToken");
            var allowedD = cloud.PushBucketWithCasAsync(SaveBucket.HotProgress, "AQID", serverAuthorityToken: "srv_tok_1").GetAwaiter().GetResult();
            Assert(allowedD.Succeeded && transport.Authority == "srv_tok_1", "Mode D push with serverAuthorityToken failed");

            // Same-platform Guest -> Authenticated migration migrates local ISaveBucketStore buckets AND tombstones guest!
            session.SignIn(authScope, isAuthenticated: true);
            var localId = OperationId.Compose("mig", "local77");
            var foreign = new PlatformScope("other.game", "wx", PlayerId.Parse("guest_77"));
            Assert(!migration.MigrateGuestAccountAsync(foreign, authScope, localId).GetAwaiter().GetResult().Succeeded &&
                transport.MigrationCount == 0, "Cross-game migration reached transport");
            transport.RejectMigration = true;
            Assert(!migration.MigrateGuestAccountAsync(guestScope, authScope, localId).GetAwaiter().GetResult().Succeeded &&
                store.ReadSlotBytes(authScope.StorageId, SaveBucket.HotProgress, 0) == null &&
                store.ReadSlotBytes(authScope.StorageId, SaveBucket.HotProgress, 1) == null,
                "Rejected remote migration leaked guest data into destination");
            transport.RejectMigration = false;
            transport.AfterMove = () => session.SignIn(authScope, isAuthenticated: true);
            var staleOwner = migration.MigrateGuestAccountAsync(guestScope, authScope, localId).GetAwaiter().GetResult();
            Assert(!staleOwner.Succeeded && staleOwner.Reason.Equals(ErrorCode.OwnerChanged) &&
                store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 1) != null,
                "A new session must fence the previous migration");
            transport.AfterMove = null;
            store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
            // A first write rolled back on the destination must not hide the guest's inventory.
            var scratch = new ShardedSaveService(store, session, new ISaveableModel[] { new DualLedgerInventoryModel() });
            scratch.LoadForCurrentSession();
            using (var batch = scratch.BeginBatch(SaveBucket.HotProgress))
                Assert(scratch.Commit(batch).Status == SaveCommitStatus.Indeterminate, "Expected lost first acknowledgement");
            scratch.RollbackPendingRecovery();
            var uncertain = migration.MigrateGuestAccountAsync(guestScope, authScope, localId).GetAwaiter().GetResult();
            Assert(!uncertain.Succeeded && uncertain.Reason.Equals(ErrorCode.SaveRecoveryRequired) &&
                store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 1) != null,
                "Uncertain local write must preserve guest data for replay");
            store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            var busy = new GuestAccountMigrationService(transport, session, localStore: new BusyGuestStore(store));
            var cleanup = busy.MigrateGuestAccountAsync(guestScope, authScope, localId).GetAwaiter().GetResult();
            Assert(cleanup.IsPendingRecovery && cleanup.Reason.Equals(ErrorCode.SaveRecoveryRequired) &&
                store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 1) != null,
                "Guest cleanup failure must be retryable");
            var mig = migration.MigrateGuestAccountAsync(guestScope, authScope, OperationId.Compose("mig", "local77")).GetAwaiter().GetResult();
            Assert(mig.Succeeded, "Same-platform migration failed");

            var invAuth = new DualLedgerInventoryModel();
            var saveAuth = new ShardedSaveService(store, session, new ISaveableModel[] { invAuth });
            saveAuth.LoadForCurrentSession();
            Assert(invAuth.GetTotal("coins") == 777, $"Migrated local coins missing: got {invAuth.GetTotal("coins")}");
            Assert(store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 0) == null &&
                store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 1) == null,
                "Guest local storage must be tombstoned after migration");
        }

        private static void ConfigPipeline_RefField_TypeValidation_And_RemoteConfigFaults()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-cfg-hard-" + Guid.NewGuid().ToString("N"));
            try
            {
                var jsonDir = Path.Combine(tmp, "Sources", "ConfigSource", "JSON");
                Directory.CreateDirectory(Path.Combine(jsonDir, "tables"));
                Directory.CreateDirectory(Path.Combine(jsonDir, "Localization")); // uppercase L to verify case-insensitive discovery!

                File.WriteAllText(Path.Combine(jsonDir, "schema.json"), @"{
  ""tables"": [
    { ""name"": ""Rewards"", ""key"": ""Id"", ""fields"": [
      { ""name"": ""Id"", ""type"": ""int"", ""group"": ""c,s"" },
      { ""name"": ""Code"", ""type"": ""string"", ""group"": ""c,s"" }
    ]},
    { ""name"": ""Levels"", ""key"": ""Id"", ""fields"": [
      { ""name"": ""Id"", ""type"": ""int"", ""group"": ""c,s"" },
      { ""name"": ""RewardCode"", ""type"": ""string"", ""group"": ""c,s"", ""ref"": ""Rewards.Code"" }
    ]}
  ]
}");
                File.WriteAllText(Path.Combine(jsonDir, "tables", "Rewards.json"), @"[ { ""Id"": 1, ""Code"": ""RW_GOLD"" } ]");
                File.WriteAllText(Path.Combine(jsonDir, "tables", "Levels.json"), @"[ { ""Id"": 1, ""RewardCode"": ""RW_GOLD"" } ]");
                File.WriteAllText(Path.Combine(jsonDir, "Localization", "en.json"), @"{ ""hello"": ""Hello"" }");
                File.WriteAllText(Path.Combine(jsonDir, "Localization", "zh.json"), @"{ ""hello"": ""你好"" }");

                var ok = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(ok.Succeeded, "Valid non-PK RefField export failed: " + string.Join("; ", ok.Errors));
                var levelsGen = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Core/Configs/Generated/Levels.g.cs"));
                Assert(levelsGen.Contains("ParseJson(string json)") && levelsGen.Contains("ValidateReferences"), "Generated POCO missing ParseJson / ValidateReferences");
                Assert(File.Exists(Path.Combine(tmp, "Assets/Game/Configs/Localization/zh.json")), "Case-insensitive Localization dir was not exported");

                // Break non-PK ref -> MUST fail referencing Rewards.Code
                File.WriteAllText(Path.Combine(jsonDir, "tables", "Levels.json"), @"[ { ""Id"": 1, ""RewardCode"": ""BAD_CODE"" } ]");
                var badRef = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(!badRef.Succeeded && badRef.Errors[0].Contains("Rewards.Code"), "Non-PK RefField violation not caught");

                // Break int type -> MUST fail type validation
                File.WriteAllText(Path.Combine(jsonDir, "tables", "Levels.json"), @"[ { ""Id"": ""not_an_int"", ""RewardCode"": ""RW_GOLD"" } ]");
                var badType = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(!badType.Succeeded, "Column type violation not caught");

                // FiveLayerRemoteConfigService numeric range + rollback + 7-domain faults
                var faults = new RuntimeSimulationFaultSource();
                var rc = new FiveLayerRemoteConfigService(faults: faults);
                rc.SetStaticDefault("drop_rate", "0.5");
                rc.SetNumericRange("drop_rate", 0.1f, 1.0f);
                rc.ApplyRemotePayload("v1", new Dictionary<string, string> { { "drop_rate", "0.8" } });
                Assert(Math.Abs(rc.GetFloat("drop_rate") - 0.8f) < 0.001f, "Remote v1 not applied");
                rc.ApplyRemotePayload("v2", new Dictionary<string, string> { { "drop_rate", "999.0" } }); // out of range rejected!
                Assert(Math.Abs(rc.GetFloat("drop_rate") - 0.8f) < 0.001f, "Out-of-range remote float was not rejected");
                Assert(rc.RollbackToPreviousVersion() && rc.ActiveVersion == "v1", "RollbackToPreviousVersion failed");

                faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                    SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal,
                    SimulatedPurchaseOutcome.Success, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal,
                    SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.ForceExperimentVariant, "variant_forced"));
                Assert(rc.GetVariant("exp_a") == "variant_forced", "Simulation Center forced experiment variant failed");
                faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0,
                    SimulatedIdentityMode.Normal, false, SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal,
                    SimulatedPurchaseOutcome.Success, SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal,
                    SimulatedStorageCommitMode.Normal, SimulatedRemoteConfigMode.EmergencyStopAll, null));
                Assert(rc.IsEmergencyStopped("kill_ads"), "Simulation Center EmergencyStopAll failed");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void ToolingCore_PreservesProfile_ConditionalIf_And_Upgrade()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-tool-hard-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated"));
                Directory.CreateDirectory(Path.Combine(tmp, "Assets/Game/Core"));
                Directory.CreateDirectory(Path.Combine(tmp, "Assets/Game/Tests/PlayMode"));
                Directory.CreateDirectory(Path.Combine(tmp, "Packages/com.hcgf.framework/Runtime"));
                Directory.CreateDirectory(Path.Combine(tmp, "Packages/com.hcgf.monetization/Runtime/Ads"));

                File.WriteAllText(Path.Combine(tmp, "Packages/manifest.json"), "{ \"dependencies\": { \"com.hcgf.framework\": \"1.0.0\" } }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Core/Game.Core.asmdef"), "{ \"name\": \"Game.Core\", \"noEngineReferences\": true }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef"),
                    "{ \"name\": \"Game.Bootstrap\", \"references\": [\"HCGF.Runtime\", \"HCGF.Monetization.Ads\"] }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"),
                    "// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />\n" +
                    "using HCGF.Contracts.Modules;\n\n" +
                    "[assembly: HcgfBootstrapAssembly]\n\n" +
                    "#if WECHAT_MINIGAME\n[assembly: HcgfSelectProvider(typeof(global::HCGF.Contracts.Platform.IPlatformService), \"hcgf.platform.wechat\")]\n#endif\n");
                File.WriteAllText(Path.Combine(tmp, "Packages/com.hcgf.monetization/Runtime/Ads/Prov.cs"),
                    "namespace Demo.Contracts { public interface IDemoAds {} }\n" +
                    "namespace Demo.Providers { using Demo.Contracts; [HcgfProvider(Contract = typeof(IDemoAds), Id = \"demo.ads\", Kind = ProviderKind.Production)] public sealed class P {} }\n");

                // Write a custom profile & verify GenerateAndWriteAll(tmp) NEVER overwrites it with Minimal!
                var customProfile = new GameProfileManifest { GameId = "com.custom.orbit", DisplayName = "Orbit Custom", Preset = "Hybrid", ConfigSource = "json" };
                ProjectLockManager.GenerateAndWriteAll(tmp, customProfile, new GamePlatformsManifest { TargetPlatforms = new List<string> { "Android", "WeChatMiniGame" } });

                // Switch provider -> must preserve #if WECHAT_MINIGAME block AND emit global::Demo.Contracts.IDemoAds AND preserve game-profile.json!
                var plan = ModulePlanEngine.PlanSwitchProvider(tmp, "IDemoAds", "demo.ads");
                Assert(plan.CanApply, "PlanSwitchProvider blocked: " + string.Join("; ", plan.Blockers));
                var exec = TransactionalPlanExecutor.Apply(tmp, plan, plan.PreviewToken);
                Assert(exec.Succeeded, "Apply failed: " + exec.Error);

                var compAfter = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"));
                Assert(compAfter.Contains("#if WECHAT_MINIGAME"), "UpdateCompositionSelection stripped #if platform block!");
                Assert(compAfter.Contains("typeof(global::Demo.Contracts.IDemoAds)"), "UpdateCompositionSelection did not emit global:: qualified contract type: " + compAfter);

                var readBack = ProjectLockManager.ReadProfile(tmp);
                Assert(readBack != null && readBack.GameId == "com.custom.orbit" && readBack.Preset == "Hybrid",
                    "GenerateAndWriteAll clobbered existing game-profile.json!");
                Assert(File.Exists(Path.Combine(tmp, "Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs")),
                    "ModuleChecks.g.cs was not generated!");

                // Upgrade MUST auto-rollback when Doctor verification fails (e.g. missing platform profiles)!
                var rolledBackUpg = FrameworkUpgradeEngine.ExecuteUpgrade(tmp, "1.2.0");
                Assert(!rolledBackUpg.Succeeded, "Upgrade without platform profiles must fail Doctor and auto-rollback");
                Assert(File.ReadAllText(Path.Combine(tmp, "Packages/manifest.json")).Contains("\"1.0.0\""), "Failed upgrade did not auto-rollback Packages/manifest.json!");

                // Seed valid 4 platform profiles -> upgrade succeeds cleanly & preserves custom profile!
                var profDir = Path.Combine(tmp, "Assets/Settings/Platforms");
                Directory.CreateDirectory(profDir);
                File.WriteAllText(Path.Combine(profDir, "Android.profile.json"), "{\"platform\":\"Android\",\"threadingModel\":\"MultiThreaded\",\"memoryBudgetMb\":512}");
                File.WriteAllText(Path.Combine(profDir, "iOS.profile.json"), "{\"platform\":\"iOS\",\"threadingModel\":\"MultiThreaded\",\"memoryBudgetMb\":512}");
                File.WriteAllText(Path.Combine(profDir, "WeChatMiniGame.profile.json"), "{\"platform\":\"WeChatMiniGame\",\"threadingModel\":\"SingleThreadedWebGL\",\"storageLimitMb\":10,\"maxMainPackageMb\":4,\"memoryBudgetMb\":256}");
                File.WriteAllText(Path.Combine(profDir, "DouyinMiniGame.profile.json"), "{\"platform\":\"DouyinMiniGame\",\"threadingModel\":\"SingleThreadedWebGL\",\"storageLimitMb\":10,\"maxMainPackageMb\":4,\"memoryBudgetMb\":256}");

                var upg = FrameworkUpgradeEngine.ExecuteUpgrade(tmp, "1.2.0");
                Assert(upg.Succeeded, "Clean upgrade failed: " + string.Join("; ", upg.VerificationErrors));
                var manifestAfter = File.ReadAllText(Path.Combine(tmp, "Packages/manifest.json"));
                Assert(manifestAfter.Contains("\"1.2.0\""), "FrameworkUpgradeEngine did not update Packages/manifest.json version");
                Assert(ProjectLockManager.ReadProfile(tmp).GameId == "com.custom.orbit", "Upgrade clobbered game-profile.json");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void ReconcilerOver64_RestartCooldown_OwnerFence_PoisonPill_And_ToolingJsonBraces()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            var scope = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("hardening_p1"));
            session.SignIn(scope, true);

            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var polState = new AdPolicyStateModel();
            var quotes = new FrozenQuoteLedgerModel();
            var save = new ShardedSaveService(store, session,
                new ISaveableModel[] { claims, pending, inv, polState, quotes });
            save.LoadForCurrentSession();

            // 1. MonetizationFulfillmentService > 64 entries must NEVER skip entries during pruning!
            var clock = new ManualClock(86_400_000L * 10, 1000);
            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var reconciler = new MonetizationFulfillmentService(save, pending, claims, fulfill);
            for (var i = 0; i < 70; i++)
                Assert(reconciler.StageLocalRewards(OperationId.Compose("iap", "bulk_" + i), "iap:bulk", RewardSpec.PaidLocal("gems", 1)).Succeeded, "Stage failed");
            Assert(reconciler.ReconcileAllPending().Succeeded, "ReconcileAllPending >64 failed");
            Assert(inv.GetBalance("gems").Paid == 70, $"Reconciler skipped entries past prune cap! Expected 70 paid gems, got {inv.GetBalance("gems").Paid}");

            // 3. InterstitialAdService restart UTC cooldown hydration!
            var consentPrefs = new ConsentPrefsModel();
            var saveForAd = new ShardedSaveService(store, session, new ISaveableModel[] { consentPrefs, claims, quotes, polState, inv });
            saveForAd.LoadForCurrentSession();
            var adConsent = new LocalConsentService(consentPrefs, saveForAd);
            adConsent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var adProv = new SampleAdProvider();
            var settings = new AdPolicySettings();
            var freq1 = new AdFrequencyTracker(saveForAd, polState, clock, session);
            var pres1 = new AdPresentationCoordinator(adProv, adConsent);
            var pipe1 = new AdPolicyPipeline(settings, AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq1, adProv, consent: adConsent), clock: clock);
            var ads1 = new InterstitialAdService(pipe1, pres1, freq1);
            var ctx = new AdPlacementContext("end", "inter_1", playerLevel: 10, tutorialCompleted: true);
            Assert(ads1.TryShowAsync(ctx).GetAwaiter().GetResult().Succeeded, "Initial interstitial failed");

            // Cold restart with fresh monotonic clock (0ms) but same UTC clock (+10s < 60s cooldown) -> MUST remain suppressed!
            var restartedClock = new ManualClock(clock.UtcNowMilliseconds + 10_000L, 0L);
            var freq2 = new AdFrequencyTracker(saveForAd, polState, restartedClock, session);
            var pres2 = new AdPresentationCoordinator(adProv, adConsent);
            var pipe2 = new AdPolicyPipeline(settings, AdPolicyPipeline.CreateDefaultInterstitialRules(settings, freq2, adProv, consent: adConsent), clock: restartedClock);
            var ads2 = new InterstitialAdService(pipe2, pres2, freq2);
            Assert(!ads2.Evaluate(in ctx).Allowed, "Interstitial cooldown did not survive cold restart!");

            // 4. ConfigPipelineEngine with "{0}" braces inside JSON strings (ToolingJson!)
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-json-braces-" + Guid.NewGuid().ToString("N"));
            try
            {
                var jDir = Path.Combine(tmp, "Sources/ConfigSource/JSON");
                Directory.CreateDirectory(Path.Combine(jDir, "tables"));
                Directory.CreateDirectory(Path.Combine(jDir, "Localization"));
                File.WriteAllText(Path.Combine(jDir, "schema.json"),
                    "{ \"tables\": [ { \"name\": \"Tips\", \"key\": \"Id\", \"fields\": [ { \"name\": \"Id\", \"type\": \"int\", \"group\": \"c\" }, { \"name\": \"Text\", \"type\": \"string\", \"group\": \"c\" } ] } ] }");
                File.WriteAllText(Path.Combine(jDir, "tables/Tips.json"),
                    "[ { \"Id\": 1, \"Text\": \"Clear Level {0} for {1} Coins!\" }, { \"Id\": 2, \"Text\": \"Combo x{0}\" } ]");
                File.WriteAllText(Path.Combine(jDir, "Localization/en.json"), "{ \"lvl_fmt\": \"Level {0}\" }");
                var cfgRes = ConfigPipelineEngine.Export(tmp, ConfigProjectionTarget.Client, checkOnly: false);
                Assert(cfgRes.Succeeded, "ConfigPipeline with {0} braces failed: " + string.Join("; ", cfgRes.Errors));
                var outTips = File.ReadAllText(Path.Combine(tmp, "Assets/Game/Configs/Tables/Tips.json"));
                Assert(outTips.Contains("Clear Level {0} for {1} Coins!"), "Braces corrupted in exported Tips.json: " + outTips);
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private sealed class MidFlightCancellingAdProvider : IAdMediationProvider
        {
            private readonly CancellationTokenSource _uiCts;
            public MidFlightCancellingAdProvider(CancellationTokenSource uiCts) => _uiCts = uiCts;
            public event Action<AdRevenueInfo> RevenueObserved { add { } remove { } }
            public CapabilityReadiness CheckReadiness(string op = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string p, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
            public UniTask<OperationResult> ShowRewardedAsync(string p, OperationId id, CancellationToken ct = default)
            {
                _uiCts.Cancel();
                if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled(id.Value));
                return UniTask.FromResult(OperationResult.Completed(id.Value));
            }
        }

        private sealed class MidFlightCancellingPurchaseChannel : IPurchaseChannel
        {
            private readonly CancellationTokenSource _uiCts;
            public MidFlightCancellingPurchaseChannel(CancellationTokenSource uiCts) => _uiCts = uiCts;
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public CapabilityReadiness CheckReadiness(string op = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string pid, string sku, string oid, CancellationToken ct = default)
            {
                _uiCts.Cancel();
                if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult<string>.Cancelled(oid));
                return UniTask.FromResult(OperationResult<string>.Completed("rcpt_" + oid));
            }
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string tok, CancellationToken ct = default)
                => UniTask.FromResult(ct.IsCancellationRequested ? OperationResult.Cancelled() : OperationResult.Completed());
        }

        private sealed class FailFirstAckChannel : IPurchaseChannel
        {
            public int AckCalls { get; private set; }
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public CapabilityReadiness CheckReadiness(string op = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string pid, string sku, string oid, CancellationToken ct = default)
                => UniTask.FromResult(OperationResult<string>.Completed("rcpt_" + oid));
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string tok, CancellationToken ct = default)
            {
                AckCalls++;
                return UniTask.FromResult(AckCalls == 1 ? OperationResult.PendingRecovery(ErrorCode.NetworkUnavailable) : OperationResult.Completed());
            }
        }

        private sealed class CountingVerificationGateway : IPurchaseVerificationGateway
        {
            public int VerifyCalls { get; private set; }
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string o, string p, string s, string idempotencyKey, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("ord_1"));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string o, string oid, string pid, string storeId, string tok, CancellationToken ct)
            {
                VerifyCalls++;
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = oid, EntitlementId = "no_ads", Rewards = RewardSpec.PaidLocal("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD"
                }));
            }
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string o, string oid, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = oid }));
        }

        private sealed class SampleAdProvider : IAdMediationProvider
        {
            public event Action<AdRevenueInfo> RevenueObserved { add { } remove { } }
            public CapabilityReadiness CheckReadiness(string op = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult> ShowInterstitialAsync(string p, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
            public UniTask<OperationResult> ShowRewardedAsync(string p, OperationId id, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed(id.Value));
        }

        private sealed class SamplePurchaseChannel : IPurchaseChannel
        {
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public CapabilityReadiness CheckReadiness(string op = null) => CapabilityReadiness.Ready();
            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string pid, string sku, string oid, CancellationToken ct = default)
                => UniTask.FromResult(OperationResult<string>.Completed("rcpt_" + oid));
            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string tok, CancellationToken ct = default) => UniTask.FromResult(OperationResult.Completed());
        }

        private sealed class SampleVerificationGateway : IPurchaseVerificationGateway
        {
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string o, string p, string s, string idempotencyKey, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("ord_1"));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string o, string oid, string pid, string storeId, string tok, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = oid, EntitlementId = "no_ads", Rewards = RewardSpec.PaidLocal("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD"
                }));
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string o, string oid, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = oid }));
        }

        private sealed class SampleCloudTransport : IBucketedCloudSaveTransport
        {
            public string Authority;
            public UniTask<OperationResult<CloudSaveDocument>> GetLatestBucketAsync(string s, SaveBucket bucket, CancellationToken ct)
                => GetLatestAsync(s, ct);
            public UniTask<OperationResult<CloudPutOutcome>> PutBucketCasAsync(string s, SaveBucket bucket, long exp,
                string pay, string authority, CancellationToken ct)
            {
                Authority = authority;
                return PutCasAsync(s, exp, pay, ct);
            }
            private long _ver;
            public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string s, CancellationToken ct)
                => UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(_ver, "")));
            public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string s, long exp, string pay, CancellationToken ct)
            {
                if (exp != _ver) return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, _ver)));
                _ver++;
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, _ver)));
            }
            public Action AfterMove;
            public int MigrationCount;
            public bool RejectMigration;
            public UniTask<OperationResult> MigrateGuestAsync(string f, string t, string m, CancellationToken ct)
            {
                MigrationCount++;
                AfterMove?.Invoke();
                return UniTask.FromResult(RejectMigration
                    ? OperationResult.Rejected(ErrorCode.InvalidArgument) : OperationResult.Completed(m));
            }
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"  [PASS] {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"  [FAIL] {name}: {ex.Message}"); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }
    }
}
