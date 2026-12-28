using System;
using System.Collections.Generic;
using HCGF.Adapter.Douyin;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Kernel.Identity;
using HCGF.Platform;
using HCGF.Runtime.Lifecycle;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static void DouyinSharedBudget()
        {
            var host = new Dictionary<string, string>();
            bool drop = false, denyIndex = false, fault = false, unreadable = false;
            MiniGameSyncBucketStore Boot() => new MiniGameSyncBucketStore(new DouyinStorageBridge(
                host.ContainsKey, key =>
                {
                    if (unreadable) { unreadable = false; throw new System.IO.IOException("index acknowledgement lost"); }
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
