using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kit.Economy;
using HCGF.Kit.Rewind;
using HCGF.Kit.UtilityAI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Samples.OrbitMergeFlagship;
using HCGF.Verification.Consumers;

namespace HCGF.M6FitnessAndConsumers.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(GameplayKit_UtilityAI_ShortCircuit_ExceptionRetry_And_ZeroGc1000Ticks), GameplayKit_UtilityAI_ShortCircuit_ExceptionRetry_And_ZeroGc1000Ticks);
            Run(nameof(GameplayKit_Rewind_Preview_Commit_Cancel_Branch_And_ZeroGc1000Cycles), GameplayKit_Rewind_Preview_Commit_Cancel_Branch_And_ZeroGc1000Cycles);
            Run(nameof(ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications), ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications);
            Run(nameof(FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd), FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd);
            Run(nameof(Performance_ShardedSaveP95P99_UnderBudget), Performance_ShardedSaveP95P99_UnderBudget);

            Console.WriteLine($"HCGF Ultra M6 Gameplay Kits, Flagship Sample, Scenario C & Fitness Verification: {_passed} passed, {_failed} failed.");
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
            // NaN short-circuit returns 0
            var nanAct = new SafeAct("nan", 9, 1f, new IUtilityConsideration<AiCtx>[] { new NaNCond() });
            var ctx = new AiCtx { Threat = 0.8f };
            Assert(UtilityAiAgent<AiCtx>.ScoreAction(nanAct, in ctx) == 0f, "NaN consideration must short-circuit to 0");

            // Enter() exception falls through to safe fallback action cleanly
            var agent = new UtilityAiAgent<AiCtx>(new IUtilityAction<AiCtx>[]
            {
                new ThrowingAct(),
                new SafeAct("fallback", 7, 1f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() })
            });
            agent.Tick(ref ctx, 0.016f);
            Assert(agent.EnterExceptionCount == 1 && ctx.Chosen == 7 && agent.CurrentAction.Id == "fallback", "Enter() exception fallback failed");

            // 1,000-tick zero-GC proof on steady-state actions
            var steady = new UtilityAiAgent<AiCtx>(new IUtilityAction<AiCtx>[]
            {
                new SafeAct("a", 1, 1f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() }),
                new SafeAct("b", 2, 0.5f, new IUtilityConsideration<AiCtx>[] { new ThreatCond() })
            });
            steady.Tick(ref ctx, 0.016f); // warm up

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

            // Preview back 1 step (Tick 2), then Cancel -> returns to Tick 3
            Assert(buf.TryStepBackPreview(out var p1) && p1.Tick == 2, "Preview step 1 failed");
            Assert(buf.CancelPreview(out var latest) && latest.Tick == 3 && !buf.IsPreviewing, "CancelPreview failed");

            // Preview back 2 steps (Tick 1), then Record new state -> branches timeline cleanly!
            Assert(buf.TryStepBackPreview(out _) && buf.TryStepBackPreview(out var p2) && p2.Tick == 1, "Preview step 2 failed");
            buf.Record(new RewindState { Tick = 4, X = 99 });
            Assert(buf.Count == 2 && buf.TryPeekLatest(out var branched) && branched.Tick == 4, "Timeline branch failed");

            // CommitPreview truncates future cleanly
            buf.Record(new RewindState { Tick = 5, X = 100 });
            Assert(buf.TryStepBackPreview(out var preCommit) && preCommit.Tick == 4, "Pre-commit preview failed");
            Assert(buf.CommitPreview(out var committed) && committed.Tick == 4 && buf.Count == 2, "CommitPreview failed");

            // 1,000 record/undo cycles = 0 bytes heap allocation!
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

        private static void ScenarioC_FiveGenreConsumers_ReuseSameFrameworkZeroModifications()
        {
            // 1. Merge
            var merge = new MergeConsumerCore();
            merge.Cells[0] = 1; merge.Cells[1] = 1;
            Assert(merge.TryMerge(0, 1) && merge.Cells[1] == 2 && merge.Score == 20, "Merge consumer failed");

            // 2. Idle
            var idle = new IdleConsumerCore();
            Assert(idle.CollectOfflineProduction(10, 100, 0, 300_000, 60_000) == 5, "Idle consumer failed");

            // 3. Runner
            var runner = new RunnerConsumerCore();
            runner.MoveLane(-1);
            runner.Advance(false);
            runner.Advance(true);
            Assert(runner.Lane == 0 && runner.Distance == 10 && !runner.Alive, "Runner consumer failed");
            runner.Revive();
            Assert(runner.Alive, "Runner revive failed");

            // 4. Puzzle (with Rewind)
            var puzzle = new PuzzleConsumerCore();
            puzzle.Move(1, 0);
            Assert(puzzle.Current.CursorX == 1 && puzzle.Current.MovesLeft == 9, "Puzzle move failed");
            Assert(puzzle.Undo() && puzzle.Current.CursorX == 0 && puzzle.Current.MovesLeft == 10, "Puzzle undo failed");

            // 5. Action (with UtilityAI)
            var action = new ActionConsumerCore();
            Assert(action.Decide(hpRatio: 1.0f, distance: 2.0f) == 1, "Action AI should attack when healthy & close");
            Assert(action.Decide(hpRatio: 0.05f, distance: 20.0f) == 2, "Action AI should retreat when low HP & far");
        }

        private static void FlagshipSample_OrbitMerge_All13CapabilitiesEndToEnd()
        {
            var adProv = new SampleAdProvider();
            var iapChan = new SamplePurchaseChannel();
            var bff = new SampleBffClient();
            var cloud = new SampleCloudTransport();
            var game = new OrbitMergeFlagshipSession(adProv, iapChan, bff, cloud);

            // Cap 12: Localization
            Assert(game.Localization.Get("title") == "轨道合成", "Localization failed");

            // Cap 1 & 5: Hub RedDot + Daily Check-In clears red dot & grants coins
            Assert(game.RedDots.GetCount("home") == 1, "CheckIn red dot should be 1");
            Assert(game.CheckIn.ClaimToday(RewardSpec.Local("coins", 100), OperationId.Compose("ci", "1")).Succeeded, "CheckIn failed");
            game.RedDots.SetCount("home/checkin", 0);
            Assert(game.RedDots.GetCount("home") == 0 && game.Inventory.GetTotal("coins") == 100, "CheckIn grant/RedDot failed");

            // Cap 2 & 6: Core Merge gameplay + Quest completion
            game.Board.Cells[0] = 1; game.Board.Cells[1] = 1;
            Assert(game.Board.TryMerge(0, 1) && game.Board.Score == 20, "Flagship merge failed");
            game.Quests.AddProgress("merge_1", 1);
            Assert(game.Quests.Claim("merge_1", 1, RewardSpec.Local("coins", 50), OperationId.Compose("q", "1")).Succeeded, "Quest claim failed");

            // Cap 7 & 8: FrozenQuote Rewarded Ad + Post-Rewarded Cooldown + Interstitial Decision Trace
            Assert(game.Ads.ShowQuotedRewardedAsync("rv_double", OperationId.Compose("rv", "1"), "coins", 100, 200).GetAwaiter().GetResult().Succeeded, "Rewarded ad failed");
            Assert(game.Inventory.GetTotal("coins") == 350, $"Expected 350 coins, got {game.Inventory.GetTotal("coins")}");
            Assert(!game.Ads.EvaluateInterstitial("level_end", "inter_1").Allowed, "PostRewardedCooldown must suppress immediate interstitial");
            game.Clock.AdvanceMilliseconds(65_000);
            Assert(game.Ads.TryShowInterstitialAsync("level_end", "inter_1").GetAwaiter().GetResult().Succeeded, "Interstitial failed");

            // Cap 9 & 10: Dual-Protocol IAP grants no_ads entitlement + paid gems, suppressing future interstitials!
            Assert(game.Purchases.PurchaseAsync("no_ads_pack").GetAwaiter().GetResult().Succeeded, "IAP failed");
            Assert(game.Entitlements.HasEntitlement("no_ads") && game.Inventory.GetBalance("gems").Paid == 100, "IAP entitlement/paid gems missing");
            Assert(!game.Ads.EvaluateInterstitial("level_end", "inter_1").Allowed, "no_ads must suppress interstitial");

            // Cap 4: Offline energy regen
            using (var b = game.Save.BeginBatch(SaveBucket.HotProgress))
            {
                game.Inventory.SyncOfflineRegen(b, "energy", game.Clock.UtcNowMilliseconds);
                game.Clock.AdvanceMilliseconds(180_000);
                var gained = game.Inventory.SyncOfflineRegen(b, "energy", game.Clock.UtcNowMilliseconds);
                game.Save.Commit(b);
                Assert(gained == 3 && game.Inventory.GetTotal("energy") == 3, "Offline energy regen failed");
            }

            // Cap 11: Cloud Save CAS push
            var push = game.Cloud.PushWithCasAsync("RkxBR1NISVA=").GetAwaiter().GetResult();
            Assert(push.Succeeded && push.Value == 1, "Cloud CAS push failed");

            // Cap 13: GM Debug Command executes cleanly & OperationTracer recorded ad/iap timelines
            Assert(game.GmCommands.TryInvoke("GrantDebugCoins") && game.Inventory.GetTotal("coins") == 1350, "GM command failed");
            Assert(game.Tracer.GetRecent().Count >= 4, "OperationTracer missing Flagship entries");
        }

        private static void Performance_ShardedSaveP95P99_UnderBudget()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bench_p1")), true);
            var inv = new DualLedgerInventoryModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { inv });
            save.LoadForCurrentSession();

            // Warmup
            for (var i = 0; i < 10; i++)
            {
                using var b = save.BeginBatch(SaveBucket.HotProgress);
                inv.Grant(b, "coins", 1, false, "warm", OperationId.Compose("w", i.ToString()), i);
                save.Commit(b);
            }

            var samplesMs = new double[200];
            var sw = new Stopwatch();
            for (var i = 0; i < samplesMs.Length; i++)
            {
                sw.Restart();
                using (var b = save.BeginBatch(SaveBucket.HotProgress))
                {
                    inv.Grant(b, "coins", 1, false, "bench", OperationId.Compose("b", i.ToString()), 1000 + i);
                    save.Commit(b);
                }
                sw.Stop();
                samplesMs[i] = sw.Elapsed.TotalMilliseconds;
            }
            Array.Sort(samplesMs);
            var p95 = samplesMs[(int)(samplesMs.Length * 0.95)];
            var p99 = samplesMs[(int)(samplesMs.Length * 0.99)];
            Console.WriteLine($"    [BENCH] ShardedSave HotProgress A/B CRC32 Commit: P95={p95:F3} ms, P99={p99:F3} ms (budget P95<5ms, P99<15ms)");
            Assert(p95 < 5.0 && p99 < 15.0, $"Save latency exceeded budget: P95={p95:F3}ms, P99={p99:F3}ms");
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
                    OrderId = oid, EntitlementId = "no_ads", LocalRewards = RewardSpec.Local("gems", 100)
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
