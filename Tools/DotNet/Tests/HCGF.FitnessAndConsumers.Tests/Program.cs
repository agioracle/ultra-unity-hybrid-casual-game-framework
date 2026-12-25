using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Opportunities;
using HCGF.Commerce.Purchases;
using HCGF.Config;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Kit.Achievement;
using HCGF.Kit.Attributes;
using HCGF.Kit.BattlePass;
using HCGF.Kit.CheckIn;
using HCGF.Kit.Economy;
using HCGF.Kit.Energy;
using HCGF.Kit.Grid;
using HCGF.Kit.Leaderboard;
using HCGF.Kit.LimitedEvent;
using HCGF.Kit.Mail;
using HCGF.Kit.Offer;
using HCGF.Kit.Quest;
using HCGF.Kit.Rewind;
using HCGF.Kit.Season;
using HCGF.Kit.Simulation;
using HCGF.Kit.SpatialQuery;
using HCGF.Kit.SpawnSystem;
using HCGF.Kit.Timeline;
using HCGF.Kit.UtilityAI;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Samples.OrbitMergeFlagship;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Upgrade;
using HCGF.Verification.Consumers;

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
            Run(nameof(GameplayKits_All6NewKits_Functional_And_ZeroGcHotLoops), GameplayKits_All6NewKits_Functional_And_ZeroGcHotLoops);
            Run(nameof(LiveOpsKits_All10Kits_EndToEnd_And_AntiReplay), LiveOpsKits_All10Kits_EndToEnd_And_AntiReplay);
            Run(nameof(ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications), ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications);
            Run(nameof(FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd), FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd);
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

            // 2. UndoRedoHistory bounded ring + branch-on-execute + Changed event
            var board = new int[4];
            var history = new UndoRedoHistory(capacity: 3);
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

        private sealed class TickCounter : IFixedTickable
        {
            public long Count;
            public void FixedTick(long tickIndex, float fixedDeltaTime) => Count++;
        }

        private static void GameplayKits_All6NewKits_Functional_And_ZeroGcHotLoops()
        {
            // 1. Grid2D
            var grid = new Grid2D<int>(4, 4);
            grid.Set(0, 0, 5); grid.Set(1, 0, 5); grid.Set(1, 1, 5); grid.Set(2, 2, 7);
            Span<GridCoord> floodBuf = stackalloc GridCoord[16];
            Func<int, int, bool> matchSame = (a, b) => a == b;
            Assert(grid.FloodFill(0, 0, matchSame, floodBuf) == 3, "Grid2D flood fill failed");

            // 2. FixedStepSimulationLoop
            var sim = new FixedStepSimulationLoop(0.02f, maxStepsPerFrame: 4);
            var counter = new TickCounter();
            Assert(sim.Step(0.05f, counter) == 2 && counter.Count == 2, "FixedStepSimulationLoop step count wrong");

            // 3. DeterministicTimeline
            var tl = new DeterministicTimeline(1.0f, loop: true);
            tl.AddCue(0.3f, 1, 10);
            tl.AddCue(0.8f, 2, 20);
            Span<TimelineCue> cues = stackalloc TimelineCue[4];
            Assert(tl.Advance(0.5f, cues) == 1 && cues[0].CueId == 1, "Timeline cue 1 failed");
            Assert(tl.Advance(0.6f, cues) == 1 && cues[0].CueId == 2, "Timeline cue 2 failed");

            // 4. SpatialHashGrid2D
            var spatial = new SpatialHashGrid2D(5f, 64, 32);
            spatial.Insert(10, 1f, 1f);
            spatial.Insert(20, 2f, 2f);
            spatial.Insert(30, 50f, 50f);
            Span<int> hits = stackalloc int[8];
            Assert(spatial.QueryRadius(0f, 0f, 4f, hits) == 2, "SpatialHashGrid2D radius query failed");

            // 5. WaveSpawner
            var spawner = new WaveSpawner(
                new[] { new WaveDefinition(3, 0.5f, 2) },
                new[] { new WeightedSpawnEntry(100, 10), new WeightedSpawnEntry(200, 5) },
                seed: 777UL);
            Span<int> spawned = stackalloc int[4];
            Assert(spawner.Tick(1.1f, 0, spawned) == 2, "WaveSpawner active cap failed");

            // 6. AttributeSet
            var attrs = new AttributeSet(2, 16);
            attrs.SetBase(0, 100f, 0f, 500f);
            attrs.AddModifier(0, 1, ModifierOp.FlatAdd, 20f);
            attrs.AddModifier(0, 2, ModifierOp.PercentAdd, 0.5f, durationSeconds: 1.0f);
            Assert(Math.Abs(attrs.GetValue(0) - 180f) < 0.001f, $"AttributeSet expected 180, got {attrs.GetValue(0)}");
            Assert(attrs.Tick(1.1f) == 1 && Math.Abs(attrs.GetValue(0) - 120f) < 0.001f, "Timed buff expiry failed");

            // Zero-GC verification across hot loops
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                grid.FloodFill(0, 0, matchSame, floodBuf);
                sim.Step(0.02f, counter);
                tl.Advance(0.05f, cues);
                spatial.QueryRadius(0f, 0f, 4f, hits);
                attrs.GetValue(0);
            }
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"    [BENCH] All 6 new Gameplay Kits x 1,000 hot ticks allocated: {alloc} bytes");
            Assert(alloc == 0, $"New Gameplay Kits allocated {alloc} bytes in hot loop!");
        }

        private static void LiveOpsKits_All10Kits_EndToEnd_And_AntiReplay()
        {
            var clock = new ManualClock(86_400_000L * 30, 1000);
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("liveops_p1")), true);

            var claims = new LocalClaimLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var ciM = new CheckInSaveModel();
            var qM = new QuestSaveModel();
            var oM = new OfferSaveModel();
            var bpM = new OfficialBattlePassModel();
            var evM = new LimitedEventSaveModel();
            var achM = new AchievementSaveModel();
            var seaM = new SeasonSaveModel();
            var mailM = new MailSaveModel();
            var lbM = new LeaderboardSaveModel();
            var enM = new EnergySaveModel();

            var save = new ShardedSaveService(store, session, new ISaveableModel[]
            {
                claims, inv, ciM, qM, oM, bpM, evM, achM, seaM, mailM, lbM, enM
            });
            save.LoadForCurrentSession();
            var fulfill = new EconomyFulfillmentPort(inv, clock);

            // 1. CheckIn + retroactive Make-Up (补签) blocks future days and allows strictly past missed days
            var checkIn = new CheckInService(ciM, save, claims, clock, fulfill);
            Assert(checkIn.ClaimToday(RewardSpec.Local("coins", 10), OperationId.Compose("ci", "1")).Succeeded, "CheckIn failed");
            Assert(!checkIn.ClaimMakeUpDay(3, RewardSpec.Local("coins", 30), OperationId.Compose("ci", "mu_future")).Succeeded, "CheckIn MakeUp MUST reject future day 3 on day 1!");
            clock.AdvanceMilliseconds(86_400_000L * 3); // jump to day 4 of cycle -> day 2 & 3 are now past missed days
            Assert(checkIn.ClaimMakeUpDay(2, RewardSpec.Local("coins", 20), OperationId.Compose("ci", "mu2")).Succeeded && checkIn.IsDayClaimed(2), "CheckIn MakeUp for past missed day 2 failed");

            // 2. Quest daily reset
            var quest = new QuestService(qM, save, claims, fulfill, clock);
            quest.AddProgress("daily_win", 3, QuestPeriod.Daily);
            Assert(quest.Claim("daily_win", 3, RewardSpec.Local("coins", 20), OperationId.Compose("q", "d1"), QuestPeriod.Daily).Succeeded, "Quest claim failed");
            clock.AdvanceMilliseconds(86_400_000L);
            Assert(quest.GetProgress("daily_win", QuestPeriod.Daily) == 0 && !quest.IsClaimed("daily_win", QuestPeriod.Daily), "Quest daily reset failed");

            // 3. Offer with eligibility + periodic cap reset
            var offer = new OfferService(oM, save, claims, clock, fulfill);
            var win = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 86_400_000L * 5);
            Assert(!offer.IsOfferAvailable("vip_pack", win, 1, eligibility: () => false), "Offer eligibility predicate ignored");
            Assert(offer.RedeemOffer("vip_pack", win, 1, RewardSpec.Local("coins", 50), OperationId.Compose("off", "1"), () => true, resetPeriodDays: 1).Succeeded, "Offer redeem failed");
            Assert(!offer.IsOfferAvailable("vip_pack", win, 1, () => true, resetPeriodDays: 1), "Offer cap not enforced");

            // 4. BattlePass + season rotation + entitlement sync
            var bp = new OfficialBattlePassService(bpM, save, claims, fulfill);
            bp.AddPoints(150);
            Assert(bp.SyncPremiumWithEntitlement(id => id == "battlepass_premium").Succeeded && bp.PremiumUnlocked, "BP entitlement sync failed");
            Assert(bp.ClaimTier(1, true, RewardSpec.Local("gems", 10), OperationId.Compose("bp", "s1t1")).Succeeded, "BP premium claim failed");
            Assert(bp.RotateSeason(2).Succeeded && bp.SeasonId == 2 && !bp.PremiumUnlocked && bp.Points == 0, "BP season rotate failed");

            // 5. LimitedEvent ANTI-REPLAY even with a brand-new OperationId!
            var ev = new LimitedEventService(evM, save, claims, clock, fulfill);
            var evWin = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 10_000);
            ev.RecordScore("summer_cup", evWin, 500);
            var coinsBefore = inv.GetTotal("coins");
            Assert(ev.ClaimMilestone("summer_cup", evWin, 5000, 300, RewardSpec.Local("coins", 100), OperationId.Compose("ev", "first")).Succeeded, "Event claim 1 failed");
            Assert(ev.ClaimMilestone("summer_cup", evWin, 5000, 300, RewardSpec.Local("coins", 100), OperationId.Compose("ev", "brand_new_op")).Succeeded, "Event replay should return Completed");
            Assert(inv.GetTotal("coins") == coinsBefore + 100, "LimitedEvent double-granted milestone with new OperationId!");

            // 6. Achievement
            var ach = new AchievementService(achM, save, claims, fulfill);
            ach.RecordProgress("total_merges", 50);
            Assert(ach.ClaimTier("total_merges", 1, 50, RewardSpec.Local("gems", 25), OperationId.Compose("ach", "1")).Succeeded, "Achievement claim failed");

            // 7. Season lifecycle & settlement
            var sea = new SeasonService(seaM, save, claims, clock, fulfill);
            var sWin = new TimeRange(clock.UtcNowMilliseconds - 1000, clock.UtcNowMilliseconds + 5000);
            Assert(sea.AddSeasonPoints(1, sWin, 600).Succeeded && sea.HighestDivision == 1, "Season add points failed");
            clock.AdvanceMilliseconds(6000); // enter settlement
            Assert(sea.ClaimSettlementReward(1, sWin, 10_000, RewardSpec.Local("gems", 40), OperationId.Compose("sea", "1")).Succeeded, "Season settlement failed");

            // 8. Mail inbox + attachment claim + expiry prune
            var mail = new MailService(mailM, save, claims, clock, fulfill);
            mail.Deliver("m_welcome", "Welcome", "Gift", "coins", 75, expireUtcMs: clock.UtcNowMilliseconds + 5000);
            mail.Deliver("m_old", "Old", "Expired", "coins", 10, expireUtcMs: clock.UtcNowMilliseconds - 1);
            Assert(mail.ClaimAttachment("m_welcome", OperationId.Compose("mail", "1")).Succeeded, "Mail claim failed");
            Assert(mail.PruneExpired() == 1 && mail.Inbox.Count == 1, "Mail prune failed");

            // 9. Leaderboard ranking & rank reward
            var lb = new LeaderboardService(lbM, save, claims, fulfill);
            lb.SubmitScore("weekly_1", "bot_a", 200);
            lb.SubmitScore("weekly_1", "liveops_p1", 350);
            Assert(lb.GetPlayerRank("weekly_1", "liveops_p1") == 1, "Leaderboard rank mismatch");
            Assert(lb.ClaimRankReward("weekly_1", "liveops_p1", maxRankEligible: 3, RewardSpec.Local("gems", 30), OperationId.Compose("lb", "1")).Succeeded, "Leaderboard reward failed");

            // 10. Standalone Energy Kit (spend-from-full anchor reset + regen + unlimited)
            var energy = new EnergyService(enM, save, clock) { RegenIntervalMs = 60_000 };
            energy.ConfigureCapacity(5, 5);
            clock.AdvanceMilliseconds(600_000); // idle while full
            Assert(energy.TrySpend(1).Succeeded && energy.GetCurrentEnergy() == 4, "Energy spend-from-full failed");
            // Immediately after spend-from-full, 0ms elapsed -> must NOT instantly regen!
            Assert(energy.GetCurrentEnergy() == 4 && energy.GetMillisUntilNextRegen() == 60_000, "Energy spend-from-full anchor was not reset!");
            clock.AdvanceMilliseconds(60_000);
            Assert(energy.GetCurrentEnergy() == 5, "Energy offline regen failed");
            energy.GrantUnlimited(120_000);
            Assert(energy.IsUnlimitedActive && energy.TrySpend(5).Succeeded && energy.GetCurrentEnergy() == 5, "Unlimited energy failed");
        }

        private static void ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications()
        {
            var merge = new MergeConsumerCore();
            merge.Cells[0] = 1; merge.Cells[1] = 1;
            Assert(merge.TryMerge(0, 1) && merge.Cells[1] == 2 && merge.Score == 20, "Merge consumer failed");
            Assert(merge.CountConnectedSameTier(1, 0) == 1, "Merge Grid2D flood-fill failed");

            var idle = new IdleConsumerCore();
            idle.ApplyBoostBuff(0.5f, 30f);
            Assert(idle.CollectOfflineProduction(10, 100, 0, 300_000, 60_000) == 5 && idle.Stats.GetValue(IdleConsumerCore.AttrProductionRate) == 15f, "Idle consumer failed");

            var runner = new RunnerConsumerCore();
            runner.Obstacles.Insert(1, 0f, 1f);
            runner.MoveLane(-1);
            runner.Advance(false);
            runner.Advance(true);
            Assert(runner.Lane == 0 && runner.Distance == 10 && !runner.Alive && runner.DetectNearbyObstacles(0f, 0f, 3f) == 1, "Runner consumer failed");
            runner.Revive();
            Assert(runner.Alive, "Runner revive failed");

            var puzzle = new PuzzleConsumerCore();
            puzzle.Move(1, 0);
            Assert(puzzle.Current.CursorX == 1 && puzzle.Current.MovesLeft == 9, "Puzzle move failed");
            Assert(puzzle.Undo() && puzzle.Current.CursorX == 0 && puzzle.Current.MovesLeft == 10, "Puzzle undo failed");

            var action = new ActionConsumerCore();
            Assert(action.Decide(hpRatio: 1.0f, distance: 2.0f) == 1, "Action AI should attack when healthy & close");
            Assert(action.Decide(hpRatio: 0.05f, distance: 20.0f) == 2, "Action AI should retreat when low HP & far");
            Assert(action.AdvanceAttackTimeline(0.3f) == 1, "Action timeline cue failed");
        }

        private static void FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd()
        {
            var adProv = new SampleAdProvider();
            var iapChan = new SamplePurchaseChannel();
            var bff = new SampleBffClient();
            var cloud = new SampleCloudTransport();
            using var game = new OrbitMergeFlagshipSession(adProv, iapChan, bff, cloud);

            game.ToggleLanguage();
            Assert(game.Localization.Get("title").Contains("轨道合成"), "Localization failed");
            Assert(game.RedDots.GetCount("home") == 1, "CheckIn red dot should be 1");
            Assert(game.TriggerDailyCheckIn().Succeeded, "CheckIn failed");
            Assert(game.RedDots.GetCount("home") == 0 && game.Inventory.GetTotal("coins") == 100, "CheckIn grant/RedDot failed");

            Assert(game.TryMergeCells(0, 1) && game.BoardScore == 20 && game.CurrentLevel == 2, "Flagship merge + level clear failed");
            Assert(game.TriggerClaimQuest().Succeeded, "Quest claim failed");
            Assert(game.TryUpgradeHero().Succeeded && game.HeroUpgradeLevel == 2, "Hero upgrade failed");

            Assert(game.TriggerRewardedAdAsync().GetAwaiter().GetResult().Succeeded, "Rewarded ad failed");
            Assert(!game.Ads.EvaluateInterstitial("level_end", "inter_1").Allowed, "PostRewardedCooldown must suppress immediate interstitial");
            Assert(game.TriggerInterstitialAsync(advanceCooldown: true).GetAwaiter().GetResult().Succeeded, "Interstitial failed");

            Assert(game.TriggerNoAdsIapAsync().GetAwaiter().GetResult().Succeeded, "IAP failed");
            Assert(game.Entitlements.HasEntitlement("no_ads") && game.Inventory.GetBalance("gems").Paid == 100, "IAP entitlement/paid gems missing");
            Assert(!game.Ads.EvaluateInterstitial("level_end", "inter_1").Allowed, "no_ads must suppress interstitial");

            Assert(game.TriggerOfflineRegen3Min() == 3 && game.Inventory.GetTotal("energy") == 3, "Offline energy regen failed");

            var push = game.TriggerCloudSaveCasAsync().GetAwaiter().GetResult();
            Assert(push.Succeeded && push.Value == 1, "Cloud CAS push failed");

            var coinsBeforeGm = game.Inventory.GetTotal("coins");
            Assert(game.GmCommands.TryInvoke("GrantDebugCoins") && game.Inventory.GetTotal("coins") == coinsBeforeGm + 1000, "GM command failed");
            Assert(game.Tracer.GetRecent().Count >= 4, "OperationTracer missing Flagship entries");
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

                var samplesMs = new double[50];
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
                }
                Array.Sort(samplesMs);
                var p95 = samplesMs[(int)(samplesMs.Length * 0.95)];
                var p99 = samplesMs[(int)(samplesMs.Length * 0.99)];
                Console.WriteLine($"    [BENCH] REAL On-Disk FileBucketStore (fsync+atomic swap) HotProgress Commit: P95={p95:F2} ms, P99={p99:F2} ms");
                Assert(p95 < 100.0, $"On-disk save P95 unexpectedly extreme: {p95:F2}ms");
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
            var pendingGrants = new CommercialPendingGrantsModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();

            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, quotes, pendingGrants, orders, ents, inv });
            save.LoadForCurrentSession();
            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var reconciler = new TwoPhaseCommercialReconciler(save, pendingGrants, claims, fulfill);

            // Simulate UI Window closing mid-async ad AND mid-async purchase!
            var uiCts = new CancellationTokenSource();
            var delayedAd = new MidFlightCancellingAdProvider(uiCts);
            var ads = new CommercialAdService(delayedAd, save, claims, quotes, ents, clock: clock, fulfillment: fulfill, scopes: scopes);
            var adRes = ads.ShowQuotedRewardedAsync("rv_mid", OperationId.Compose("rv", "mid1"), "coins", 200, 100, 0, uiCts.Token).GetAwaiter().GetResult();
            Assert(uiCts.IsCancellationRequested && adRes.Succeeded && inv.GetTotal("coins") == 200,
                "Closing UI Window mid-ad must NOT cancel commercial rewarded fulfillment!");

            var uiCts2 = new CancellationTokenSource();
            var delayedIap = new MidFlightCancellingPurchaseChannel(uiCts2);
            var purchases = new CommercialPurchaseService(delayedIap, new SampleBffClient(), session, save, orders, ents, reconciler, scopes: scopes);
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
            var pendingGrants = new CommercialPendingGrantsModel();
            var orders = new PendingOrderLedgerModel();
            var ents = new EntitlementLedgerModel();
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pendingGrants, orders, ents, inv });
            save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var reconciler = new TwoPhaseCommercialReconciler(save, pendingGrants, claims, fulfill);
            var flakyAckChannel = new FailFirstAckChannel();
            var countingBff = new CountingBffClient();

            var svc = new CommercialPurchaseService(flakyAckChannel, countingBff, session, save, orders, ents, reconciler);
            var r1 = svc.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult();
            Assert(r1.IsPendingRecovery, "First purchase with failed ack must return PendingRecovery");
            Assert(countingBff.VerifyCalls == 1 && inv.GetBalance("gems").Paid == 100 && ents.HasEntitlement("no_ads"),
                "Reward/entitlement should already be persisted after verify before ack");

            // RecoverPendingAsync retries ONLY AcknowledgeOrConsumeAsync -> MUST NOT re-verify or double-grant!
            var rec = svc.RecoverPendingAsync().GetAwaiter().GetResult();
            Assert(rec.Succeeded, "Ack recovery failed");
            Assert(countingBff.VerifyCalls == 1, $"Expected exactly 1 BFF verify call across ack retry, got {countingBff.VerifyCalls}!");
            Assert(inv.GetBalance("gems").Paid == 100, $"Expected 100 paid gems (no double grant), got {inv.GetBalance("gems").Paid}!");
            Assert(flakyAckChannel.AckCalls == 2, "Expected second ack attempt to succeed");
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
            var cloud = new CloudSyncService(transport, session, localStore: store);

            // Mode C blocks client overwrite of CommercialLedger
            cloud.Mode = DataAuthorityMode.ModeC_HybridAuthoritative;
            var blockedC = cloud.PushBucketWithCasAsync(SaveBucket.CommercialLedger, "AQID").GetAwaiter().GetResult();
            Assert(!blockedC.Succeeded, "Mode C must reject direct client overwrite of CommercialLedger");

            // Mode D requires serverAuthorityToken
            cloud.Mode = DataAuthorityMode.ModeD_ServerAuthoritative;
            var blockedD = cloud.PushBucketWithCasAsync(SaveBucket.HotProgress, "AQID").GetAwaiter().GetResult();
            Assert(!blockedD.Succeeded, "Mode D must reject push without serverAuthorityToken");
            var allowedD = cloud.PushBucketWithCasAsync(SaveBucket.HotProgress, "AQID", serverAuthorityToken: "srv_tok_1").GetAwaiter().GetResult();
            Assert(allowedD.Succeeded, "Mode D push with serverAuthorityToken failed");

            // Same-platform Guest -> Authenticated migration migrates local ISaveBucketStore buckets AND tombstones guest!
            session.SignIn(authScope, isAuthenticated: true);
            var mig = cloud.MigrateGuestAccountAsync(guestScope, authScope, OperationId.Compose("mig", "local77")).GetAwaiter().GetResult();
            Assert(mig.Succeeded, "Same-platform migration failed");

            var invAuth = new DualLedgerInventoryModel();
            var saveAuth = new ShardedSaveService(store, session, new ISaveableModel[] { invAuth });
            saveAuth.LoadForCurrentSession();
            Assert(invAuth.GetTotal("coins") == 777, $"Migrated local coins missing: got {invAuth.GetTotal("coins")}");
            Assert(store.ReadSlotBytes(guestScope.StorageId, SaveBucket.HotProgress, 0) == null, "Guest local storage must be tombstoned after migration");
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
                Directory.CreateDirectory(Path.Combine(tmp, "Packages/com.hcgf.commerce/Runtime"));

                File.WriteAllText(Path.Combine(tmp, "Packages/manifest.json"), "{ \"dependencies\": { \"com.hcgf.framework\": \"1.0.0\" } }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Core/Game.Core.asmdef"), "{ \"name\": \"Game.Core\", \"noEngineReferences\": true }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Game.Bootstrap.asmdef"),
                    "{ \"name\": \"Game.Bootstrap\", \"references\": [\"HCGF.Runtime\", \"HCGF.Commerce\"] }");
                File.WriteAllText(Path.Combine(tmp, "Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs"),
                    "// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />\n" +
                    "using HCGF.Contracts.Modules;\n\n" +
                    "[assembly: HcgfBootstrapAssembly]\n\n" +
                    "#if WECHAT_MINIGAME\n[assembly: HcgfSelectProvider(typeof(global::HCGF.Contracts.Platform.IPlatformService), \"hcgf.platform.wechat\")]\n#endif\n");
                File.WriteAllText(Path.Combine(tmp, "Packages/com.hcgf.commerce/Runtime/Prov.cs"),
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
            var pending = new CommercialPendingGrantsModel();
            var inv = new DualLedgerInventoryModel();
            var polState = new AdPolicyStateModel();
            var quotes = new FrozenQuoteLedgerModel();
            var save = new ShardedSaveService(store, session,
                new ISaveableModel[] { claims, pending, inv, polState, quotes });
            save.LoadForCurrentSession();

            // 1. TwoPhaseCommercialReconciler > 64 entries must NEVER skip entries during pruning!
            var clock = new ManualClock(86_400_000L * 10, 1000);
            var fulfill = new EconomyFulfillmentPort(inv, clock);
            var reconciler = new TwoPhaseCommercialReconciler(save, pending, claims, fulfill);
            for (var i = 0; i < 70; i++)
                Assert(reconciler.StageVerifiedLocalRewards(OperationId.Compose("iap", "bulk_" + i), "iap:bulk", RewardSpec.Local("gems", 1)).Succeeded, "Stage failed");
            Assert(reconciler.ReconcileAllPending().Succeeded, "ReconcileAllPending >64 failed");
            Assert(inv.GetBalance("gems").Paid == 70, $"Reconciler skipped entries past prune cap! Expected 70 paid gems, got {inv.GetBalance("gems").Paid}");

            // 3. AdService restart UTC cooldown hydration!
            var adProv = new SampleAdProvider();
            var ads1 = new CommercialAdService(adProv, save, claims, quotes, clock: clock, fulfillment: fulfill, policyState: polState, session: session);
            Assert(ads1.TryShowInterstitialAsync("end", "inter_1").GetAwaiter().GetResult().Succeeded, "Initial interstitial failed");
            // Cold restart with fresh monotonic clock (0ms) but same UTC clock (+10s < 60s cooldown) -> MUST remain suppressed!
            var restartedClock = new ManualClock(clock.UtcNowMilliseconds + 10_000L, 0L);
            var ads2 = new CommercialAdService(adProv, save, claims, quotes, clock: restartedClock, fulfillment: fulfill, policyState: polState, session: session);
            Assert(!ads2.EvaluateInterstitial("end", "inter_1").Allowed, "Interstitial cooldown did not survive cold restart!");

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

        private sealed class CountingBffClient : IBffPurchaseClient
        {
            public int VerifyCalls { get; private set; }
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string o, string p, string s, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("ord_1"));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string o, string oid, string pid, string tok, CancellationToken ct)
            {
                VerifyCalls++;
                return UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = oid, EntitlementId = "no_ads", LocalRewards = RewardSpec.Local("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD"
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

        private sealed class SampleBffClient : IBffPurchaseClient
        {
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string o, string p, string s, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("ord_1"));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string o, string oid, string pid, string tok, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = oid, EntitlementId = "no_ads", LocalRewards = RewardSpec.Local("gems", 100), PriceUsd = 2.99, CurrencyCode = "USD"
                }));
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string o, string oid, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = oid }));
        }

        private sealed class SampleCloudTransport : ICloudSaveTransport
        {
            private long _ver;
            public UniTask<OperationResult<CloudSaveDocument>> GetLatestAsync(string s, CancellationToken ct)
                => UniTask.FromResult(OperationResult<CloudSaveDocument>.Completed(new CloudSaveDocument(_ver, "")));
            public UniTask<OperationResult<CloudPutOutcome>> PutCasAsync(string s, long exp, string pay, CancellationToken ct)
            {
                if (exp != _ver) return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(false, true, _ver)));
                _ver++;
                return UniTask.FromResult(OperationResult<CloudPutOutcome>.Completed(new CloudPutOutcome(true, false, _ver)));
            }
            public UniTask<OperationResult> MigrateGuestAsync(string f, string t, string m, CancellationToken ct)
                => UniTask.FromResult(OperationResult.Completed(m));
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
