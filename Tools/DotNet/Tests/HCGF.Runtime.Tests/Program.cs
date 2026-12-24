using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Pooling;
using HCGF.Runtime.Save;
using HCGF.Runtime.StateMachine;

namespace HCGF.Runtime.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(Save_DualSlotCorruptionSelfHeals), Save_DualSlotCorruptionSelfHeals);
            Run(nameof(Save_UnknownModuleKeyPreservedVerbatim), Save_UnknownModuleKeyPreservedVerbatim);
            Run(nameof(Save_SchemaMigrationChainV1ToV3), Save_SchemaMigrationChainV1ToV3);
            Run(nameof(Save_BatchRollbackOnDisposeAndCapacityExceeded), Save_BatchRollbackOnDisposeAndCapacityExceeded);
            Run(nameof(Save_OwnerSwitchFencesStaleBatch), Save_OwnerSwitchFencesStaleBatch);
            Run(nameof(Save_IndeterminateLockAndExactRetryRecovery), Save_IndeterminateLockAndExactRetryRecovery);
            Run(nameof(Save_FileBucketStoreRoundTripOnDisk), Save_FileBucketStoreRoundTripOnDisk);
            Run(nameof(TwoPhaseReconciler_CrashBetween1And2_And_2And3_ZeroDuplicate), TwoPhaseReconciler_CrashBetween1And2_And_2And3_ZeroDuplicate);
            Run(nameof(StagedBoot_DependentTopologicalOrder_CycleDetection_And_ConsentGate), StagedBoot_DependentTopologicalOrder_CycleDetection_And_ConsentGate);
            Run(nameof(WindowScope_100CyclesZeroSubscriptionLeak), WindowScope_100CyclesZeroSubscriptionLeak);
            Run(nameof(ObjectPool_GenerationFencingAndLowMemoryTrim), ObjectPool_GenerationFencingAndLowMemoryTrim);
            Run(nameof(LocalAssetService_CoalescingLeaseAndEviction), LocalAssetService_CoalescingLeaseAndEviction);
            Run(nameof(OperationTracer_CorrelatesByIdAndBoundsCapacity), OperationTracer_CorrelatesByIdAndBoundsCapacity);
            Run(nameof(SteadyState_ZeroGcAllocationAcross1000Frames), SteadyState_ZeroGcAllocationAcross1000Frames);

            Console.WriteLine($"HCGF Ultra Runtime L2/L3/L6 Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Save_DualSlotCorruptionSelfHeals()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("p1");
            var model = new CounterModel("test.counter", SaveBucket.HotProgress, 1);
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { model });
            save.LoadForCurrentSession();

            CommitValue(save, model, 10); // seq 1 -> slot 1
            CommitValue(save, model, 20); // seq 2 -> slot 0

            // Corrupt newest slot (slot 0)
            store.CorruptSlotByte(session.Current.Scope.StorageId, SaveBucket.HotProgress, 0);

            var reloaded = new CounterModel("test.counter", SaveBucket.HotProgress, 1);
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { reloaded });
            save2.LoadForCurrentSession();
            Assert(reloaded.Value == 10 && save2.GetSequence(SaveBucket.HotProgress) == 1, $"Expected fallback to 10, got {reloaded.Value}");
        }

        private static void Save_UnknownModuleKeyPreservedVerbatim()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("p1");
            var m1 = new CounterModel("mod.active", SaveBucket.HotProgress, 1);
            var m2 = new CounterModel("mod.deactivated", SaveBucket.HotProgress, 1);
            var s1 = new ShardedSaveService(store, session, new ISaveableModel[] { m1, m2 });
            s1.LoadForCurrentSession();
            using (var b = s1.BeginBatch(SaveBucket.HotProgress))
            {
                m1.Set(b, 5);
                m2.Set(b, 777);
                Assert(s1.Commit(b).Succeeded, "Initial commit failed");
            }

            // Reload WITHOUT m2 (simulating deactivated module), mutate m1, commit
            var m1b = new CounterModel("mod.active", SaveBucket.HotProgress, 1);
            var s2 = new ShardedSaveService(store, session, new ISaveableModel[] { m1b });
            s2.LoadForCurrentSession();
            CommitValue(s2, m1b, 9);

            // Re-enable m2: data MUST still be 777!
            var m1c = new CounterModel("mod.active", SaveBucket.HotProgress, 1);
            var m2c = new CounterModel("mod.deactivated", SaveBucket.HotProgress, 1);
            var s3 = new ShardedSaveService(store, session, new ISaveableModel[] { m1c, m2c });
            s3.LoadForCurrentSession();
            Assert(m1c.Value == 9 && m2c.Value == 777, $"Unknown module record lost: m1={m1c.Value}, m2={m2c.Value}");
        }

        private static void Save_SchemaMigrationChainV1ToV3()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("p1");
            var v1 = new CounterModel("mig.key", SaveBucket.HotProgress, 1);
            var s1 = new ShardedSaveService(store, session, new ISaveableModel[] { v1 });
            s1.LoadForCurrentSession();
            CommitValue(s1, v1, 10);

            var v3 = new CounterModel("mig.key", SaveBucket.HotProgress, 3);
            var migrators = new ISaveMigrator[]
            {
                new AddOffsetMigrator("mig.key", 1, 2, 100),
                new AddOffsetMigrator("mig.key", 2, 3, 1000)
            };
            var s2 = new ShardedSaveService(store, session, new ISaveableModel[] { v3 }, migrators);
            s2.LoadForCurrentSession();
            Assert(v3.Value == 1110, $"Expected migrated 1110, got {v3.Value}");
        }

        private static void Save_BatchRollbackOnDisposeAndCapacityExceeded()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("p1");
            var m = new CounterModel("c", SaveBucket.HotProgress, 1);
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { m });
            save.LoadForCurrentSession();
            CommitValue(save, m, 42);

            // Uncommitted dispose rolls back in-memory mutation
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                m.Set(b, 999);
            }
            Assert(m.Value == 42, "Dispose rollback failed");

            // Capacity exceeded rolls back cleanly
            store.SimulatedRemainingBytes = 4;
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                m.Set(b, 888);
                var res = save.Commit(b);
                Assert(res.Status == SaveCommitStatus.NotCommitted && res.Reason == ErrorCode.StorageCapacityExceeded, "Capacity rejection failed");
            }
            Assert(m.Value == 42, "Capacity rollback failed");
        }

        private static void Save_OwnerSwitchFencesStaleBatch()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("alice");
            var m = new CounterModel("c", SaveBucket.HotProgress, 1);
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { m });
            save.LoadForCurrentSession();

            using var b = save.BeginBatch(SaveBucket.HotProgress);
            m.Set(b, 123);
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bob")), true);

            var res = save.Commit(b);
            Assert(res.Status == SaveCommitStatus.NotCommitted && res.Reason == ErrorCode.OwnerChanged, "Owner fence failed");
        }

        private static void Save_IndeterminateLockAndExactRetryRecovery()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("p1");
            var m = new CounterModel("c", SaveBucket.HotProgress, 1);
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { m });
            save.LoadForCurrentSession();

            store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                m.Set(b, 55);
                var res = save.Commit(b);
                Assert(res.Status == SaveCommitStatus.Indeterminate && save.RecoveryRequired, "Expected Indeterminate lock");
            }

            var blocked = false;
            try { save.BeginBatch(SaveBucket.HotProgress); } catch (InvalidOperationException) { blocked = true; }
            Assert(blocked, "Must block new batches while RecoveryRequired");

            store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            var rec = save.RetryPendingRecovery();
            Assert(rec.Succeeded && !save.RecoveryRequired && save.GetSequence(SaveBucket.HotProgress) == 1, "RetryPendingRecovery failed");
        }

        private static void Save_FileBucketStoreRoundTripOnDisk()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-ultra-disk-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new FileBucketStore(tmp);
                var session = CreateSignedInSession("disk_user");
                var m = new CounterModel("k", SaveBucket.HotProgress, 1);
                var s1 = new ShardedSaveService(store, session, new ISaveableModel[] { m });
                s1.LoadForCurrentSession();
                CommitValue(s1, m, 321);

                var m2 = new CounterModel("k", SaveBucket.HotProgress, 1);
                var s2 = new ShardedSaveService(store, session, new ISaveableModel[] { m2 });
                s2.LoadForCurrentSession();
                Assert(m2.Value == 321, "Disk round-trip mismatch");
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        private static void TwoPhaseReconciler_CrashBetween1And2_And_2And3_ZeroDuplicate()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("buyer");
            var claims = new LocalClaimLedgerModel();
            var pending = new CommercialPendingGrantsModel();
            var wallet = new CounterModel("wallet.coins", SaveBucket.HotProgress, 1);
            var fulfill = new CounterFulfillmentPort(wallet);

            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, pending, wallet });
            save.LoadForCurrentSession();
            var rec = new TwoPhaseCommercialReconciler(save, pending, claims, fulfill);

            // Crash between Step 1 & Step 2 (reconcile on restart)
            var op1 = OperationId.Compose("iap", "order_1");
            Assert(rec.StageVerifiedLocalRewards(op1, "iap", RewardSpec.Local("coins", 500)).Succeeded, "Stage 1 failed");
            Assert(rec.ReconcileAllPending().Succeeded && wallet.Value == 500, "Step 1-2 recovery failed");

            // Crash between Step 2 & Step 3 (simulate by throwing inside hook, then restarting fresh ShardedSaveService)
            var op2 = OperationId.Compose("iap", "order_2");
            Assert(rec.StageVerifiedLocalRewards(op2, "iap", RewardSpec.Local("coins", 300)).Succeeded, "Stage 2 failed");
            var crashed = false;
            try
            {
                rec.ReconcileAllPending(afterStep2BeforeStep3Hook: () => throw new IOException("simulated_crash"));
            }
            catch (IOException) { crashed = true; }
            Assert(crashed && wallet.Value == 800, "Step 2 should have committed 800 before crash");

            // Restart cleanly from store: Step 2 MUST NOT double-grant!
            var claims2 = new LocalClaimLedgerModel();
            var pending2 = new CommercialPendingGrantsModel();
            var wallet2 = new CounterModel("wallet.coins", SaveBucket.HotProgress, 1);
            var save2 = new ShardedSaveService(store, session, new ISaveableModel[] { claims2, pending2, wallet2 });
            save2.LoadForCurrentSession();
            var rec2 = new TwoPhaseCommercialReconciler(save2, pending2, claims2, new CounterFulfillmentPort(wallet2));
            Assert(rec2.ReconcileAllPending().Succeeded && wallet2.Value == 800, $"Duplicate grant on crash recovery! wallet={wallet2.Value}");
        }

        private static void StagedBoot_DependentTopologicalOrder_CycleDetection_And_ConsentGate()
        {
            var log = new List<string>();
            var steps = new IBootStep[]
            {
                // Intentionally lower Order (10), but depends on "platform" (Order 100)
                new TestDepStep("save", "Load Local Save", BootStage.Stage0_Blocking, 10, new[] { "platform" }, false, false, () => log.Add("save")),
                new TestDepStep("platform", "Init Platform", BootStage.Stage0_Blocking, 100, Array.Empty<string>(), false, false, () => log.Add("platform")),
                new TestDepStep("ads", "Warmup Ads", BootStage.Stage1_Background, 10, Array.Empty<string>(), requiresConsent: true, allowDegraded: true, () => log.Add("ads")),
                new TestDepStep("remote", "Fetch Remote", BootStage.Stage1_Background, 20, Array.Empty<string>(), requiresConsent: false, allowDegraded: true, () => throw new TimeoutException("net_down"))
            };

            var pipe = new StagedBootPipeline(steps, new DeniedConsent());
            pipe.RunStage0Async(_ => { log.Add("first_interactive"); return UniTask.CompletedTask; }).AsTask().GetAwaiter().GetResult();
            pipe.RunStage1BackgroundAsync().AsTask().GetAwaiter().GetResult();

            Assert(log.Count == 3 && log[0] == "platform" && log[1] == "save" && log[2] == "first_interactive",
                $"Unexpected boot order: [{string.Join(", ", log)}]");
            Assert(pipe.FirstInteractiveReached, "FirstInteractive not reached");

            // Cycle detection
            var cycThrown = false;
            try
            {
                _ = new StagedBootPipeline(new IBootStep[]
                {
                    new TestDepStep("a", "A", BootStage.Stage0_Blocking, 1, new[] { "b" }, false, false, () => { }),
                    new TestDepStep("b", "B", BootStage.Stage0_Blocking, 2, new[] { "a" }, false, false, () => { })
                });
            }
            catch (InvalidOperationException) { cycThrown = true; }
            Assert(cycThrown, "Boot step cycle must throw InvalidOperationException");
        }

        private static void WindowScope_100CyclesZeroSubscriptionLeak()
        {
            var bus = new StructEventBus();
            var scope = new WindowScope();
            var hits = 0;
            for (var i = 0; i < 100; i++)
            {
                scope.Track(bus.Subscribe<PingEvt>(_ => hits++));
                bus.Publish(new PingEvt(i));
                scope.CloseAndReset();
            }
            bus.Publish(new PingEvt(999));
            Assert(hits == 100 && scope.ActiveDisposableCount == 0, $"Subscription leak detected: hits={hits}, active={scope.ActiveDisposableCount}");
            scope.Dispose();
        }

        private static void ObjectPool_GenerationFencingAndLowMemoryTrim()
        {
            var destroyed = 0;
            var pool = new BoundedObjectPool<object>(maxIdle: 2, factory: () => new object(), onDestroy: _ => destroyed++);
            var h1 = pool.Rent();
            Assert(pool.Return(h1), "First return should succeed");
            Assert(!pool.Return(h1), "Stale return must fail");
            var h2 = pool.Rent();
            Assert(!pool.Return(h1), "Old generation handle must not return re-rented instance");
            Assert(pool.Return(h2), "Current handle should return");
            pool.TrimMemoryAsync(2, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            Assert(pool.IdleCount == 0 && destroyed == 1, "Low-memory trim failed");
        }

        private static void LocalAssetService_CoalescingLeaseAndEviction()
        {
            var assets = new LocalAssetService();
            var loads = 0;
            var unloads = 0;
            assets.RegisterLogicalAddress("ui/home", ct => { loads++; return UniTask.FromResult("home_asset"); }, _ => unloads++);

            using (var l1 = assets.LoadAsync<string>("ui/home").AsTask().GetAwaiter().GetResult())
            using (var l2 = assets.LoadAsync<string>("ui/home").AsTask().GetAwaiter().GetResult())
            {
                Assert(loads == 1 && l1.Asset == "home_asset" && l2.Asset == "home_asset", "Cache reuse failed");
            }

            assets.UnloadUnusedAsync().AsTask().GetAwaiter().GetResult();
            Assert(assets.CachedCount == 0 && unloads == 1, "Eviction failed");
        }

        private static void OperationTracer_CorrelatesByIdAndBoundsCapacity()
        {
            var clock = new ManualClock(1_000_000L);
            var tracer = new OperationTracer(clock, capacity: 4);
            var opA = OperationId.Compose("result", "101");
            var opB = OperationId.Compose("result", "102");

            tracer.Record(opA, "committed");
            clock.AdvanceMilliseconds(50);
            tracer.Record(opB, "committed");
            clock.AdvanceMilliseconds(50);
            tracer.Record(opA, "ad_dispatched");
            clock.AdvanceMilliseconds(50);
            tracer.Record(opA, "grant_committed");
            clock.AdvanceMilliseconds(50);
            tracer.Record(opA, "ui_notified");

            Assert(tracer.DroppedEntries == 1, $"Expected 1 dropped entry, got {tracer.DroppedEntries}");
            var aEntries = tracer.GetEntries(opA);
            Assert(aEntries.Count == 3 && aEntries[0].Stage == "ad_dispatched" && aEntries[2].Stage == "ui_notified", "Trace correlation failed");
        }

        private static void SteadyState_ZeroGcAllocationAcross1000Frames()
        {
            var bus = new StructEventBus();
            var pool = new BoundedObjectPool<DummyItem>(16, () => new DummyItem());
            var fsm = new StateMachine<int, DummyCtx>(new DummyCtx());
            fsm.Register(0, new DummyState());
            fsm.Register(1, new DummyState());
            fsm.TryTransition(0);

            long seen = 0;
            using var sub = bus.Subscribe<PingEvt>(e => seen += e.Seq);

            for (var i = 0; i < 64; i++)
            {
                bus.Publish(new PingEvt(i));
                var h = pool.Rent();
                pool.Return(h);
                fsm.TryTransition(i & 1);
                fsm.Tick(0.016f);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                bus.Publish(new PingEvt(i));
                var h = pool.Rent();
                pool.Return(h);
                fsm.TryTransition(i & 1);
                fsm.Tick(0.016f);
            }
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert(alloc == 0 && seen > 0 && fsm.TransitionCount > 1000, $"Expected 0 B steady-state GC, got {alloc} bytes.");
        }

        private static PlayerSessionService CreateSignedInSession(string player)
        {
            var s = new PlayerSessionService();
            s.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse(player)), true);
            return s;
        }

        private static void CommitValue(ShardedSaveService save, CounterModel m, long val)
        {
            using var b = save.BeginBatch(m.Bucket);
            m.Set(b, val);
            Assert(save.Commit(b).Succeeded, "Commit failed");
        }

        private sealed class CounterModel : ISaveableModel
        {
            public string SaveKey { get; }
            public int SchemaVersion { get; }
            public SaveBucket Bucket { get; }
            public long Value { get; private set; }

            public CounterModel(string key, SaveBucket bucket, int schemaVersion)
            {
                SaveKey = key; Bucket = bucket; SchemaVersion = schemaVersion;
            }

            public void Set(ISaveBatch b, long v) { Value = v; b.MarkDirty(this); }
            public void ResetToDefault() => Value = 0;
            public void Serialize(IBufferWriter<byte> w) => SaveBinaryIO.WriteInt64(w, Value);
            public void Deserialize(ReadOnlySpan<byte> p, int v)
            {
                var off = 0;
                Value = SaveBinaryIO.TryReadInt64(p, ref off, out var val) ? val : 0;
            }
        }

        private sealed class CounterFulfillmentPort : IRewardFulfillmentPort
        {
            private readonly CounterModel _wallet;
            public CounterFulfillmentPort(CounterModel wallet) => _wallet = wallet;
            public OperationResult PrepareGrantLocal(ISaveBatch b, RewardSpec r, string src, OperationId opId)
            {
                long sum = 0;
                for (var i = 0; i < r.Items.Count; i++) sum += r.Items[i].Amount;
                _wallet.Set(b, _wallet.Value + sum);
                return OperationResult.Completed(opId.Value);
            }
        }

        private sealed class AddOffsetMigrator : ISaveMigrator
        {
            private readonly long _offset;
            public string SaveKey { get; }
            public int FromVersion { get; }
            public int ToVersion { get; }

            public AddOffsetMigrator(string key, int from, int to, long offset)
            {
                SaveKey = key; FromVersion = from; ToVersion = to; _offset = offset;
            }

            public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
            {
                var off = 0;
                var val = SaveBinaryIO.TryReadInt64(oldPayload, ref off, out var v) ? v : 0;
                var w = new ArrayBufferWriter<byte>(8);
                SaveBinaryIO.WriteInt64(w, val + _offset);
                return w.WrittenSpan.ToArray();
            }
        }

        private sealed class TestDepStep : IDependentBootStep
        {
            private readonly Action _run;
            public string StepId { get; }
            public IReadOnlyList<string> DependsOn { get; }
            public string Description { get; }
            public BootStage Stage { get; }
            public int Order { get; }
            public bool RequiresPrivacyConsent { get; }
            public bool AllowDegradedFailure { get; }

            public TestDepStep(string id, string desc, BootStage stage, int order, IReadOnlyList<string> deps, bool requiresConsent, bool allowDegraded, Action run)
            {
                StepId = id; Description = desc; Stage = stage; Order = order;
                DependsOn = deps; RequiresPrivacyConsent = requiresConsent; AllowDegradedFailure = allowDegraded; _run = run;
            }

            public UniTask ExecuteAsync(CancellationToken ct) { _run(); return UniTask.CompletedTask; }
        }

        private sealed class DeniedConsent : IConsentService
        {
            public ConsentState CurrentState => ConsentState.Denied;
            public bool AllowsThirdPartySdks => false;
            public UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default) => UniTask.FromResult(ConsentState.Denied);
        }

        private readonly struct PingEvt { public readonly int Seq; public PingEvt(int seq) => Seq = seq; }
        private sealed class DummyItem { }
        private sealed class DummyCtx { }
        private sealed class DummyState : IState<DummyCtx>
        {
            public void OnEnter(DummyCtx c) { }
            public void OnTick(DummyCtx c, float dt) { }
            public void OnExit(DummyCtx c) { }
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
