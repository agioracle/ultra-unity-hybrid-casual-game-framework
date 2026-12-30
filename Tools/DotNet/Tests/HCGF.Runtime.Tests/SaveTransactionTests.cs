using System;
using System.Buffers;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Events;
using HCGF.Runtime.Save;

namespace HCGF.Runtime.Tests
{
    internal static partial class Program
    {
        private static void Save_ReplayWaitsForDurableClaim()
        {
            using var session = CreateSignedInSession("alice");
            var store = new CountingBucketStore { Outcome = BucketWriteOutcome.Indeterminate };
            var progress = new V2DemoProgress();
            var claims = new LocalClaimLedgerModel();
            var models = new ISaveableModel[] { progress, claims };
            using var raw = new ShardedSaveService(store, session, models);
            raw.LoadForCurrentSession();
            var save = new GameSaveService(raw, models, claims);
            int calls = 0;
            OperationResult Advance() => save.Commit(tx =>
            {
                calls++;
                tx.Edit<V2DemoProgress>().Level++;
            }, "stage:1");

            Assert(Advance().IsPendingRecovery && Advance().IsPendingRecovery &&
                save.NeedsRecovery && calls == 1 && store.WriteCount == 2, "Memory-only claim acknowledged");
            store.Outcome = BucketWriteOutcome.Succeeded;
            Assert(Advance().Succeeded && !save.NeedsRecovery && calls == 1 && store.WriteCount == 3,
                "Retry did not persist the original frame exactly once");
            raw.LoadForCurrentSession();
            Assert(Advance().Succeeded && calls == 1 && progress.Level == 1 && store.WriteCount == 3,
                "Claim and progress did not survive reload together");
        }

        private static void Save_RejectsUnsupportedKeysBeforeEdit()
        {
            using var session = CreateSignedInSession("alice");
            var store = new CountingBucketStore();
            var claims = new LocalClaimLedgerModel();
            var models = new ISaveableModel[] { claims, new V2CommercialDummy() };
            using var raw = new ShardedSaveService(store, session, models);
            raw.LoadForCurrentSession();
            var save = new GameSaveService(raw, models, claims);
            int calls = 0;
            foreach (var bucket in new[] { SaveBucket.CommercialLedger, SaveBucket.Prefs, SaveBucket.ColdArchive })
                Assert(save.Commit(_ => calls++, "stage:1", bucket).Reason == ErrorCode.InvalidArgument,
                    "Non-HotProgress key accepted");
            var missing = new GameSaveService(raw, models);
            Assert(!missing.Commit(_ => calls++, SaveFlushMode.Coalesced, "stage:1").Succeeded &&
                calls == 0 && store.WriteCount == 0 && !save.HasPendingFlush, "Unsupported key ran the edit");
            Assert(save.Commit(tx => tx.Edit<V2CommercialDummy>().Value++, bucket: SaveBucket.CommercialLedger).Succeeded,
                "Unkeyed commercial commit rejected");
        }

        private sealed class FailingSerializer : ISaveableModel
        {
            public int Value;
            public string SaveKey => "test.serialize";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.HotProgress;
            public void ResetToDefault() => Value = 0;
            public void Serialize(IBufferWriter<byte> writer)
            {
                if (Value == 9) throw new InvalidOperationException("serialization failed");
                SaveBinaryIO.WriteInt32(writer, Value);
            }
            public void Deserialize(ReadOnlySpan<byte> data, int version)
            {
                int offset = 0;
                SaveBinaryIO.TryReadInt32(data, ref offset, out Value);
            }
        }

        private static void Save_SerializationFailureRollsBackEntireBatch()
        {
            using var session = CreateSignedInSession("alice");
            var store = new CountingBucketStore();
            var progress = new V2DemoProgress();
            var other = new FailingSerializer();
            var claims = new LocalClaimLedgerModel();
            var models = new ISaveableModel[] { progress, other, claims };
            using var raw = new ShardedSaveService(store, session, models);
            raw.LoadForCurrentSession();
            var save = new GameSaveService(raw, models, claims);
            foreach (bool pending in new[] { false, true })
            {
                if (pending) save.Update<V2DemoProgress>(p => p.Level = 4, SaveFlushMode.Coalesced);
                bool threw = false;
                try
                {
                    save.Commit(tx =>
                    {
                        tx.Edit<V2DemoProgress>().Level = 7;
                        tx.Edit<FailingSerializer>().Value = 9;
                    }, SaveFlushMode.Coalesced, "stage:1");
                }
                catch (InvalidOperationException ex) when (ex.Message == "serialization failed") { threw = true; }
                Assert(threw && progress.Level == (pending ? 4 : 0) && other.Value == 0 && claims.Count == 0 &&
                    save.HasPendingFlush == pending && store.WriteCount == 0, "Partial snapshot or claim survived rollback");
            }
            Assert(save.Commit(tx => tx.Edit<V2DemoProgress>().Level++, "stage:1").Succeeded &&
                progress.Level == 5 && store.WriteCount == 1, "Retry skipped edit or lost prior pending progress");
        }

