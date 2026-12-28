using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Serialization;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Runtime.Tests
{
    internal static partial class Program
    {
        private static void Session_DisposalStopsNotification()
        {
            using var session = new PlayerSessionService();
            bool notified = false, stopped = false;
            session.SessionChanged += _ => session.Dispose();
            session.SessionChanged += _ => notified = true;
            try { session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("a")), true); }
            catch (ObjectDisposedException) { stopped = true; }
            Assert(stopped && !notified && !session.Current.IsReady, "disposal propagated a stale owner");
        }

        private static void Boot_StepTimeoutBlocksDependent()
        {
            var duplicate = false;
            try
            {
                _ = new StagedBootPipeline(new IBootStep[]
                {
                    new TestDepStep("source", "First", BootStage.Stage1_Background, 0, Array.Empty<string>(), false, false, () => { }),
                    new TestDepStep(" source ", "Second", BootStage.Stage2_CommercialReady, 0, Array.Empty<string>(), false, false, () => { })
                });
            }
            catch (InvalidOperationException error) { duplicate = error.Message.Contains("Duplicate BootStep"); }
            Assert(duplicate, "duplicate IDs across stages must not share completion markers");
            int attempts = 0, ready = 0;
            var pipe = new StagedBootPipeline(new IBootStep[]
            {
                new TestDepStep("source", "Source", BootStage.Stage1_Background, 0, Array.Empty<string>(), false, true, () =>
                {
                    if (++attempts == 1) throw new OperationCanceledException();
                }),
                new TestDepStep("ready", "Ready", BootStage.Stage2_CommercialReady, 0, new[] { " source " }, false, false, () => ready++)
            });
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            Assert(attempts == 1 && ready == 0 && !pipe.CommercialReadyReached && pipe.Outcomes.Count == 0, "timeout bypassed dependency");
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            Assert(attempts == 2 && ready == 1 && pipe.CommercialReadyReached && pipe.Outcomes.Count == 2, "retry did not converge");
        }

        private static void Boot_ResumeCancellationRetainsDependencies()
        {
            using var cancel = new CancellationTokenSource();
            int started = 0, ready = 0;
            var consent = new DeniedConsent();
            var pipe = new StagedBootPipeline(new IBootStep[]
            {
                new TestDepStep("ads", "Ads", BootStage.Stage1_Background, 0, Array.Empty<string>(), true, true, () =>
                {
                    if (++started > 1) return;
                    cancel.Cancel();
                    cancel.Token.ThrowIfCancellationRequested();
                }),
                new TestDepStep("ready", "Ready", BootStage.Stage2_CommercialReady, 0, new[] { "ads" }, false, false, () => ready++)
            }, consent);
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            Assert(pipe.ResumeConsentGatedStepsAsync(new CancellationToken(true)).GetAwaiter().GetResult() == 0 && started == 0, "pre-cancel");
            Assert(pipe.ResumeConsentGatedStepsAsync(cancel.Token).GetAwaiter().GetResult() == 0 &&
                started == 1 && ready == 0 && pipe.Outcomes.Count == 2 && !pipe.CommercialReadyReached, "mid-step cancellation");
            pipe.RunStage2CommercialReadyAsync().GetAwaiter().GetResult();
            Assert(ready == 0 && !pipe.CommercialReadyReached, "dependent ran before retry");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 2 &&
                started == 2 && ready == 1 && pipe.CommercialReadyReached, "retry");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 0 && ready == 1, "duplicate");
        }

        private sealed class AsyncGateStep : IDependentBootStep
        {
            public string StepId { get; }
            public string Description => StepId;
            public BootStage Stage { get; }
            public int Order => 0;
            public bool RequiresPrivacyConsent { get; }
            public bool AllowDegradedFailure => true;
            public IReadOnlyList<string> DependsOn { get; }
            private readonly Func<CancellationToken, UniTask> _fn;
            public int Executions;

            public AsyncGateStep(string id, BootStage stage, bool reqConsent, string[] deps, Func<CancellationToken, UniTask> fn)
            { StepId = id; Stage = stage; RequiresPrivacyConsent = reqConsent; DependsOn = deps; _fn = fn; }

            public async UniTask ExecuteAsync(CancellationToken ct)
            {
                Executions++;
                await _fn(ct);
            }
        }

        private static void Boot_ConcurrentResumeDrainsNewlySkippedDependents()
        {
            var consent = new DeniedConsent();
            var stepAGate = new TaskCompletionSource<bool>();
            var stepSlowGate = new TaskCompletionSource<bool>();
            var stepA = new AsyncGateStep("stepA", BootStage.Stage2_CommercialReady, true, Array.Empty<string>(), async _ => await stepAGate.Task);
            var stepB = new AsyncGateStep("stepB", BootStage.Stage2_CommercialReady, false, new[] { "stepA" }, _ => UniTask.CompletedTask);
            var stepSlow = new AsyncGateStep("stepSlow", BootStage.Stage2_CommercialReady, false, Array.Empty<string>(), async _ => await stepSlowGate.Task);

            var pipe = new StagedBootPipeline(new IBootStep[] { stepA, stepB, stepSlow }, consent, new StructEventBus());
            var stageTask = pipe.RunStage2CommercialReadyAsync().AsTask();
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            var resumeTask = pipe.ResumeConsentGatedStepsAsync().AsTask();
            stepSlowGate.SetResult(true);
            stageTask.GetAwaiter().GetResult();
            stepAGate.SetResult(true);
            var resumed = resumeTask.GetAwaiter().GetResult();
            Assert(stepA.Executions == 1 && stepB.Executions == 1 && pipe.CommercialReadyReached && resumed == 2,
                $"expected stepB drained during concurrent resume (A={stepA.Executions}, B={stepB.Executions}, ready={pipe.CommercialReadyReached}, resumed={resumed})");
        }

        private static void Assets_CoalescedWaiterNeverResurrectsEvictedObject()
        {
            var assets = new LocalAssetService();
            var gate = new TaskCompletionSource<object>();
            int loads = 0, unloads = 0;
            assets.RegisterLogicalAddress<object>("a/key", async _ =>
            {
                var n = ++loads;
                if (n == 1) return await gate.Task;
                return new object();
            }, _ => unloads++);

            using var cts = new CancellationTokenSource();
            var t1 = assets.LoadAsync<object>("a/key", "c1", CancellationToken.None).AsTask();
            var t2 = assets.LoadAsync<object>("a/key", "c2", cts.Token).AsTask();
            var firstObj = new object();
            gate.SetResult(firstObj);
            using (var l1 = t1.GetAwaiter().GetResult()) { }
            assets.UnloadUnusedAsync().GetAwaiter().GetResult();
            using var l2 = t2.GetAwaiter().GetResult();
            Assert(unloads == 0 || !ReferenceEquals(l2.Asset, firstObj), "coalesced waiter resurrected an already-unloaded asset");
            l2.Dispose();
            assets.UnloadUnusedAsync().GetAwaiter().GetResult();
            Assert(unloads == loads, $"expected exact 1-to-1 unload count (loads={loads}, unloads={unloads})");
        }

        private static void Save_FileBucketStoreIsolatesDelimiterAndCaseCollisions()
        {
            var dir = Path.Combine(Path.GetTempPath(), "hcgf-f212-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new FileBucketStore(dir);
                var s1 = new PlatformScope("app", "native", PlayerId.Parse("u:1")).StorageId;
                var s2 = new PlatformScope("app", "native", PlayerId.Parse("u_1")).StorageId;
                var s3 = new PlatformScope("app", "native", PlayerId.Parse("UserA")).StorageId;
                var s4 = new PlatformScope("app", "native", PlayerId.Parse("usera")).StorageId;
                store.WriteSlotBytes(s1, SaveBucket.HotProgress, 0, new byte[] { 1, 1 });
                store.WriteSlotBytes(s2, SaveBucket.HotProgress, 0, new byte[] { 2, 2 });
                store.WriteSlotBytes(s3, SaveBucket.HotProgress, 0, new byte[] { 3, 3 });
                store.WriteSlotBytes(s4, SaveBucket.HotProgress, 0, new byte[] { 4, 4 });
                Assert(store.ReadSlotBytes(s1, SaveBucket.HotProgress, 0).SequenceEqual(new byte[] { 1, 1 }), "delimiter collision");
                Assert(store.ReadSlotBytes(s3, SaveBucket.HotProgress, 0).SequenceEqual(new byte[] { 3, 3 }), "case collision");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static void Save_ResetProgressPreservesPinnedCommercialClaims()
        {
            var store = new InMemoryBucketStore();
            using var session = new PlayerSessionService();
            var claims = new LocalClaimLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims });
            session.SignIn(new PlatformScope("app", "native", PlayerId.Parse("p1")), false);
            save.LoadForCurrentSession();
            using (var b = save.BeginBatch(SaveBucket.HotProgress))
            {
                claims.TryReserveOnce(b, OperationId.Parse("quest:daily_1"));
                claims.TryReserveOnce(b, OperationId.Parse("iap:ord_99"));
                Assert(save.Commit(b).Succeeded, "seed commit");
            }
            Assert(save.ResetProgress(preserveCommercialLedger: true).Succeeded, "reset");
            Assert(!claims.HasClaimed(OperationId.Parse("quest:daily_1")), "gameplay claim should reset");
            Assert(claims.HasClaimed(OperationId.Parse("iap:ord_99")), "commercial claim must survive preserveCommercialLedger=true");
        }

        private static void Session_ObserverExceptionDoesNotBlockSiblingObservers()
        {
            using var session = new PlayerSessionService();
            var secondCalled = false;
            session.SessionChanged += _ => throw new InvalidOperationException("boom");
            session.SessionChanged += _ => secondCalled = true;
            session.SignIn(new PlatformScope("app", "native", PlayerId.Parse("s1")), true);
            Assert(secondCalled, "sibling observer was dropped after first observer threw");
        }

        private static void Kernel_MiniJsonReaderNullAndEmptyKeysSafe()
        {
            var obj = MiniJsonReader.ParseObject("{\"\":true,\"a\":1,\"arr\":[\"x\"],\"objs\":[{}]}");
            Assert(!obj.TryGetBool(null, out _) && !obj.TryGetBool("", out _), "TryGetBool null/empty");
            Assert(!obj.TryGetInt64(null, out _) && !obj.TryGetInt64("", out _), "TryGetInt64 null/empty");
            Assert(!obj.TryGetStringArray(null, out _) && !obj.TryGetStringArray("", out _), "TryGetStringArray null/empty");
            Assert(!obj.TryGetObjectArray(null, out _) && !obj.TryGetObjectArray("", out _), "TryGetObjectArray null/empty");
        }
    }
}
