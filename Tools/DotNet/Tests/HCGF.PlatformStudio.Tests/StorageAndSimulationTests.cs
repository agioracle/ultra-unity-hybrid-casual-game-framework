using System;
using System.Collections.Generic;
using HCGF.Adapter.Douyin;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Kernel.Identity;
using HCGF.Platform;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using System.Diagnostics;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static void SavePerformance()
        {
            foreach (int initial in new[] { 0, 1024, 4096 })
            {
                int checks = 0, reads = 0, writes = 0;
                var slots = new Dictionary<string, string>();
                var store = new MiniGameSyncBucketStore(new DelegateSyncStorageBridge(
                    getString: k => { reads++; return slots.TryGetValue(k, out var s) ? new string(s.AsSpan()) : null; },
                    setString: (k,v) => { writes++; slots[k] = v; },
                    getRemainingBytes: () => { checks++; return 10000000; }));
                using var owner = new PlayerSessionService();
                owner.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("bench_disk_p1")), true);
                var ledger = new LocalClaimLedgerModel();
                var save = new ShardedSaveService(store, owner, new ISaveableModel[] { ledger });
                save.LoadForCurrentSession();
                using (var batch = save.BeginBatch(SaveBucket.HotProgress))
                {
                    for (int i = 0; i < initial; i++)
                        ledger.TryReserveOnce(batch, OperationId.Compose("merge", i.ToString("D12")));
                    Assert(save.Commit(batch).Succeeded, "seed");
                }
                var times = new double[100];
                long allocated = 0;
                for (int i = -20; i < times.Length; i++)
                {
                    checks = reads = writes = 0;
                    long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    using (var batch = save.BeginBatch(SaveBucket.HotProgress))
                    {
                        ledger.TryReserveOnce(batch, OperationId.Compose("merge", (100000+i).ToString("D12")));
                        Assert(save.Commit(batch).Succeeded, "commit");
                    }
                    Assert(checks == 1 && reads == 1 && writes == 1, "single capacity query and verified fallback");
                    if (i < 0) continue;
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                Array.Sort(times);
                Console.WriteLine($"[PERF] delegate initial={initial} bytes={allocated/100} p95={times[94]:F3} p99={times[98]:F3} ms");
                Assert(allocated / 100 < (initial == 0 ? 18000 : initial == 1024 ? 208000 : 750000), "slot allocation regression");
            }

            // Ten non-evictable rewards/day. Re-open both slots at each checkpoint.
            var memory = new InMemoryBucketStore();
            using var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("commercial")), true);
            var claims = new LocalClaimLedgerModel();
            var service = new ShardedSaveService(memory, session, new ISaveableModel[] { claims });
            service.LoadForCurrentSession();
            int count = 0;
            foreach (int day in new[] {30, 90, 365})
            {
                using (var batch = service.BeginBatch(SaveBucket.HotProgress))
                {
                    while (count < day * 10)
                        Assert(claims.TryReserveOnce(batch, OperationId.Compose("iap", (++count).ToString("D12"))), "reserve");
                    Assert(service.Commit(batch).Succeeded, "commercial checkpoint");
                }
                claims.ResetToDefault();
                service.LoadForCurrentSession();
                Assert(claims.Count == count && claims.HasClaimed(OperationId.Compose("iap", "000000000001")), "pin lost");
                var writer = new SaveByteBufferWriter(256);
                claims.Serialize(writer);
                Console.WriteLine($"[PERF] commercial day={day} pinned={count} payload={writer.WrittenSpan.Length}");
            }
        }

        private static void DouyinSharedBudget()
        {
            var host = new Dictionary<string, string>();
            int slotReads = 0;
            bool drop = false, denyIndex = false, fault = false, unreadable = false;
            MiniGameSyncBucketStore Boot() => new MiniGameSyncBucketStore(new DouyinStorageBridge(
                host.ContainsKey, key =>
                {
                    if (unreadable) { unreadable = false; throw new System.IO.IOException("index acknowledgement lost"); }
                    if (!key.StartsWith("hcgf.storage.", StringComparison.Ordinal)) slotReads++;
                    return host[key];
                }, (key, value) =>
                {
                    var index = key.StartsWith("hcgf.storage.", StringComparison.Ordinal);
                    if (index ? !denyIndex : !drop) host[key] = value;
                    if (index && fault) { unreadable = true; fault = false; }
                }, key => host.Remove(key)));
            var store = Boot();
            const SaveBucket bucket = SaveBucket.HotProgress;
            var frame = new byte[3 * 1024 * 1024];
            frame[0] = 9;
            Assert(store.WriteSlotBytes("a", bucket, 0, frame) == BucketWriteOutcome.Succeeded, "slot A");
            Assert(slotReads == 1, "Douyin verified slot must be read exactly once");
            drop = true;
            Assert(store.WriteSlotBytes("a", bucket, 0, new byte[] { 7 }) == BucketWriteOutcome.Indeterminate,
                "Existing host value must not mask a dropped overwrite");
            drop = false;
            fault = true;
            Assert(store.WriteSlotBytes("a", bucket, 1, frame) == BucketWriteOutcome.Indeterminate, "lost reservation ack");
            Assert(store.ReadSlotBytes("a", bucket, 1) == null, "data written without reservation confirmation");
            store = Boot();
            Assert(store.WriteSlotBytes("a", bucket, 1, frame) == BucketWriteOutcome.Succeeded, "retry after restart");
            store = Boot();
            Assert(store.WriteSlotBytes("b", bucket, 0, frame) == BucketWriteOutcome.CapacityExceeded &&
                store.ReadSlotBytes("b", bucket, 0) == null, "shared budget across restart");
            Assert(store.WriteSlotBytes("a", bucket, 0, new byte[] { 7 }) == BucketWriteOutcome.Succeeded, "shrink");
            Assert(store.WriteSlotBytes("b", bucket, 0, frame) == BucketWriteOutcome.Succeeded, "space reclaimed");
            store.DeleteScope("a");
            Assert(Boot().ReadSlotBytes("b", bucket, 0)[0] == 9 && store.GetRemainingCapacityBytes() > 5 * 1024 * 1024, "delete isolation");
            var remaining = store.GetRemainingCapacityBytes();
            drop = true;
            Assert(store.WriteSlotBytes("c", bucket, 0, frame) == BucketWriteOutcome.Indeterminate &&
                store.GetRemainingCapacityBytes() == remaining, "silent drop");
            drop = false;
            denyIndex = true;
            Assert(store.WriteSlotBytes("c", bucket, 0, frame) == BucketWriteOutcome.Indeterminate &&
                store.ReadSlotBytes("c", bucket, 0) == null, "index must be confirmed before data");
        }

        // Opt-in host policy at a development sign-in boundary. Never mutate a live game's owner from Studio.
        private static void HostIdentityPolicy()
        {
            using var session = new PlayerSessionService();
            using var source = new RuntimeSimulationFaultSource();
            void Login(ISimulationFaultSource faults)
            {
                var mode = faults.IsActive ? faults.Current.IdentityMode : SimulatedIdentityMode.Normal;
                var name = mode switch
                {
                    SimulatedIdentityMode.Guest => "guest",
                    SimulatedIdentityMode.AccountA => "test-a",
                    SimulatedIdentityMode.AccountB => "test-b",
                    _ => "host"
                };
                session.SignIn(new PlatformScope("com.hcgf.demo", "local", PlayerId.Parse(name)), mode != SimulatedIdentityMode.Guest);
            }
            void Select(SimulatedIdentityMode mode)
            {
                source.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, 0, mode, false,
                    SimulatedAdOutcome.Success, SimulatedAdCallbackMode.Normal, SimulatedPurchaseOutcome.Success,
                    SimulatedConfirmOutcome.Success, SimulatedStorageCapacity.Normal, SimulatedStorageCommitMode.Normal,
                    SimulatedRemoteConfigMode.Default));
                Login(source);
            }
            Login(NullSimulationFaultSource.Instance);
            var normal = session.Current.Scope;
            Select(SimulatedIdentityMode.Guest);
            Assert(!session.Current.IsAuthenticated, "guest");
            Select(SimulatedIdentityMode.AccountA);
            var a = session.Current;
            Select(SimulatedIdentityMode.AccountB);
            Assert(a.IsAuthenticated && session.Current.IsAuthenticated && !session.IsCurrent(a) &&
                a.Scope.StorageId != session.Current.Scope.StorageId, "test identities share save scope");
            source.ClearAll();
            Login(source);
            Assert(normal.Equals(session.Current.Scope), "host login restored");
        }
    }
}
