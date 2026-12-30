using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Acme.BattlePass;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Commands;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Pooling;
using HCGF.Runtime.Save;
using HCGF.Runtime.Settings;
using HCGF.Runtime.StateMachine;
using HCGF.Runtime.Time;

namespace HCGF.Runtime.Tests
{
    internal static partial class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(Save_DualSlotCorruptionSelfHeals), Save_DualSlotCorruptionSelfHeals);
            Run(nameof(Save_UnknownModuleKeyPreservedVerbatim), Save_UnknownModuleKeyPreservedVerbatim);
            Run(nameof(Save_FailedAccountLoadBlocksWrites), Save_FailedAccountLoadBlocksWrites);
            Run(nameof(Save_MigrationBeyondTargetRejected), Save_MigrationBeyondTargetRejected);
            Run(nameof(Save_SchemaMigrationChainV1ToV3), Save_SchemaMigrationChainV1ToV3);
            Run(nameof(Save_BatchRollbackOnDisposeAndCapacityExceeded), Save_BatchRollbackOnDisposeAndCapacityExceeded);
            Run(nameof(Assets_TrimPreservesReacquiredEntry), Assets_TrimPreservesReacquiredEntry);
            Run(nameof(Pressure_FaultIsolation), Pressure_FaultIsolation);
            Run(nameof(Pressure_TeardownStopsFanout), Pressure_TeardownStopsFanout);
            Run(nameof(Bus_DuplicateHandlersKeepOrder), Bus_DuplicateHandlersKeepOrder);
            Run(nameof(Bus_BrokenDiagnosticsDoNotBreakPublish), Bus_BrokenDiagnosticsDoNotBreakPublish);
            Run(nameof(Queue_DisposeSuppressesLateFailure), Queue_DisposeSuppressesLateFailure);
            Run(nameof(Queue_BrokenObserverDoesNotHideFailure), Queue_BrokenObserverDoesNotHideFailure);
            Run(nameof(Session_DisposalStopsNotification), Session_DisposalStopsNotification);
            Run(nameof(Session_ObserverExceptionDoesNotBlockSiblingObservers), Session_ObserverExceptionDoesNotBlockSiblingObservers);
            Run(nameof(Boot_ResumeCancellationRetainsDependencies), Boot_ResumeCancellationRetainsDependencies);
            Run(nameof(Boot_StepTimeoutBlocksDependent), Boot_StepTimeoutBlocksDependent);
            Run(nameof(Boot_ConcurrentResumeDrainsNewlySkippedDependents), Boot_ConcurrentResumeDrainsNewlySkippedDependents);
            Run(nameof(Assets_CoalescedWaiterNeverResurrectsEvictedObject), Assets_CoalescedWaiterNeverResurrectsEvictedObject);
            Run(nameof(Save_FileBucketStoreIsolatesDelimiterAndCaseCollisions), Save_FileBucketStoreIsolatesDelimiterAndCaseCollisions);
            Run(nameof(Save_ResetProgressPreservesPinnedCommercialClaims), Save_ResetProgressPreservesPinnedCommercialClaims);
            Run(nameof(Kernel_MiniJsonReaderNullAndEmptyKeysSafe), Kernel_MiniJsonReaderNullAndEmptyKeysSafe);
            Run(nameof(SessionChanged_SnapshotsSwitchSignOutAndDispose), SessionChanged_SnapshotsSwitchSignOutAndDispose);
            Run(nameof(Session_DisposeFencesPendingSave), Session_DisposeFencesPendingSave);
            Run(nameof(Session_RejectReentrantSignIn), Session_RejectReentrantSignIn);
            Run(nameof(Save_OwnerSwitchFencesStaleBatch), Save_OwnerSwitchFencesStaleBatch);
            Run(nameof(Save_IndeterminateLockAndExactRetryRecovery), Save_IndeterminateLockAndExactRetryRecovery);
            Run(nameof(Save_FileBucketStoreRoundTripOnDisk), Save_FileBucketStoreRoundTripOnDisk);
            Run(nameof(StagedBoot_DependentTopologicalOrder_CycleDetection_And_ConsentGate), StagedBoot_DependentTopologicalOrder_CycleDetection_And_ConsentGate);
            Run(nameof(WindowScope_100CyclesZeroSubscriptionLeak), WindowScope_100CyclesZeroSubscriptionLeak);
            Run(nameof(ObjectPool_GenerationFencingAndLowMemoryTrim), ObjectPool_GenerationFencingAndLowMemoryTrim);
            Run(nameof(ObjectPool_CallbackFailure), ObjectPool_CallbackFailure);
            Run(nameof(LocalAssets_CancellationAndRecovery), LocalAssets_CancellationAndRecovery);
            Run(nameof(LocalAssetService_CoalescingLeaseAndEviction), LocalAssetService_CoalescingLeaseAndEviction);
            Run(nameof(OperationTracer_CorrelatesByIdAndBoundsCapacity), OperationTracer_CorrelatesByIdAndBoundsCapacity);
            Run(nameof(SteadyState_ZeroGcAllocationAcross1000Frames), SteadyState_ZeroGcAllocationAcross1000Frames);
            Run(nameof(CapabilityReadiness_FivePlusOneStates_And_Gate), CapabilityReadiness_FivePlusOneStates_And_Gate);
            Run(nameof(MultiProviderFanout_FaultIsolationSyncAndAsync), MultiProviderFanout_FaultIsolationSyncAndAsync);
            Run(nameof(L3_BehavioralContracts_BucketStores_AssetAndScene), L3_BehavioralContracts_BucketStores_AssetAndScene);
            Run(nameof(ScenarioD_BattlePass_RuntimeLifecycle_Migration_And_DeactivatePreserve), ScenarioD_BattlePass_RuntimeLifecycle_Migration_And_DeactivatePreserve);
            Run(nameof(ShutdownCoordinator_PriorityOrder_FaultIsolation_And_Idempotence), ShutdownCoordinator_PriorityOrder_FaultIsolation_And_Idempotence);
            Run(nameof(SerialAsyncQueue_FifoOrder_FaultIsolation_And_Cancel), SerialAsyncQueue_FifoOrder_FaultIsolation_And_Cancel);
            Run(nameof(TimerService_ScaledUnscaled_Repeat_Pause_Cancel_And_ZeroGc), TimerService_ScaledUnscaled_Repeat_Pause_Cancel_And_ZeroGc);
            Run(nameof(BootProgressEvent_MainThreadGuard_And_HcgfLog), BootProgressEvent_MainThreadGuard_And_HcgfLog);
            Run(nameof(RuntimeSettingsRegistry_BasePlatformOverrides_Specificity_And_DevFlag), RuntimeSettingsRegistry_BasePlatformOverrides_Specificity_And_DevFlag);
            Run(nameof(Wave1_PoolDiscard_SaveResetProgress_Rollback_And_SerialQueueCancelReenqueue), Wave1_PoolDiscard_SaveResetProgress_Rollback_And_SerialQueueCancelReenqueue);
            Run(nameof(Commands_LastStepCancellationRollsBack), Commands_LastStepCancellationRollsBack);
            Run(nameof(Commands_ThrowingGuardIsIsolated), Commands_ThrowingGuardIsIsolated);
            Run(nameof(Commands_FailingListenersCannotChangeOutcome), Commands_FailingListenersCannotChangeOutcome);
            Run(nameof(Commands_Composite_HistoryTransactions_Queue_And_Buffer), Commands_Composite_HistoryTransactions_Queue_And_Buffer);
            Run(nameof(Commands_MixedExpiry), Commands_MixedExpiry);
            Run(nameof(V2_GameSaveService_Update_AtomicCommit_Rollback_Idempotency_And_Recovery), V2_GameSaveService_Update_AtomicCommit_Rollback_Idempotency_And_Recovery);
            Run(nameof(V2_CoalescedSave_FlushesOnDemandPauseQuit_And_NeverDefersCommercial), V2_CoalescedSave_FlushesOnDemandPauseQuit_And_NeverDefersCommercial);
            Run(nameof(Save_ReplayWaitsForDurableClaim), Save_ReplayWaitsForDurableClaim);
            Run(nameof(Save_RejectsUnsupportedKeysBeforeEdit), Save_RejectsUnsupportedKeysBeforeEdit);
            Run(nameof(Save_SerializationFailureRollsBackEntireBatch), Save_SerializationFailureRollsBackEntireBatch);
            Run(nameof(Save_FlushBeforeSessionChange), Save_FlushBeforeSessionChange);
            Run(nameof(Save_FailedFlushRetainsSession), Save_FailedFlushRetainsSession);
            Run(nameof(V2_HcgfBootCoordinator_ThreeStageBoot_And_AutoSignIn), V2_HcgfBootCoordinator_ThreeStageBoot_And_AutoSignIn);
            Run(nameof(Boot_ConsentResumeEnablesCommercialModules), Boot_ConsentResumeEnablesCommercialModules);
            Run(nameof(V2_RuntimeNetworkStatus_TracksReachabilityAndFaults), V2_RuntimeNetworkStatus_TracksReachabilityAndFaults);

            Console.WriteLine($"HCGF Ultra Runtime L2/L3/L6 Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private sealed class AddValueCmd : IUndoableCommand, IConditionalCommand
        {
            private readonly int[] _state;
            private readonly int _delta;
            private readonly bool _canRun;
            private readonly bool _throwOnExec;

            public AddValueCmd(int[] state, int delta, bool canRun = true, bool throwOnExec = false)
            {
                _state = state;
                _delta = delta;
                _canRun = canRun;
                _throwOnExec = throwOnExec;
            }

            public bool CanExecute() => _canRun;
            public void Execute()
            {
                if (_throwOnExec) throw new InvalidOperationException("cmd_boom");
                _state[0] += _delta;
            }
            public void Undo() => _state[0] -= _delta;
        }

        private sealed class AsyncAddValueCmd : IAsyncUndoableCommand
        {
            private readonly int[] _state;
            private readonly int _delta;
            private readonly bool _throwOnExec;

            public AsyncAddValueCmd(int[] state, int delta, bool throwOnExec = false)
            {
                _state = state;
                _delta = delta;
                _throwOnExec = throwOnExec;
            }

            public async UniTask ExecuteAsync(CancellationToken ct = default)
            {
                await UniTask.Yield();
                ct.ThrowIfCancellationRequested();
                if (_throwOnExec) throw new InvalidOperationException("async_cmd_boom");
                _state[0] += _delta;
            }

            public async UniTask UndoAsync(CancellationToken ct = default)
            {
                await UniTask.Yield();
                _state[0] -= _delta;
            }
        }

        private sealed class EndStep : IAsyncUndoableCommand
        {
            public Action OnApply;
            public int Balance;
            public UniTask ExecuteAsync(CancellationToken ct = default)
            {
                Balance++;
                OnApply();
                return UniTask.CompletedTask;
            }
            public UniTask UndoAsync(CancellationToken ct = default)
            {
                ct.ThrowIfCancellationRequested();
                Balance--;
                return UniTask.CompletedTask;
            }
        }

        private sealed class BrokenGuard : ICommand, IConditionalCommand
        {
            public bool CanExecute() => throw new InvalidOperationException("bad_guard");
            public void Execute() => throw new InvalidOperationException("must not run");
        }

        private sealed class BrokenCompensation : IUndoableCommand, IAsyncUndoableCommand
        {
            public int Outstanding;
            public int Attempts;
            public void Execute() => Outstanding++;
            public void Undo()
            {
                Attempts++;
                throw new InvalidOperationException("undo_failed");
            }
            public UniTask ExecuteAsync(CancellationToken ct = default) { Execute(); return UniTask.CompletedTask; }
            public UniTask UndoAsync(CancellationToken ct = default) { Undo(); return UniTask.CompletedTask; }
        }

        private static void Commands_LastStepCancellationRollsBack()
        {
            using var queue = new CommandQueue();
            var value = new int[1];
            var broken = new BrokenCompensation();
            var sync = new CompositeCommand(new IUndoableCommand[] {
                new AddValueCmd(value, 1), broken, new AddValueCmd(value, 2, throwOnExec: true)
            });
            try { sync.Execute(); throw new Exception("missing sync failure"); }
            catch (InvalidOperationException e) when (e.Message == "cmd_boom") { }
            Assert(value[0] == 0 && broken.Attempts == 1 && broken.Outstanding == 1, "sync best effort rollback");

            var composite = new AsyncCompositeCommand(new IAsyncUndoableCommand[] {
                new AsyncAddValueCmd(value, 1), broken, new AsyncAddValueCmd(value, 2, throwOnExec: true)
            });
            try { composite.ExecuteAsync().AsTask().GetAwaiter().GetResult(); throw new Exception("missing async failure"); }
            catch (InvalidOperationException e) when (e.Message == "async_cmd_boom") { }
            Assert(value[0] == 0 && broken.Attempts == 2 && broken.Outstanding == 2, "async best effort rollback");

            var last = new EndStep { OnApply = queue.CancelCurrent };
            var failed = 0;
            queue.Observed += e => { if (e.Kind == CommandExecutionKind.Faulted) failed++; };
            queue.Enqueue(new AsyncCompositeCommand(new[] { last }));
            queue.DrainAsync().GetAwaiter().GetResult();
            Assert(last.Balance == 0 && failed == 1, "Cancellation from final step committed a partial turn");
        }

        private static void Commands_ThrowingGuardIsIsolated()
        {
            using var queue = new CommandQueue();
            var value = new int[1];
            var failed = 0;
            queue.Observed += e => { if (e.Error?.Message == "bad_guard") failed++; };
            queue.Enqueue(new BrokenGuard());
            queue.Enqueue(new AddValueCmd(value, 2));
            queue.DrainAsync().GetAwaiter().GetResult();
            Assert(value[0] == 2 && failed == 1, "Guard fault must respect ContinueOnFault");
        }

        private static void Commands_FailingListenersCannotChangeOutcome()
        {
            var value = new int[1];
            var events = new List<CommandExecutionEvent>();
            void Broken(CommandExecutionEvent _) => throw new Exception("listener");
            using var queue = new CommandQueue { ContinueOnFault = false };
            queue.Observed += Broken;
            queue.Observed += events.Add;
            queue.Enqueue(new AddValueCmd(value, 1));
            queue.Enqueue(new AddValueCmd(value, 9, throwOnExec: true));
            queue.Enqueue(new AddValueCmd(value, 2));
            try
            {
                queue.DrainAsync().GetAwaiter().GetResult();
                throw new Exception("Command error was swallowed");
            }
            catch (InvalidOperationException ex) when (ex.Message == "cmd_boom")
            {
                Assert(events.Count == 2 && events[0].Kind == CommandExecutionKind.Executed &&
                    events[1].Error == ex && value[0] == 1, "Command outcome was replaced by listener failure");
            }
            Assert(queue.PendingCount == 1 && !queue.IsRunning, "Expected stop on command error");
            queue.DrainAsync().GetAwaiter().GetResult();
            Assert(value[0] == 3 && events.Count == 3, "Resume repeated or lost a command");

            var history = new CommandHistory(4);
            int changes = 0;
            history.Changed += () => throw new Exception("change listener");
            history.Changed += () => changes++;
            history.Observed += Broken;
            history.Observed += events.Add;
            history.Execute(new AddValueCmd(value, 4));
            Assert(history.Undo() && history.Redo() && value[0] == 7 && changes == 3 && events.Count == 6,
                "History was interrupted by a listener");

            var clock = new ManualClock();
            var buffer = new CommandBuffer(clock);
            buffer.Observed += Broken;
            buffer.Observed += events.Add;
            int notifications = 0;
            void Once(CommandExecutionEvent _) { notifications++; buffer.Observed -= Once; }
            buffer.Observed += Once;
            buffer.Buffer(new AddValueCmd(value, 8), 1);
            buffer.Buffer(new AddValueCmd(value, 16));
            clock.AdvanceMilliseconds(2);
            Assert(buffer.TryConsumeAndExecute() && notifications == 1 && value[0] == 23 && events.Count == 8 &&
                events[6].Kind == CommandExecutionKind.Skipped && events[7].Kind == CommandExecutionKind.Executed,
                "Expiry or consumption interrupted by a listener");
        }

        private static void Commands_MixedExpiry()
        {
            var clock = new ManualClock(0, 1000);
            var state = new int[1];
            var buffer = new CommandBuffer(clock, 3);
            int skipped = 0;
            buffer.Observed += e => { if (e.Kind == CommandExecutionKind.Skipped) skipped++; };
            buffer.Buffer(new AddValueCmd(state, 1), 500);
            buffer.Buffer(new AddValueCmd(state, 10), 50);
            buffer.Buffer(new AddValueCmd(state, 100), 200);
            clock.AdvanceMilliseconds(50);
            buffer.Buffer(new AddValueCmd(state, 1000), 300);
            Assert(skipped == 1 && buffer.Count == 3, "expired middle entry not reclaimed");
            Assert(buffer.TryConsumeAndExecute() && state[0] == 1, "live head evicted");
            Assert(buffer.TryConsumeAndExecute() && state[0] == 101, "FIFO order lost");
            buffer.Buffer(new AddValueCmd(state, 2, canRun: false), 500);
            buffer.Buffer(new AddValueCmd(state, 20), 10);
            clock.AdvanceMilliseconds(10);
            Assert(buffer.TryConsumeAndExecute() && state[0] == 1101, "wrapped head lost");
            Assert(!buffer.TryConsumeAndExecute() && state[0] == 1101 && skipped == 3, "stale input executed");
            buffer.Buffer(new AddValueCmd(state, 1), long.MaxValue);
            Assert(buffer.TryConsumeAndExecute() && state[0] == 1102, "TTL overflow");
        }

        private static void Commands_Composite_HistoryTransactions_Queue_And_Buffer()
        {
            // 1. CompositeCommand atomic rollback on mid-step exception
            var state = new[] { 0 };
            var failingMacro = new CompositeCommand(new IUndoableCommand[]
            {
                new AddValueCmd(state, 10),
                new AddValueCmd(state, 5, throwOnExec: true)
            });
            var threw = false;
            try { failingMacro.Execute(); } catch (InvalidOperationException) { threw = true; }
            Assert(threw && state[0] == 0, $"CompositeCommand must rollback on failure, state={state[0]}");

            // 2. AsyncCompositeCommand atomic rollback on mid-step exception
            var asyncMacro = new AsyncCompositeCommand(new IAsyncUndoableCommand[]
            {
                new AsyncAddValueCmd(state, 7),
                new AsyncAddValueCmd(state, 3, throwOnExec: true)
            });
            var asyncThrew = false;
            try { asyncMacro.ExecuteAsync().GetAwaiter().GetResult(); } catch (InvalidOperationException) { asyncThrew = true; }
            Assert(asyncThrew && state[0] == 0, $"AsyncCompositeCommand must rollback on failure, state={state[0]}");

            // 3. CommandHistory: CanExecute skip + Transaction grouping + Rollback on dispose + Observed hook
            var history = new CommandHistory(capacity: 8);
            var observedKinds = new List<CommandExecutionKind>();
            history.Observed += e => observedKinds.Add(e.Kind);

            Assert(!history.Execute(new AddValueCmd(state, 99, canRun: false)) && state[0] == 0 && history.UndoCount == 0,
                "CanExecute()==false command must be skipped");
            Assert(observedKinds.Contains(CommandExecutionKind.Skipped), "Skipped event not observed");

            using (var tx = history.BeginTransaction())
            {
                history.Execute(new AddValueCmd(state, 10));
                history.Execute(new AddValueCmd(state, 20));
                tx.Commit();
            }
            Assert(state[0] == 30 && history.UndoCount == 1, "Committed transaction must group into 1 Undo entry");
            Assert(history.Undo() && state[0] == 0, "Single Undo must revert whole transaction");
            Assert(history.Redo() && state[0] == 30, "Single Redo must reapply whole transaction");

            using (var txRollback = history.BeginTransaction())
            {
                history.Execute(new AddValueCmd(state, 50));
                // Dispose without Commit -> automatic rollback
            }
            Assert(state[0] == 30 && history.UndoCount == 1, "Uncommitted transaction must rollback on Dispose");

            // 4. CommandQueue: sequential sync + async + pause/resume + fault isolation
            using var queue = new CommandQueue { ContinueOnFault = true };
            var log = new List<string>();
            queue.Enqueue(new AddValueCmd(state, 1));
            queue.Enqueue(new AsyncAddValueCmd(state, 2, throwOnExec: true));
            queue.Enqueue(new AsyncAddValueCmd(state, 4));
            queue.Pause();
            queue.DrainAsync().GetAwaiter().GetResult();
            Assert(queue.PendingCount == 3 && state[0] == 30, "Paused CommandQueue must not drain");
            queue.Resume();
            queue.DrainAsync().GetAwaiter().GetResult();
            Assert(queue.PendingCount == 0 && state[0] == 35, $"CommandQueue drain mismatch: state={state[0]}");

            // 5. CommandBuffer: TTL expiration and earliest valid consumption
            var clock = new ManualClock(0, 1000);
            var buffer = new CommandBuffer(clock, capacity: 4);
            buffer.Buffer(new AddValueCmd(state, 100), ttlMs: 50);
            buffer.Buffer(new AddValueCmd(state, 200), ttlMs: 200);
            clock.AdvanceMilliseconds(60); // first expires, second still valid
            Assert(buffer.TryConsumeAndExecute() && state[0] == 235 && buffer.Count == 0,
                $"CommandBuffer TTL consume failed: state={state[0]}, count={buffer.Count}");
            Assert(!buffer.TryConsumeAndExecute(), "Empty CommandBuffer must return false");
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
            Assert(save2.LastLoadHadCorruption, "Fallback silently hid a damaged slot.");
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

        private static void Save_FailedAccountLoadBlocksWrites()
        {
            var store = new InMemoryBucketStore();
            using var session = CreateSignedInSession("legacy");
            var old = new CounterModel("player", SaveBucket.HotProgress, 1);
            var writer = new ShardedSaveService(store, session, new[] { old });
            writer.LoadForCurrentSession();
            CommitValue(writer, old, 42);
            var legacy = session.Current.Scope;
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("other")), true);
            var hot = new CounterModel("player", SaveBucket.HotProgress, 2);
            var cold = new CounterModel("archive", SaveBucket.ColdArchive, 1);
            var reader = new ShardedSaveService(store, session, new[] { hot, cold });
            reader.LoadForCurrentSession();
            CommitValue(reader, cold, 77);
            session.SignIn(legacy, true);
            bool rejected = false;
            try { reader.LoadForCurrentSession(); }
            catch (InvalidOperationException e) when (e.Message.Contains("Missing ISaveMigrator")) { rejected = true; }
            Assert(rejected && !reader.IsLoaded, "Failed migration left the previous save writable.");
            Assert(cold.Value == 0, "Previous player's archive remained visible after a failed switch.");
            Assert(!reader.ResetProgress().Succeeded, "Reset accepted a partially loaded account.");
            bool blocked = false;
            try { using var batch = reader.BeginBatch(SaveBucket.ColdArchive); }
            catch (InvalidOperationException) { blocked = true; }
            Assert(blocked, "Partially loaded account accepted a batch.");
            writer.LoadForCurrentSession();
            Assert(old.Value == 42, "Failed load overwrote the legacy record.");
        }

        private static void Save_MigrationBeyondTargetRejected()
        {
            using var session = CreateSignedInSession("legacy");
            var store = new InMemoryBucketStore();
            var old = new CounterModel("version", SaveBucket.HotProgress, 1);
            var writer = new ShardedSaveService(store, session, new[] { old });
            writer.LoadForCurrentSession();
            CommitValue(writer, old, 5);
            var current = new CounterModel("version", SaveBucket.HotProgress, 2);
            var reader = new ShardedSaveService(store, session, new[] { current },
                new[] { new AddOffsetMigrator("version", 1, 3, 20) });
            bool rejected = false;
            try { reader.LoadForCurrentSession(); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && !reader.IsLoaded && current.Value == 0, "Migration overshot runtime schema.");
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

        private static void Assets_TrimPreservesReacquiredEntry()
        {
            var assets = new LocalAssetService();
            AssetLease<string> live = default;
            int unloaded = 0;
            void Unload(string key)
            {
                if (++unloaded == 1)
                    live = assets.LoadAsync<string>(key == "a" ? "b" : "a").GetAwaiter().GetResult();
            }
            foreach (string key in new[] { "a", "b" })
            {
                assets.RegisterLogicalAddress<string>(key, _ => UniTask.FromResult(key), Unload);
                assets.LoadAsync<string>(key).GetAwaiter().GetResult().Dispose();
            }
            assets.UnloadUnusedAsync().GetAwaiter().GetResult();
            Assert(unloaded == 1 && assets.CachedCount == 1 && live.IsValid, "Unloaded newly leased asset");
            live.Dispose();
            assets.UnloadUnusedAsync().GetAwaiter().GetResult();
            Assert(unloaded == 2 && assets.CachedCount == 0, "Released asset was not collected");
        }

        private sealed class PressureProbe : IMemoryPressureResponder
        {
            public int Order { get; set; }
            public Action Visit;
            public UniTask TrimMemoryAsync(int level, CancellationToken ct)
            {
                Visit();
                return UniTask.CompletedTask;
            }
        }

        private static void Pressure_FaultIsolation()
        {
            int calls = 0;
            using var pressure = new MemoryPressureService(new[]
            {
                new PressureProbe { Order = 10, Visit = () => calls++ },
                new PressureProbe { Order = 1, Visit = () => throw new Exception("trim failure") }
            }, ex => throw new Exception("reporter failure"));
            pressure.TrimMemoryAsync(1).GetAwaiter().GetResult();
            Assert(calls == 1, "Later responder skipped");
        }

        private static void Pressure_TeardownStopsFanout()
        {
            int calls = 0;
            MemoryPressureService pressure = null;
            pressure = new MemoryPressureService(new[]
            {
                new PressureProbe { Order = 1, Visit = () => pressure.Dispose() },
                new PressureProbe { Order = 10, Visit = () => calls++ }
            });
            pressure.TrimMemoryAsync(1).GetAwaiter().GetResult();
            pressure.TrimMemoryAsync(1).GetAwaiter().GetResult();
            Assert(calls == 0, "Responders reached after shutdown");
        }

        private static void Bus_DuplicateHandlersKeepOrder()
        {
            var bus = new StructEventBus();
            string log = "";
            Action<int> append = _ => log += "A";
            using var first = bus.Subscribe(append);
            using var middle = bus.Subscribe<int>(_ => log += "B");
            var last = bus.Subscribe(append);
            last.Dispose();
            bus.Publish(1);
            Assert(log == "AB", "Unsubscribed wrong handler: " + log);
        }

        private static void Bus_BrokenDiagnosticsDoNotBreakPublish()
        {
            var bus = new StructEventBus { ErrorHandler = ex => throw new Exception("diagnostic failure") };
            int received = 0;
            using var broken = bus.Subscribe<int>(_ => throw new Exception("handler failure"));
            using var next = bus.Subscribe<int>(_ => received++);
            bus.Publish(1);
            Assert(received == 1, "Lost event after diagnostic failure");
        }

        private static void Queue_DisposeSuppressesLateFailure()
        {
            var queue = new SerialAsyncQueue();
            var gate = new System.Threading.Tasks.TaskCompletionSource<bool>();
            int failures = 0;
            queue.StepFailed += _ => failures++;
            queue.Enqueue(async ct => { await gate.Task; throw new InvalidOperationException("old owner"); });
            queue.Dispose();
            gate.SetResult(true);
            queue.WaitIdleAsync().AsTask().GetAwaiter().GetResult();
            Assert(failures == 0, "Old step notified observers after disposal");
        }

        private static void Queue_BrokenObserverDoesNotHideFailure()
        {
            using var queue = new SerialAsyncQueue();
            int failures = 0;
            queue.StepFailed += ex => throw new Exception("broken observer");
            queue.StepFailed += ex => failures++;
            queue.Enqueue(ct => throw new Exception("step failure"));
            Assert(failures == 1, "Second observer missed failure");
        }

        private static void SessionChanged_SnapshotsSwitchSignOutAndDispose()
        {
            using var session = new PlayerSessionService();
            var changes = new List<PlayerSessionSnapshot>();
            void Observe(PlayerSessionSnapshot snapshot)
            {
                Assert(snapshot == session.Current, "Observer saw stale owner");
                changes.Add(snapshot);
            }

            session.SessionChanged += Observe;
            try
            {
                var guest = session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("guest")), false);
                var token = session.PlayerScope.Token;
                var owner = session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("alice")), true);
                Assert(changes.Count == 2 && changes[0] == guest && changes[1] == owner, "Missing sign-in or switch");
                Assert(guest.IsReady && !guest.IsAuthenticated && owner.IsAuthenticated &&
                    !guest.Epoch.Equals(owner.Epoch) && !session.IsCurrent(guest) && session.IsCurrent(owner) &&
                    token.IsCancellationRequested, "Switch did not invalidate the old snapshot and lifetime");
                session.SignOut();
                Assert(changes.Count == 3 && changes[2] == default && !session.IsCurrent(owner), "Sign-out snapshot");
            }
            finally { session.SessionChanged -= Observe; }

            var next = session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("alice")), true);
            Assert(changes.Count == 3 && !session.IsCurrent(changes[1]), "Observer leaked or old snapshot revived");
            var lastToken = session.PlayerScope.Token;
            session.SessionChanged += Observe;
            session.Dispose();
            Assert(lastToken.IsCancellationRequested && changes.Count == 3 && !session.IsCurrent(next) &&
                !session.Current.IsReady, "Dispose must invalidate without publishing another sign-out");
        }

        private static void Session_DisposeFencesPendingSave()
        {
            using var scopes = new LifecycleScopeRegistry();
            var session = new PlayerSessionService(scopes);
            var old = session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("alice")), true);
            var m = new CounterModel("c", SaveBucket.HotProgress, 1);
            var save = new ShardedSaveService(new InMemoryBucketStore(), session, new ISaveableModel[] { m });
            save.LoadForCurrentSession();
            using var batch = save.BeginBatch(SaveBucket.HotProgress);
            m.Set(batch, 42);
            var run = scopes.RunScope.Token;
            var game = scopes.GameSessionScope.Token;
            bool stale = false;
            using var registration = session.PlayerScope.Token.Register(() => stale = !session.IsCurrent(old));
            session.Dispose();
            session.Dispose();
            var result = save.Commit(batch);
            Assert(result.Reason == ErrorCode.OwnerChanged && m.Value == 0, "Closed session committed stale batch");
            Assert(stale && !session.Current.IsReady && run.IsCancellationRequested && game.IsCancellationRequested, "Session still live at disposal");
            Assert(!scopes.TransactionScope.Token.IsCancellationRequested, "Session cancelled transaction");
            try { session.SignIn(old.Scope, true); }
            catch (ObjectDisposedException) { return; }
            Assert(false, "Disposed session reopened");
        }

        private static void Session_RejectReentrantSignIn()
        {
            using var session = CreateSignedInSession("alice");
            var alice = session.Current;
            bool rejected = false;
            using var registration = session.PlayerScope.Token.Register(() =>
            {
                try { session.SignIn(alice.Scope, true); }
                catch (InvalidOperationException) { rejected = true; }
            });
            var bob = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bob"));
            var result = session.SignIn(bob, true);
            Assert(rejected && result.Scope.Equals(bob) && session.IsCurrent(result), "Stale cancellation callback replaced new owner");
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
            var scope = session.Current.Scope.StorageId;
            var pending = store.ReadSlotBytes(scope, SaveBucket.HotProgress, 1);
            var other = new CounterModel("c", SaveBucket.HotProgress, 1);
            var writer = new ShardedSaveService(store, session, new ISaveableModel[] { other });
            writer.LoadForCurrentSession();
            using (var b = writer.BeginBatch(SaveBucket.HotProgress))
            {
                other.Set(b, 88);
                Assert(writer.Commit(b).Succeeded, "Concurrent replacement failed");
            }
            Assert(!save.RetryPendingRecovery().Succeeded && save.RecoveryRequired, "Stale retry accepted a later active slot");
            bool refused = false;
            try { save.RollbackPendingRecovery(); } catch (IOException) { refused = true; }
            Assert(refused && save.RecoveryRequired, "Stale rollback must not overwrite newer progress");
            writer.LoadForCurrentSession();
            Assert(other.Value == 88, "Stale recovery damaged newer progress");

            // Recreate the original isolated fixture for the normal retry.
            store.DeleteScope(scope);
            store.WriteSlotBytes(scope, SaveBucket.HotProgress, 1, pending);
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

            var decision = new DeniedConsent();
            var pipe = new StagedBootPipeline(steps, decision);
            pipe.RunStage0Async(_ => { log.Add("first_interactive"); return UniTask.CompletedTask; }).AsTask().GetAwaiter().GetResult();
            pipe.RunStage1BackgroundAsync().AsTask().GetAwaiter().GetResult();

            Assert(log.Count == 3 && log[0] == "platform" && log[1] == "save" && log[2] == "first_interactive",
                $"Unexpected boot order: [{string.Join(", ", log)}]");
            Assert(pipe.FirstInteractiveReached, "FirstInteractive not reached");

            // Read the outcome history at a stage boundary. Steps in one wave may finish in any order.
            var history = new List<BootStepOutcome>(pipe.Outcomes);
            var platform = history.Find(x => x.Description == "Init Platform");
            var skipped = history.Find(x => x.Description == "Warmup Ads");
            var degraded = history.Find(x => x.Description == "Fetch Remote");
            Assert(history.Count == 4 && platform != null && platform.Stage == BootStage.Stage0_Blocking &&
                platform.Executed && !platform.SkippedForConsent && platform.DegradedError == null, "Blocking outcome");
            Assert(skipped != null && !skipped.Executed && skipped.SkippedForConsent &&
                skipped.DegradedError == null, "Deferred outcome");
            Assert(degraded != null && degraded.Executed && !degraded.SkippedForConsent &&
                degraded.DegradedError is TimeoutException { Message: "net_down" }, "Degraded outcome");

            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 0, "resumed without consent");
            decision.ApplyDecision(ConsentState.GrantedPersonalized);
            Assert(pipe.ResumeConsentGatedStepsAsync(new CancellationToken(true)).GetAwaiter().GetResult() == 0, "cancelled resume");
            Assert(pipe.Outcomes.Count == history.Count, "Denied or cancelled resume added an outcome");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 1 && log.Count == 4 && log[3] == "ads", "lost deferred step");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 0, "duplicate deferred step");
            Assert(pipe.Outcomes.Count == history.Count + 1 && pipe.Outcomes[history.IndexOf(skipped)] == skipped,
                "Recovery must append once and retain the original skip");
            var resumed = pipe.Outcomes[history.Count];
            Assert(resumed.Description == skipped.Description && resumed.Stage == BootStage.Stage1_Background &&
                resumed.Executed && !resumed.SkippedForConsent && resumed.DegradedError == null, "Recovered outcome");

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

        private static void ObjectPool_CallbackFailure()
        {
            foreach (var limit in new[] { 0, 1 })
            {
                int destroyed = 0;
                bool failRent = true, failReturn = false;
                var pool = new BoundedObjectPool<object>(limit, () => new object(),
                    _ => { if (failRent) throw new InvalidOperationException("rent"); },
                    _ => { if (failReturn) throw new InvalidOperationException("return"); },
                    _ => destroyed++);
                for (int i = 0; i < 2; i++)
                {
                    if (limit > 0 && i == 1) pool.PrewarmOne();
                    try { pool.Rent(); throw new Exception("rent error swallowed"); }
                    catch (InvalidOperationException ex) when (ex.Message == "rent") { }
                    Assert(pool.ActiveCount == 0 && pool.IdleCount == 0 && destroyed == i + 1, "failed rent leaked");
                }
                failRent = false;
                var stale = pool.Rent();
                failReturn = true;
                try { pool.Return(stale); throw new Exception("return error swallowed"); }
                catch (InvalidOperationException ex) when (ex.Message == "return") { }
                Assert(pool.ActiveCount == 0 && pool.IdleCount == 0 && destroyed == 3, "failed return recycled");
                failReturn = false;
                var clean = pool.Rent();
                Assert(!ReferenceEquals(clean.Item, stale.Item) && !pool.Return(stale) && pool.Return(clean), "stale handle");
                Assert(pool.SlotCapacityCount == 1, "slot leak");
            }

            BoundedObjectPool<object> nested = null;
            PoolHandle<object> during = default;
            nested = new BoundedObjectPool<object>(1, () => new object(),
                onReturn: _ => { if (!during.IsValid) during = nested.Rent(); });
            var first = nested.Rent();
            nested.Return(first);
            Assert(!ReferenceEquals(first.Item, during.Item), "rent observed unfinished return");
            Assert(nested.Return(during) && nested.IdleCount == 1 && nested.ActiveCount == 0, "nested return");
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

        private static void LocalAssets_CancellationAndRecovery()
        {
            var assets = new LocalAssetService(1);
            using var cancel = new CancellationTokenSource();
            var ready = new System.Threading.Tasks.TaskCompletionSource<string>();
            int loads = 0;
            assets.RegisterLogicalAddress<string>("shared", async ct =>
            {
                loads++;
                return await ready.Task;
            });
            var first = assets.LoadAsync<string>("shared", "first", cancel.Token).AsTask();
            var second = assets.LoadAsync<string>("shared", "second").AsTask();
            cancel.Cancel();
            Assert(first.IsCanceled && !second.IsCompleted, "Cancellation leaked to another waiter");
            ready.SetResult("ok");
            using (var active = second.GetAwaiter().GetResult())
            {
                var diag = assets.GetActiveLeaseDiagnostics();
                Assert(loads == 1 && active.Asset == "ok" && diag.Count == 1 && diag[0].RefCount == 1 &&
                    diag[0].Owners[0] == "second", "Cancelled wait retained a lease or started a second load");
            }
            try { assets.UnloadUnusedAsync(cancel.Token).AsTask().GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
            Assert(assets.CachedCount == 1, "Cancelled trim evicted assets");
            assets.UnloadUnusedAsync().AsTask().GetAwaiter().GetResult();
            int calls = 0;
            assets.RegisterLogicalAddress("empty", ct => UniTask.FromResult<string>(++calls == 1 ? null : "retry"));
            try { assets.LoadAsync<string>("empty").AsTask().GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { }
            Assert(assets.CachedCount == 0, "Null result poisoned cache");
            using var retry = assets.LoadAsync<string>("empty").AsTask().GetAwaiter().GetResult();
            Assert(retry.Asset == "retry", "Null result blocked a valid retry");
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
            using (var reloaded = assets.LoadAsync<string>("ui/home").AsTask().GetAwaiter().GetResult())
            {
                Assert(loads == 2, "Sync reload returned an evicted asset");
                assets.UnloadUnusedAsync().AsTask().GetAwaiter().GetResult();
                Assert(unloads == 1 && reloaded.IsValid, "Active lease evicted");
            }

            int attempts = 0;
            assets.RegisterLogicalAddress("retry", ct =>
            {
                if (++attempts == 1) throw new InvalidOperationException("temporary failure");
                return UniTask.FromResult("recovered");
            });
            try { assets.LoadAsync<string>("retry").AsTask().GetAwaiter().GetResult(); }
            catch (InvalidOperationException ex) when (ex.Message == "temporary failure") { }
            using var retry = assets.LoadAsync<string>("retry").AsTask().GetAwaiter().GetResult();
            Assert(attempts == 2 && retry.Asset == "recovered", "Failed load poisoned subsequent requests");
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

        private sealed class DeniedConsent : IPrivacy
        {
            public ConsentState CurrentState { get; private set; } = ConsentState.Denied;
            public bool AllowsThirdPartySdks => CurrentState == ConsentState.GrantedPersonalized;
            public void ApplyDecision(ConsentState state) => CurrentState = state;
            public UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default) => UniTask.FromResult(CurrentState);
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

        private sealed class LegacyBattlePassV1Model : ISaveableModel
        {
            public string SaveKey => BattlePassSaveModel.Key;
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.HotProgress;
            public int SeasonId { get; set; } = 3;
            public int Xp { get; set; } = 250;
            public void ResetToDefault() { SeasonId = 1; Xp = 0; }
            public void Serialize(IBufferWriter<byte> w) { SaveBinaryIO.WriteInt32(w, SeasonId); SaveBinaryIO.WriteInt32(w, Xp); }
            public void Deserialize(ReadOnlySpan<byte> p, int v) { }
        }

        private static void CapabilityReadiness_FivePlusOneStates_And_Gate()
        {
            var svc = new CapabilityReadinessService();
            Assert(svc.GetModuleState("unseen.mod") == ModuleLifecycleState.Available, "Expected Available");

            svc.RegisterKnownInstalled("opt.mod");
            Assert(svc.GetModuleState("opt.mod") == ModuleLifecycleState.Installed, "Expected Installed");

            svc.SeedFromBootstrap(new[] { "hcgf.runtime.core", "acme.battlepass" }, new[] { "disabled.mod" });
            Assert(svc.GetModuleState("hcgf.runtime.core") == ModuleLifecycleState.Registered, "Expected Registered");
            Assert(svc.GetModuleState("disabled.mod") == ModuleLifecycleState.Deactivated, "Expected Deactivated");

            var gateOpen = false;
            svc.BindCapability<ISaveService>("hcgf.runtime.core", () => gateOpen);
            svc.BindCapability<IBattlePassService>("disabled.mod");

            Assert(!svc.QueryCapability<ISaveService>().IsOperational, "Registered must not be operational yet");
            svc.MarkAllRegisteredReady();
            Assert(svc.GetModuleState("hcgf.runtime.core") == ModuleLifecycleState.Ready, "Expected Ready");
            Assert(!svc.QueryCapability<ISaveService>().IsOperational, "Ready must NOT be operational until Enabled (Ch 4.4)");

            svc.MarkAllReadyEnabled();
            Assert(svc.GetModuleState("hcgf.runtime.core") == ModuleLifecycleState.Enabled, "Expected Enabled");
            Assert(!svc.QueryCapability<ISaveService>().IsOperational, "Closed runtime gate must block operational readiness even when Enabled");

            gateOpen = true;
            Assert(svc.QueryCapability<ISaveService>().IsOperational, "Open gate on Enabled must be operational");

            var policyAllowed = false;
            svc.SetProductPolicyPredicate("hcgf.runtime.core", () => policyAllowed);
            Assert(!svc.QueryCapability<ISaveService>().IsOperational, "Product policy gate false must suppress operational readiness");
            policyAllowed = true;
            Assert(svc.QueryCapability<ISaveService>().IsOperational, "Product policy gate true must restore operational readiness");

            var deactStatus = svc.QueryCapability<IBattlePassService>();
            Assert(deactStatus.State == ModuleLifecycleState.Deactivated && !deactStatus.IsOperational, "Expected Deactivated status");
        }

        private static void MultiProviderFanout_FaultIsolationSyncAndAsync()
        {
            var called = new List<string>();
            var errors = new List<string>();
            var providers = new Action[]
            {
                () => called.Add("p1"),
                () => throw new InvalidOperationException("p2_boom"),
                () => called.Add("p3")
            };

            var okCount = MultiProviderFanout.InvokeEach(providers, p => p(), (p, ex) => errors.Add(ex.Message));
            Assert(okCount == 2 && called.Count == 2 && called[0] == "p1" && called[1] == "p3", "Sync fanout must isolate p2 failure");
            Assert(errors.Count == 1 && errors[0] == "p2_boom", "Expected captured p2 error");

            called.Clear();
            errors.Clear();
            var asyncOk = MultiProviderFanout.InvokeEachAsync(
                providers,
                (p, ct) => { p(); return UniTask.CompletedTask; },
                (p, ex) => errors.Add(ex.Message)).GetAwaiter().GetResult();
            Assert(asyncOk == 2 && called.Count == 2 && errors.Count == 1, "Async fanout must isolate p2 failure");
        }

        private static void L3_BehavioralContracts_BucketStores_AssetAndScene()
        {
            // Verify identical L3 contract across BOTH InMemoryBucketStore AND FileBucketStore
            VerifyBucketStoreContract(new InMemoryBucketStore());

            var tmp = Path.Combine(Path.GetTempPath(), "hcgf-ultra-l3-" + Guid.NewGuid().ToString("N"));
            try { VerifyBucketStoreContract(new FileBucketStore(tmp)); }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }

            // SceneService contract: duplicate additive rejected, single resets set, shutdown rejects new loads
            var scene = new LocalSceneService();
            scene.LoadSceneAsync("Boot", SceneLoadMode.Single).GetAwaiter().GetResult();
            scene.LoadSceneAsync("HUD", SceneLoadMode.Additive).GetAwaiter().GetResult();
            var dupThrown = false;
            try { scene.LoadSceneAsync("HUD", SceneLoadMode.Additive).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { dupThrown = true; }
            Assert(dupThrown, "Duplicate additive scene load must throw");
            scene.UnloadSceneAsync("HUD").GetAwaiter().GetResult();
            scene.ShutdownAsync().GetAwaiter().GetResult();
            var shutdownThrown = false;
            try { scene.LoadSceneAsync("Next", SceneLoadMode.Single).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { shutdownThrown = true; }
            Assert(shutdownThrown, "Load after ShutdownAsync must throw");
        }

        private static void VerifyBucketStoreContract(ISaveBucketStore store)
        {
            const string owner = "l3_owner";
            Assert(store.ReadSlotBytes(owner, SaveBucket.HotProgress, 0) == null, "Fresh slot must be null");

            var data0 = new byte[] { 1, 2, 3, 4 };
            var data1 = new byte[] { 9, 8, 7 };
            Assert(store.WriteSlotBytes(owner, SaveBucket.HotProgress, 0, data0) == BucketWriteOutcome.Succeeded, "Slot 0 write failed");
            Assert(store.WriteSlotBytes(owner, SaveBucket.HotProgress, 1, data1) == BucketWriteOutcome.Succeeded, "Slot 1 write failed");

            var read0 = store.ReadSlotBytes(owner, SaveBucket.HotProgress, 0);
            var read1 = store.ReadSlotBytes(owner, SaveBucket.HotProgress, 1);
            Assert(read0 != null && read0.Length == 4 && read0[3] == 4, "Slot 0 mismatch");
            Assert(read1 != null && read1.Length == 3 && read1[0] == 9, "Slot 1 mismatch");

            var overwrite = new byte[] { 42, 43 };
            Assert(store.WriteSlotBytes(owner, SaveBucket.HotProgress, 0, overwrite) == BucketWriteOutcome.Succeeded, "Overwrite failed");
            var readOver = store.ReadSlotBytes(owner, SaveBucket.HotProgress, 0);
            Assert(readOver != null && readOver.Length == 2 && readOver[0] == 42, "Overwrite read mismatch");

            store.DeleteScope(owner);
            Assert(store.ReadSlotBytes(owner, SaveBucket.HotProgress, 0) == null, "DeleteScope must clear slots");
        }

        private static void ScenarioD_BattlePass_RuntimeLifecycle_Migration_And_DeactivatePreserve()
        {
            var store = new InMemoryBucketStore();
            var session = CreateSignedInSession("bp_player");

            // 1. Seed a legacy v1 BattlePass save payload
            var legacy = new LegacyBattlePassV1Model();
            var sLegacy = new ShardedSaveService(store, session, new ISaveableModel[] { legacy });
            sLegacy.LoadForCurrentSession();
            using (var b = sLegacy.BeginBatch(SaveBucket.HotProgress))
            {
                legacy.SeasonId = 4;
                legacy.Xp = 220;
                b.MarkDirty(legacy);
                Assert(sLegacy.Commit(b).Succeeded, "Legacy v1 commit failed");
            }

            // 2. Load v2 BattlePass with its own migrator, WITHOUT any Economy module (optionalFulfillment == null)
            var bpModel = new BattlePassSaveModel();
            var claims = new LocalClaimLedgerModel();
            var sV2 = new ShardedSaveService(
                store, session,
                new ISaveableModel[] { bpModel, claims },
                new ISaveMigrator[] { new BattlePassV1ToV2Migrator() });
            sV2.LoadForCurrentSession();
            Assert(bpModel.SeasonId == 4 && bpModel.Xp == 220, $"v1->v2 migration failed: s={bpModel.SeasonId}, xp={bpModel.Xp}");

            var bpNoEcon = new BattlePassService(bpModel, sV2, claims, optionalFulfillment: null);
            Assert(bpNoEcon.CurrentTier == 2, "Expected tier 2");
            Assert(bpNoEcon.ClaimTier(1, OperationId.Compose("bp", "t1")).Succeeded, "Standalone claim tier 1 failed");
            Assert(bpNoEcon.IsTierClaimed(1), "Tier 1 should be claimed");

            // 3. Re-run WITH optional Economy fulfillment port -> tier 2 grants 100 coins atomically
            var wallet = new CounterModel("wallet.coins", SaveBucket.HotProgress, 1);
            var sEcon = new ShardedSaveService(store, session, new ISaveableModel[] { bpModel, claims, wallet });
            sEcon.LoadForCurrentSession();
            var bpWithEcon = new BattlePassService(bpModel, sEcon, claims, new CounterFulfillmentPort(wallet));
            Assert(bpWithEcon.ClaimTier(2, OperationId.Compose("bp", "t2")).Succeeded, "Economy claim tier 2 failed");
            Assert(wallet.Value == 100 && bpWithEcon.IsTierClaimed(2), "Expected 100 coins granted for tier 2");

            // 4. Safe Deactivation: reload WITHOUT BattlePassSaveModel, mutate unrelated wallet, commit
            var walletOnly = new CounterModel("wallet.coins", SaveBucket.HotProgress, 1);
            var claimsOnly = new LocalClaimLedgerModel();
            var sDeact = new ShardedSaveService(store, session, new ISaveableModel[] { walletOnly, claimsOnly });
            sDeact.LoadForCurrentSession();
            CommitValue(sDeact, walletOnly, 999);

            // 5. Reactivate BattlePass: Season 4, XP 220, Tiers 1 & 2 MUST still be intact!
            var bpRe = new BattlePassSaveModel();
            var walletRe = new CounterModel("wallet.coins", SaveBucket.HotProgress, 1);
            var claimsRe = new LocalClaimLedgerModel();
            var sRe = new ShardedSaveService(store, session, new ISaveableModel[] { bpRe, walletRe, claimsRe });
            sRe.LoadForCurrentSession();
            var bpAfter = new BattlePassService(bpRe, sRe, claimsRe);
            Assert(bpAfter.SeasonId == 4 && bpAfter.CurrentXp == 220 && bpAfter.IsTierClaimed(1) && bpAfter.IsTierClaimed(2) && walletRe.Value == 999,
                "Deactivated third-party BattlePass save data was not preserved verbatim!");
        }

        private static void ShutdownCoordinator_PriorityOrder_FaultIsolation_And_Idempotence()
        {
            var coord = new ShutdownCoordinator();
            var order = new List<string>();
            coord.Register(20, "scenes", _ => { order.Add("scenes"); return UniTask.CompletedTask; });
            coord.Register(10, "save_flush", _ => { order.Add("save_flush"); return UniTask.CompletedTask; });
            coord.Register(15, "faulty_sdk", _ => throw new InvalidOperationException("sdk_boom"));
            coord.Register(20, "analytics", _ => { order.Add("analytics"); return UniTask.CompletedTask; });

            coord.ShutdownAsync().AsTask().GetAwaiter().GetResult();
            coord.ShutdownAsync().AsTask().GetAwaiter().GetResult(); // idempotent second call

            Assert(coord.IsShuttingDown && coord.IsCompleted, "ShutdownCoordinator did not complete.");
            Assert(order.Count == 3 && order[0] == "save_flush" && order[1] == "scenes" && order[2] == "analytics",
                $"Unexpected shutdown order: [{string.Join(", ", order)}]");
            Assert(coord.Errors.Count == 1 && coord.Errors[0].StepName == "faulty_sdk", "Fault isolation failed.");
            Assert(coord.ExecutedSteps.Count == 4, "Expected all 4 steps accounted for.");
        }

        private static void SerialAsyncQueue_FifoOrder_FaultIsolation_And_Cancel()
        {
            using var queue = new SerialAsyncQueue();
            var log = new List<string>();
            var failures = 0;
            queue.StepFailed += _ => failures++;

            queue.Enqueue(async ct => { await UniTask.Delay(10); log.Add("first"); });
            queue.Enqueue(_ => throw new InvalidOperationException("step2_boom"));
            queue.Enqueue(_ => { log.Add("third"); return UniTask.CompletedTask; });

            queue.WaitIdleAsync().AsTask().GetAwaiter().GetResult();
            Assert(log.Count == 2 && log[0] == "first" && log[1] == "third" && failures == 1,
                $"SerialAsyncQueue FIFO/fault isolation mismatch: log=[{string.Join(",", log)}], failures={failures}");

            var cancelledRan = false;
            var gate = new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            queue.Enqueue(async ct =>
            {
                using (ct.Register(() => gate.TrySetCanceled(ct)))
                {
                    await gate.Task;
                }
            });
            queue.Enqueue(_ => { cancelledRan = true; return UniTask.CompletedTask; });
            queue.Cancel();
            queue.WaitIdleAsync().AsTask().GetAwaiter().GetResult();
            Assert(!cancelledRan && queue.PendingCount == 0 && !queue.IsRunning, "Cancel must clear queued steps.");
        }

        private static void TimerService_ScaledUnscaled_Repeat_Pause_Cancel_And_ZeroGc()
        {
            var timers = new TimerService(8);
            int unexpected = 0;
            var stale = timers.Schedule(1f, () => unexpected++);
            timers.ScheduleRepeating(1f, () => unexpected++);
            timers.CancelAll();
            timers.Tick(2, 2);
            Assert(!timers.IsActive(stale) && timers.ActiveCount == 0 && unexpected == 0, "cancel all");
            var scaledHits = 0;
            var unscaledHits = 0;
            var repeatHits = 0;

            var hScaled = timers.Schedule(1.0f, () => scaledHits++, unscaled: false);
            var hUnscaled = timers.Schedule(0.5f, () => unscaledHits++, unscaled: true);
            var hRepeat = timers.ScheduleRepeating(0.5f, () => repeatHits++, initialDelaySeconds: 0.5f, unscaled: false);

            Assert(timers.ActiveCount == 3 && timers.IsActive(hScaled), "Timer activation failed.");

            // Pause repeating timer for first 0.5s tick; time scale = 0, unscaled = 0.6s
            Assert(timers.Pause(hRepeat), "Pause failed.");
            timers.Tick(scaledDeltaSeconds: 0f, unscaledDeltaSeconds: 0.6f);
            Assert(unscaledHits == 1 && scaledHits == 0 && repeatHits == 0, "Unscaled vs scaled tick mismatch.");
            Assert(!timers.IsActive(hUnscaled) && !timers.Cancel(hUnscaled), "Completed handle must reject stale Cancel.");

            Assert(timers.Resume(hRepeat), "Resume failed.");
            timers.Tick(0.5f, 0.5f);
            Assert(repeatHits == 1 && scaledHits == 0, "Repeating timer first tick failed.");
            timers.Tick(0.5f, 0.5f);
            Assert(repeatHits == 2 && scaledHits == 1, "Scaled one-shot or second repeat failed.");

            Assert(timers.Cancel(hRepeat) && !timers.Cancel(hRepeat), "Repeat cancel idempotency failed.");
            timers.Tick(1.0f, 1.0f);
            Assert(repeatHits == 2 && timers.ActiveCount == 0, "Cancelled timer fired.");

            // A callback can recycle a later slot. Its new deadline starts after this tick.
            var clock = new TimerService();
            var replaced = default(HCGF.Contracts.Time.TimerHandle);
            int hits = 0;
            clock.Schedule(1f, () =>
            {
                clock.Cancel(replaced);
                clock.Schedule(.5f, () => hits++);
            });
            replaced = clock.Schedule(2f, () => hits += 10);
            clock.Tick(1f, 1f);
            Assert(hits == 0 && clock.ActiveCount == 1, "New timer consumed elapsed time before it existed.");
            clock.Tick(.5f, .5f);
            Assert(hits == 1 && clock.ActiveCount == 0, "Recycled timer did not respect the next tick.");

            // Steady-state 0 GC verification across 1,000 schedule+tick cycles
            Action noop = () => { };
            for (var i = 0; i < 16; i++)
            {
                timers.Schedule(0.1f, noop);
                timers.Tick(0.2f, 0.2f);
            }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                timers.Schedule(0.1f, noop);
                timers.Tick(0.2f, 0.2f);
            }
            var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert(alloc == 0 && timers.ActiveCount == 0, $"TimerService allocated {alloc} bytes in steady state!");
        }

        private static void BootProgressEvent_MainThreadGuard_And_HcgfLog()
        {
            // 1. BootProgressEvent
            var bus = new StructEventBus();
            var events = new List<BootProgressEvent>();
            using var sub = bus.Subscribe<BootProgressEvent>(e => events.Add(e));
            var steps = new IBootStep[]
            {
                new TestDepStep("s1", "Step 1", BootStage.Stage0_Blocking, 1, Array.Empty<string>(), false, false, () => { }),
                new TestDepStep("s2", "Step 2", BootStage.Stage0_Blocking, 2, new[] { "s1" }, false, false, () => { })
            };
            var pipe = new StagedBootPipeline(steps, null, bus);
            pipe.RunStage0Async(_ => UniTask.CompletedTask).AsTask().GetAwaiter().GetResult();
            Assert(events.Count == 2 && events[0].CompletedSteps == 1 && events[0].TotalSteps == 2 &&
                   Math.Abs(events[0].Progress - 0.5f) < 0.001f && events[1].CompletedSteps == 2 &&
                   Math.Abs(events[1].Progress - 1.0f) < 0.001f && events[1].StepDescription == "Step 2",
                $"BootProgressEvent sequence mismatch: count={events.Count}");

            // 2. MainThreadGuard
            MainThreadGuard.Initialize();
            try
            {
                Assert(MainThreadGuard.IsInitialized && MainThreadGuard.IsMainThread, "MainThreadGuard should match main thread.");
                MainThreadGuard.AssertMainThread("MainCheck");

                var bgThrew = false;
                var bgIsMain = true;
                var thread = new Thread(() =>
                {
                    bgIsMain = MainThreadGuard.IsMainThread;
                    try { MainThreadGuard.AssertMainThread("BgCheck"); }
                    catch (InvalidOperationException) { bgThrew = true; }
                });
                thread.Start();
                thread.Join();
                Assert(!bgIsMain && bgThrew, "MainThreadGuard failed to reject background thread.");
            }
            finally
            {
                MainThreadGuard.ResetForTest();
            }

            // 3. HcgfLog filtering & sink
            var logged = new List<(HcgfLogLevel Level, string Cat, string Msg)>();
            var prevLevel = HcgfLog.GetMinLevel();
            try
            {
                HcgfLog.SetSink((lvl, cat, msg, _) => logged.Add((lvl, cat, msg)));
                HcgfLog.SetMinLevel(HcgfLogLevel.Warning);
                HcgfLog.Verbose("Boot", "v");
                HcgfLog.Info("Boot", "i");
                HcgfLog.Warning("Boot", "w");
                HcgfLog.Error("Boot", "e");
                Assert(logged.Count == 2 && logged[0].Level == HcgfLogLevel.Warning && logged[1].Level == HcgfLogLevel.Error,
                    $"HcgfLog filter mismatch: count={logged.Count}");
            }
            finally
            {
                HcgfLog.SetSink(null);
                HcgfLog.SetMinLevel(prevLevel);
            }
        }

        private sealed class EndpointSettings
        {
            public string Url { get; set; } = "default";
        }

        private static void RuntimeSettingsRegistry_BasePlatformOverrides_Specificity_And_DevFlag()
        {
            var reg = new RuntimeSettingsRegistry()
                .RegisterBase(new AppRuntimeSettings { GameId = "com.acme.game", TargetFrameRate = 240 })
                .RegisterBase(new EndpointSettings { Url = "https://prod.example.com" })
                .RegisterOverride(HcgfPlatforms.NativeApp, new EndpointSettings { Url = "https://native.example.com" })
                .RegisterOverride(HcgfPlatforms.Ios, new EndpointSettings { Url = "https://ios.example.com" })
                .RegisterOverride(HcgfPlatforms.WeChatMiniGame | HcgfPlatforms.DevelopmentBuild, new EndpointSettings { Url = "https://wx-dev.example.com" })
                .RegisterOverride(HcgfPlatforms.DevelopmentBuild, new EndpointSettings { Url = "https://any-dev.example.com" });

            // Base + clamping
            var androidCtx = new RuntimeModuleInstallContext(HcgfPlatforms.Android, false, reg);
            var app = androidCtx.GetSettingsOrDefault<AppRuntimeSettings>();
            Assert(app.GameId == "com.acme.game" && app.ClampTargetFrameRate() == 120, "AppRuntimeSettings base/clamp failed.");

            // Specificity: Ios (1 bit) beats NativeApp (2 bits), Android gets NativeApp
            Assert(reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.Android).Url == "https://native.example.com", "NativeApp override failed.");
            Assert(reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.Ios).Url == "https://ios.example.com", "Ios specificity failed.");
            Assert(reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.DouyinMiniGame).Url == "https://prod.example.com", "Base fallback failed.");

            // Dev flag isolation: WeChat+Dev must NOT leak into Android+Dev!
            var wxDev = reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.WeChatMiniGame | HcgfPlatforms.DevelopmentBuild);
            Assert(wxDev.Url == "https://wx-dev.example.com", $"WeChat+Dev override mismatch: {wxDev.Url}");
            var wxRel = reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.WeChatMiniGame);
            Assert(wxRel.Url == "https://prod.example.com", $"WeChat+Dev leaked into WeChat Release: {wxRel.Url}");
            var dyDev = reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.DouyinMiniGame | HcgfPlatforms.DevelopmentBuild);
            Assert(dyDev.Url == "https://any-dev.example.com", $"Pure DevelopmentBuild override mismatch: {dyDev.Url}");

            // Explicit higher priority overrides specificity
            reg.RegisterOverride(HcgfPlatforms.All, new EndpointSettings { Url = "https://forced.example.com" }, priority: 100);
            Assert(reg.GetOrDefault<EndpointSettings>(HcgfPlatforms.Ios).Url == "https://forced.example.com", "Priority override failed.");
        }

        private static void Wave1_PoolDiscard_SaveResetProgress_Rollback_And_SerialQueueCancelReenqueue()
        {
            // 1. BoundedObjectPool.Discard must NOT push discarded slot back to idle stack
            var seq = 0;
            var pool = new BoundedObjectPool<object>(maxIdle: 4, factory: () => new object(), onDestroy: _ => seq++);
            var h1 = pool.Rent();
            Assert(pool.Discard(in h1) && pool.IdleCount == 0 && pool.ActiveCount == 0 && seq == 1, "Discard should not return to idle.");
            var h2 = pool.Rent();
            Assert(!ReferenceEquals(h1.Item, h2.Item), "Discard failed: re-rented discarded instance.");

            // 2. ShardedSaveService.ResetProgress resets HotProgress while preserving CommercialLedger
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("reset_p1")), true);
            var claims = new LocalClaimLedgerModel();
            var commLedger = new CounterModel("test.commercial.ledger", SaveBucket.CommercialLedger, 1);
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims, commLedger });
            save.LoadForCurrentSession();

            using (var hb = save.BeginBatch(SaveBucket.HotProgress))
            {
                claims.TryReserveOnce(hb, OperationId.Compose("lv", "1"));
                Assert(save.Commit(hb).Succeeded, "HotProgress commit failed");
            }
            using (var cb = save.BeginBatch(SaveBucket.CommercialLedger))
            {
                commLedger.Set(cb, 10);
                Assert(save.Commit(cb).Succeeded, "CommercialLedger commit failed");
            }
            Assert(save.ResetProgress(preserveCommercialLedger: true).Succeeded, "ResetProgress failed");
            Assert(!claims.HasClaimed(OperationId.Compose("lv", "1")), "HotProgress was not cleared by ResetProgress");
            Assert(commLedger.Value == 10, "CommercialLedger was unexpectedly wiped by ResetProgress!");

            // 3. RollbackPendingRecovery unlocks Indeterminate bucket cleanly
            store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                claims.TryReserveOnce(b, OperationId.Compose("lv", "indet"));
                var r = save.Commit(b);
                Assert(r.Status == SaveCommitStatus.Indeterminate && save.RecoveryRequired, "Expected Indeterminate");
            }
            save.RollbackPendingRecovery();
            Assert(!save.RecoveryRequired && !claims.HasClaimed(OperationId.Compose("lv", "indet")), "RollbackPendingRecovery failed");

            save.LoadForCurrentSession();
            Assert(!claims.HasClaimed(OperationId.Compose("lv", "indet")), "Rolled-back claim returned after reload");

            // 4. SerialAsyncQueue Cancel + immediate Enqueue must execute newly enqueued step
            using var queue = new SerialAsyncQueue();
            var started = new System.Threading.Tasks.TaskCompletionSource<bool>();
            var ranAfterCancel = false;
            queue.Enqueue(async ct =>
            {
                started.TrySetResult(true);
                await Cysharp.Threading.Tasks.UniTask.Delay(TimeSpan.FromSeconds(5), ct);
            });
            started.Task.GetAwaiter().GetResult();
            queue.Cancel();
            queue.Enqueue(_ => { ranAfterCancel = true; return Cysharp.Threading.Tasks.UniTask.CompletedTask; });
            queue.WaitIdleAsync().AsTask().Wait(2000);
            Assert(ranAfterCancel, "SerialAsyncQueue dropped item enqueued immediately after Cancel()!");
        }

        private sealed class V2DemoPrefs : ISaveableModel
        {
            public string SaveKey => "v2.prefs";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.Prefs;
            public string Lang { get; set; } = "en";
            public void ResetToDefault() => Lang = "en";
            public void Serialize(IBufferWriter<byte> w) => SaveBinaryIO.WriteString(w, Lang);
            public void Deserialize(ReadOnlySpan<byte> p, int v) { int o = 0; Lang = SaveBinaryIO.TryReadString(p, ref o, out var s) ? s : "en"; }
        }

        private sealed class V2DemoProgress : ISaveableModel
        {
            public string SaveKey => "v2.progress";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.HotProgress;
            public int Level { get; set; }
            public void ResetToDefault() => Level = 0;
            public void Serialize(IBufferWriter<byte> w) => SaveBinaryIO.WriteInt32(w, Level);
            public void Deserialize(ReadOnlySpan<byte> p, int v) { int o = 0; Level = SaveBinaryIO.TryReadInt32(p, ref o, out var n) ? n : 0; }
        }

        private sealed class V2FakeWalletModel : ISaveableModel, ISaveEconomyParticipant
        {
            public string SaveKey => "v2.wallet";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.HotProgress;
            public long Coins { get; set; }
            public void ResetToDefault() => Coins = 0;
            public void Serialize(IBufferWriter<byte> w) => SaveBinaryIO.WriteInt64(w, Coins);
            public void Deserialize(ReadOnlySpan<byte> p, int v) { int o = 0; Coins = SaveBinaryIO.TryReadInt64(p, ref o, out var n) ? n : 0; }

            public bool TryPrepareGrant(ISaveBatch batch, RewardSpec reward, string source, OperationId opId)
            {
                batch.MarkDirty(this);
                foreach (var item in reward.Items)
                    if (item.ItemId == "coins") Coins += item.Amount;
                return true;
            }

            public bool TryPrepareSpend(ISaveBatch batch, IReadOnlyList<ItemAmount> costs, SpendOrder order, string source, OperationId opId)
            {
                long total = 0;
                foreach (var c in costs) if (c.ItemId == "coins") total += c.Amount;
                if (Coins < total) return false;
                batch.MarkDirty(this);
                Coins -= total;
                return true;
            }
        }

        private static void V2_GameSaveService_Update_AtomicCommit_Rollback_Idempotency_And_Recovery()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.v2.test", "app", PlayerId.Parse("u1")), true);
            var prefs = new V2DemoPrefs();
            var progress = new V2DemoProgress();
            var claims = new LocalClaimLedgerModel();
            var wallet = new V2FakeWalletModel();
            var models = new ISaveableModel[] { prefs, progress, claims, wallet };
            var rawSave = new ShardedSaveService(store, session, models);
            rawSave.LoadForCurrentSession();

            IGameSave save = new GameSaveService(rawSave, models, claims, wallet);

            // 1. Single-model Update auto-selects Prefs bucket
            var upd = save.Update<V2DemoPrefs>(p => p.Lang = "zh-CN");
            Assert(upd.Succeeded && save.Read<V2DemoPrefs>().Lang == "zh-CN", "Single Update failed");

            // 2. Atomic Commit: edit progress + grant coins with idempotency key
            var c1 = save.Commit(tx =>
            {
                tx.Edit<V2DemoProgress>().Level = 5;
                tx.Grant("coins", 100, "stage_clear");
            }, idempotencyKey: "stage:clear:5");
            Assert(c1.Succeeded && progress.Level == 5 && wallet.Coins == 100, "Atomic Commit grant failed");

            // 3. Replaying same idempotency key is a no-op (no double grant!)
            var c2 = save.Commit(tx =>
            {
                tx.Edit<V2DemoProgress>().Level = 99;
                tx.Grant("coins", 100, "stage_clear");
            }, idempotencyKey: "stage:clear:5");
            Assert(c2.Succeeded && progress.Level == 5 && wallet.Coins == 100, "Idempotent replay mutated state");

            // 4. Failed spend inside Commit rolls back BOTH model edit AND wallet!
            var c3 = save.Commit(tx =>
            {
                tx.Edit<V2DemoProgress>().Level = 10;
                tx.Spend("coins", 500, SpendOrder.FreeFirst, "too_expensive");
            }, idempotencyKey: "shop:buy:1");
            Assert(!c3.Succeeded && c3.Reason == ErrorCode.InsufficientBalance, "Expected InsufficientBalance");
            Assert(progress.Level == 5 && wallet.Coins == 100, "Failed Commit did not roll back model edit!");

            // 5. Exception inside Commit rolls back cleanly!
            var threw = false;
            try
            {
                save.Commit(tx =>
                {
                    tx.Edit<V2DemoProgress>().Level = 77;
                    tx.Grant("coins", 50, "boom");
                    throw new InvalidOperationException("simulated crash");
                });
            }
            catch (InvalidOperationException) { threw = true; }
            Assert(threw && progress.Level == 5 && wallet.Coins == 100, "Exception inside Commit did not roll back!");

            // 6. Auto-recovery from Indeterminate on next Commit
            store.NextWriteOutcome = BucketWriteOutcome.Indeterminate;
            var indet = save.Update<V2DemoProgress>(p => p.Level = 6);
            Assert(indet.Status == SaveCommitStatus.Indeterminate && save.NeedsRecovery, "Expected Indeterminate");
            store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
            var afterRec = save.Update<V2DemoProgress>(p => p.Level = 7);
            Assert(afterRec.Succeeded && !save.NeedsRecovery && progress.Level == 7, "Auto-recovery on next Update failed");
        }

        private static void V2_HcgfBootCoordinator_ThreeStageBoot_And_AutoSignIn()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            var save = new ShardedSaveService(store, session, null);
            var pipeline = new StagedBootPipeline(null);
            var readiness = new CapabilityReadinessService();
            var coordinator = new HcgfBootCoordinator(session, save, pipeline, readiness);

            var meta = new HcgfBootMetadata
            {
                RegisteredModuleIds = new[] { "hcgf.runtime.core", "hcgf.monetization.ads" }
            };
            var firstInteractiveInvoked = false;
            coordinator.RunAsync(meta, new HcgfBootOptions { GameId = "com.v2.demo", DefaultPlayerId = "p99" }, _ =>
            {
                firstInteractiveInvoked = true;
                Assert(session.Current.IsReady && save.IsLoaded, "Session and save must be ready at FirstInteractive");
                Assert(readiness.IsModuleOperational("hcgf.runtime.core"), "Core module must be enabled at Stage 0");
                return UniTask.CompletedTask;
            }).GetAwaiter().GetResult();

            Assert(firstInteractiveInvoked && coordinator.FirstInteractiveReached && coordinator.CommercialReadyReached,
                "HcgfBootCoordinator did not complete all three stages");
            Assert(readiness.IsModuleOperational("hcgf.monetization.ads"), "Commercial module must be enabled after Stage 2");
            Assert(!session.Current.IsAuthenticated && session.Current.Scope.PlatformKey == "app",
                "Default local auto sign-in should be an unauthenticated guest with app platform key");
        }

        private sealed class CountingBucketStore : ISaveBucketStore
        {
            private readonly InMemoryBucketStore _inner = new InMemoryBucketStore();
            public int WriteCount;
            public BucketWriteOutcome Outcome;
            public byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex) => _inner.ReadSlotBytes(scopeId, bucket, slotIndex);
            public BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data)
            {
                WriteCount++;
                if (Outcome != BucketWriteOutcome.Succeeded) return Outcome;
                return _inner.WriteSlotBytes(scopeId, bucket, slotIndex, data);
            }
            public void DeleteScope(string scopeId) => _inner.DeleteScope(scopeId);
            public long? GetRemainingCapacityBytes() => _inner.GetRemainingCapacityBytes();
        }

        private sealed class V2CommercialDummy : ISaveableModel
        {
            public int Value;
            public string SaveKey => "v2.commercial.dummy";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.CommercialLedger;
            public void ResetToDefault() => Value = 0;
            public void Serialize(IBufferWriter<byte> writer) => SaveBinaryIO.WriteInt32(writer, Value);
            public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
            {
                ResetToDefault();
                var off = 0;
                if (SaveBinaryIO.TryReadInt32(payload, ref off, out var v)) Value = v;
            }
        }

        private static void V2_CoalescedSave_FlushesOnDemandPauseQuit_And_NeverDefersCommercial()
        {
            var store = new CountingBucketStore();
            var bus = new StructEventBus();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.v2.coalesce", "wx", PlayerId.Parse("p1")), false);

            var progress = new V2DemoProgress();
            var commercial = new V2CommercialDummy();
            var claims = new LocalClaimLedgerModel();
            var wallet = new V2FakeWalletModel();
            var models = new ISaveableModel[] { progress, commercial, claims, wallet };
            using var rawSave = new ShardedSaveService(store, session, models, bus: bus);
            rawSave.LoadForCurrentSession();

            IGameSave save = new GameSaveService(rawSave, models, claims, wallet);

            // 1. 10 rapid coalesced updates produce ZERO storage writes until flushed!
            for (var i = 1; i <= 10; i++)
            {
                var r = save.Update<V2DemoProgress>(p => p.Level = i, SaveFlushMode.Coalesced);
                Assert(r.Succeeded, "Coalesced update failed");
            }
            Assert(progress.Level == 10 && save.HasPendingFlush && store.WriteCount == 0,
                $"Expected 0 disk writes while coalesced, got {store.WriteCount}");

            // 2. Failed coalesced Commit rolls back cleanly to last coalesced snapshot (Level=10)
            var bad = save.Commit(tx =>
            {
                tx.Edit<V2DemoProgress>().Level = 999;
                tx.Spend("coins", 999, SpendOrder.FreeFirst, "fail");
            }, SaveFlushMode.Coalesced);
            Assert(!bad.Succeeded && progress.Level == 10 && store.WriteCount == 0, "Failed coalesced commit did not roll back");

            // 3. AppPauseEvent(true) auto-flushes in a SINGLE storage write!
            bus.Publish(new AppPauseEvent(true));
            Assert(!save.HasPendingFlush && store.WriteCount == 1 && rawSave.GetSequence(SaveBucket.HotProgress) == 1,
                $"AppPause should flush once, writes={store.WriteCount}");

            // 4. Reload from disk proves coalesced edits persisted durably
            progress.ResetToDefault();
            rawSave.LoadForCurrentSession();
            Assert(progress.Level == 10, $"Reloaded Level mismatch: {progress.Level}");

            // 5. CommercialLedger NEVER defers even if SaveFlushMode.Coalesced is requested
            var commRes = save.Update<V2CommercialDummy>(c => c.Value = 42, SaveFlushMode.Coalesced);
            Assert(commRes.Succeeded && !rawSave.HasPendingFlushFor(SaveBucket.CommercialLedger) && store.WriteCount == 2,
                "CommercialLedger must never defer disk commit");

            // 6. Explicit FlushPending + AppQuit auto-flush
            save.Update<V2DemoProgress>(p => p.Level = 11, SaveFlushMode.Coalesced);
            Assert(save.HasPendingFlush && store.WriteCount == 2, "Expected pending flush before quit");
            bus.Publish(new AppQuitEvent());
            Assert(!save.HasPendingFlush && store.WriteCount == 3, "AppQuit must auto-flush pending writes");
        }

        private static void V2_RuntimeNetworkStatus_TracksReachabilityAndFaults()
        {
            var net = new HCGF.Runtime.Providers.RuntimeNetworkStatusService();
            var events = new List<bool>();
            net.OnlineChanged += online => events.Add(online);
            Assert(net.IsOnline, "Default RuntimeNetworkStatusService should be online");
            net.SetReachability(HCGF.Contracts.Network.NetworkReachabilityKind.Offline);
            Assert(!net.IsOnline && events.Count == 1 && !events[0], "Expected offline transition event");
            net.SetReachability(HCGF.Contracts.Network.NetworkReachabilityKind.Wifi);
            Assert(net.IsOnline && events.Count == 2 && events[1], "Expected online transition event");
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