        private static void Save_FlushBeforeSessionChange()
        {
            using var session = CreateSignedInSession("alice");
            var alice = session.Current;
            var bob = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bob"));
            var progress = new V2DemoProgress();
            var models = new ISaveableModel[] { progress };
            using var raw = new ShardedSaveService(new InMemoryBucketStore(), session, models);
            raw.LoadForCurrentSession();
            var save = new GameSaveService(raw, models);
            save.Update<V2DemoProgress>(p => p.Level = 9, SaveFlushMode.Coalesced);
            session.SignIn(bob, true);
            Assert(!save.HasPendingFlush, "Switch stranded Alice's progress");
            raw.LoadForCurrentSession();
            Assert(progress.Level == 0, "Alice's progress leaked to Bob");
            save.Update<V2DemoProgress>(p => p.Level = 5, SaveFlushMode.Coalesced);
            session.SignOut();
            session.SignIn(alice.Scope, true);
            raw.LoadForCurrentSession();
            Assert(progress.Level == 9, "Switch lost Alice's progress");
            session.SignIn(bob, true);
            raw.LoadForCurrentSession();
            Assert(progress.Level == 5, "Sign-out lost Bob's progress");
        }

        private static void Save_FailedFlushRetainsSession()
        {
            using var session = CreateSignedInSession("alice");
            var alice = session.Current;
            var token = session.PlayerScope.Token;
            var store = new CountingBucketStore { Outcome = BucketWriteOutcome.Failed };
            var progress = new V2DemoProgress();
            var models = new ISaveableModel[] { progress };
            var bus = new StructEventBus();
            using var raw = new ShardedSaveService(store, session, models, bus: bus);
            raw.LoadForCurrentSession();
            var save = new GameSaveService(raw, models);
            save.Update<V2DemoProgress>(p => p.Level = 8, SaveFlushMode.Coalesced);
            int notifications = 0;
            session.SessionChanged += _ => notifications++;
            void ExpectBlocked(Action change)
            {
                bool rejected = false;
                try { change(); }
                catch (InvalidOperationException) { rejected = true; }
                Assert(rejected && session.IsCurrent(alice) && !token.IsCancellationRequested &&
                    save.HasPendingFlush && notifications == 0, "Failed flush retired the owner");
            }

            using (var batch = raw.BeginBatch(SaveBucket.HotProgress))
            {
                batch.MarkDirty(progress);
                progress.Level = 99;
                ExpectBlocked(session.SignOut);
                Assert(store.WriteCount == 0, "Switch flushed uncommitted changes");
            }
            ExpectBlocked(() => session.SignIn(alice.Scope, true));
            ExpectBlocked(raw.LoadForCurrentSession);
            store.Outcome = BucketWriteOutcome.Indeterminate;
            ExpectBlocked(session.SignOut);
            Assert(save.NeedsRecovery && progress.Level == 8, "Unconfirmed frame was discarded");
            store.Outcome = BucketWriteOutcome.Succeeded;
            // Replay confirms level 8. A commit observer then makes another deferred edit during the flush.
            using (bus.Subscribe<SaveBucketCommittedEvent>(_ =>
                save.Update<V2DemoProgress>(p => p.Level++, SaveFlushMode.Coalesced)))
                ExpectBlocked(session.SignOut);
            Assert(progress.Level == 10 && !save.NeedsRecovery, "An observer's pending edit was abandoned");
            session.SignIn(alice.Scope, true);
            Assert(notifications == 1 && token.IsCancellationRequested && !save.HasPendingFlush &&
                !save.NeedsRecovery, "Recovery did not unblock relogin");
            raw.LoadForCurrentSession();
            Assert(progress.Level == 10, "Retry lost the committed snapshot");
        }
    }
}
