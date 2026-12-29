using Game.Features.Expedition;
using HCGF.Kernel.Identity;
using System.Collections;
using System.IO;
using HCGF.Contracts.Save;
using HCGF.Contracts.Lifecycle;
using HCGF.Runtime.Save;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        private sealed class LostAcknowledgementStore : ISaveBucketStore
        {
            private readonly FileBucketStore _disk;
            public bool Full;
            public int Writes;
            public LostAcknowledgementStore(string path) => _disk = new FileBucketStore(path);
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot) => _disk.ReadSlotBytes(scope, bucket, slot);
            public void DeleteScope(string scope) => _disk.DeleteScope(scope);
            public long? GetRemainingCapacityBytes() => Full ? 0L : (long?)null;
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, System.ReadOnlySpan<byte> data)
            {
                Writes++;
                if (Full) return BucketWriteOutcome.CapacityExceeded;
                var result = _disk.WriteSlotBytes(scope, bucket, slot, data);
                return result == BucketWriteOutcome.Succeeded ? BucketWriteOutcome.Indeterminate : result;
            }
        }

        [Test]
        public void SaveLab_ClaimRecovery_AfterDiskWriteAndLostAcknowledgement()
        {
            using var owner = new HCGF.Runtime.Lifecycle.PlayerSessionService();
            owner.SignIn(new PlatformScope("com.sample.forge", "disk", PlayerId.Parse("smith")), true);
            var store = new LostAcknowledgementStore(_saveDir);
            var claims = new LocalClaimLedgerModel();
            var save = new ShardedSaveService(store, owner, new ISaveableModel[] { claims });
            save.LoadForCurrentSession();
            void Claim(OperationId id)
            {
                using var batch = save.BeginBatch(SaveBucket.HotProgress);
                Assert.IsTrue(claims.TryReserveOnce(batch, id));
                Assert.AreEqual(SaveCommitStatus.Indeterminate, save.Commit(batch).Status);
            }
            void CheckDisk(OperationId id, bool expected, long sequence)
            {
                var copy = new LocalClaimLedgerModel();
                var reader = new ShardedSaveService(new FileBucketStore(_saveDir), owner, new ISaveableModel[] { copy });
                reader.LoadForCurrentSession();
                Assert.IsFalse(reader.LastLoadHadCorruption);
                Assert.AreEqual(expected, copy.HasClaimed(id));
                Assert.AreEqual(sequence, reader.GetSequence(SaveBucket.HotProgress));
            }
            var first = OperationId.Compose("forge", "first");
            var next = OperationId.Compose("forge", "next");
            Claim(first);
            save.RollbackPendingRecovery();
            CheckDisk(first, false, 0);
            Claim(first);
            store.Full = true;
            int writes = store.Writes;
            Assert.IsTrue(save.RetryPendingRecovery().Succeeded);
            Assert.AreEqual(writes, store.Writes);
            CheckDisk(first, true, 1);
            store.Full = false;
            Claim(next);
            store.Full = true;
            Assert.Throws<IOException>(() => save.RollbackPendingRecovery());
            Assert.IsTrue(save.RecoveryRequired);
            store.Full = false;
            save.RollbackPendingRecovery();
            Assert.IsFalse(save.RecoveryRequired);
            CheckDisk(first, true, 1);
            CheckDisk(next, false, 1);
            Debug.Log("[OrbitMerge] Disk claim rollback 0, exact recovery 1, full rollback locked, retry preserved only first claim");
        }

        private sealed class UncertainStore : ISaveBucketStore
        {
            private readonly InMemoryBucketStore _device = new InMemoryBucketStore();
            public bool Offline, LostAck;
            public byte[] ReadSlotBytes(string scope, SaveBucket bucket, int slot) => _device.ReadSlotBytes(scope, bucket, slot);
            public void DeleteScope(string scope) => _device.DeleteScope(scope);
            public long? GetRemainingCapacityBytes() => null;
            public BucketWriteOutcome WriteSlotBytes(string scope, SaveBucket bucket, int slot, System.ReadOnlySpan<byte> data)
            {
                if (bucket != SaveBucket.HotProgress || (!Offline && !LostAck))
                    return _device.WriteSlotBytes(scope, bucket, slot, data);
                if (LostAck) _device.WriteSlotBytes(scope, bucket, slot, data);
                return BucketWriteOutcome.Indeterminate;
            }
        }

        [UnityTest]
        public IEnumerator MergeAndExpedition_RecoverOriginalFrameBeforeAnotherAction()
        {
            _override.Dispose();
            var device = new UncertainStore();
            InstallDevice(_saveDir, false, device);
            long initialCoins = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
                var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
                var boot = services.Resolve<OrbitMergeBootEntry>();
                for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
                Assert.IsTrue(boot.CommercialReadyReached);
                var game = services.Resolve<OrbitMergeUseCase>();
                var battle = services.Resolve<ExpeditionUseCase>();
                var save = services.Resolve<ISaveService>();
                if (pass == 1)
                {
                    Assert.AreEqual(2, game.Board.TotalMerges);
                    Assert.AreEqual(game.Board.Score + 20, battle.Coins - initialCoins);
                    Assert.AreEqual("Battle in progress", battle.Start());
                    break;
                }
                initialCoins = battle.Coins;
                device.Offline = true;
                Assert.IsFalse(game.MergePair());
                Assert.IsTrue(save.RecoveryRequired);
                Assert.IsFalse(game.MergePair());
                Assert.IsFalse(game.UndoLastMerge());
                StringAssert.Contains("pending", battle.Start());
                device.Offline = false;
                Assert.IsFalse(game.MergePair(), "The recovery tap must not advance the board.");
                Assert.AreEqual(1, game.Board.TotalMerges);
                device.LostAck = true;
                Assert.IsTrue(game.MergePair());
                Assert.IsFalse(save.RecoveryRequired);
                Assert.AreEqual(initialCoins + game.Board.Score, battle.Coins);
                StringAssert.Contains("Choose", battle.Start());
                battle.Move(Game.Core.ForgeMove.Charge);
                battle.Move(Game.Core.ForgeMove.Fire);
                battle.Move(Game.Core.ForgeMove.Charge);
                battle.Move(Game.Core.ForgeMove.Charge);
                device.LostAck = false;
                device.Offline = true;
                StringAssert.Contains("pending", battle.Move(Game.Core.ForgeMove.Fire));
                StringAssert.Contains("pending", battle.Start());
                device.Offline = false;
                StringAssert.Contains("recovered", battle.Start());
                Assert.AreEqual(initialCoins + game.Board.Score + 20, battle.Coins);
                StringAssert.Contains("Choose", battle.Start());
            }
        }

        [UnityTest]
        public IEnumerator SaveLab_MoveGuest_KeepExisting_RejectCorruption_AndReplay()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            var baseline = view.RenderedStatsText;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            yield return null;
            void Tap(int i) => Click(view.CellButton(i));
            void Move() => Click(view.UndoButton);
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            Tap(0); Tap(9); Tap(10); Tap(11); Move();
            Stats("B v2   Seq 1   Score 10   Stars 1");
            Message("Device 1   Archive 1   Ledger 1");
            Move(); Stats("B v2   Seq 1   Score 10");
            Tap(12); Stats("A v2   Seq 0   Score 0");
            Message("Device 1   Archive 0   Ledger 0");
            Tap(0); Tap(1); Tap(2); Tap(13); Tap(2); Move();
            Stats("B v2   Seq 1   Score 10");
            Tap(0); Tap(4); Move(); Message("Kept A");
            Stats("B v2   Seq 0   Score 0");
            Tap(0); Tap(11); Tap(13); Tap(11); Tap(11); Move(); Message("Kept A");
            Tap(12); Stats("Score 10"); Message("Ledger 1");
            Tap(13); Stats("Score 0"); Message("Ledger 2");
            var source = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"))
                ? "Sim" : "BFF";
            for (int i = 0; i < 2; i++)
            {
                Click(view.CloudSyncButton);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (view.RenderedStatusText.StartsWith("Checking") && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Message(source + " guest v0, member v1, replay OK, stale blocked");
            }
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator SessionLab_DelayedResults_Scopes_AndOwnerFences()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var session = services.Resolve<IPlayerSession>();
            var owner = session.Current;
            void Tap(int index) => Click(view.CellButton(index));
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.ToggleLangButton);
            Stats("A   Epoch 1");
            Tap(12); Status("All live");
            Tap(4); Tap(6); yield return null;
            Tap(1); Tap(13); Status("Stopped: Player Game Run");
            Tap(5); Status("owner_changed");
            Tap(7); Status("Stale callback blocked"); Stats("Points 0");
            Tap(0); Stats("Points 0");
            Tap(6); Tap(0); Tap(7); Status("Stale callback blocked");
            Tap(4); Tap(5); Status("Saved 10");
            Tap(6); Tap(7); Status("Callback saved 1"); Stats("Saved 2   Points 11");
            Tap(12); Tap(8); Status("Stopped: Run");
            Tap(9); Tap(10); Tap(11); Status("Stopped: Game Run Scene UI");
            Click(view.ToggleLangButton); Status("Nested sign-in blocked"); Stats("B   Epoch");
            Tap(0); Stats("Points 11");
            Tap(6); Tap(2); Tap(7); Status("Stale callback blocked");
            Tap(0); Tap(12); Tap(4); Tap(6); Tap(3);
            Tap(5); Status("owner_changed");
            Tap(7); Status("Stale callback blocked");
            Tap(13); Status("Stopped: Player Game Run");
            Tap(14); Status("Stopped: Player Game Run Scene UI Tx App");
            Tap(15); Stats("A   Epoch 1   Saved 0   Points 0");
            Tap(4); Tap(6); Click(view.MergeButton);
            yield return null;
            Assert.IsTrue(session.IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator SaveLab_Migration_Crc_Rollback_Retry_Reset_AndOwnerIsolation()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var owner = services.Resolve<IPlayerSession>().Current;
            var save = services.Resolve<ISaveService>();
            long sequence = save.GetSequence(SaveBucket.HotProgress);
            yield return null;
            var baseline = view.RenderedStatsText;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            yield return null;
            void Tap(int cell) => Click(view.CellButton(cell));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void Message(string value) => StringAssert.Contains(value, view.RenderedStatusText);
            Click(view.RewardedAdButton); Message("Host 0 -> 1 verified");
            Click(view.RewardedAdButton); Message("Host 1 -> 2 verified");
            Click(view.RewardedAdButton); Message("Host 2 -> 3 verified");
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Debug.Log("[OrbitMerge] Host slots reloaded 0 -> 1 -> 2 -> 3 without changing player");
            Tap(0); Stats("A v1   Seq 1   Score 10   Stars 0");
            Tap(1); Stats("A v2   Seq 1   Score 10   Stars 1");
            Tap(2); Tap(3); Stats("Seq 2   Score 20   Stars 1");
            Tap(4); Message("Older slot restored"); Stats("Seq 1   Score 10   Stars 1");
            Tap(5); Message("storage_capacity_exceeded"); Stats("Seq 1   Score 10");
            Tap(6); Message("NotCommitted"); Stats("Seq 1   Score 10");
            Tap(7); Stats("LOCK"); Message("Indeterminate");
            Tap(2); Message("Write uncertain");
            Tap(8); Message("Replay Committed"); Stats("Seq 2   Score 20");
            Tap(8); Message("Nothing pending");
            Tap(3); Message("Reloaded"); Stats("Seq 2   Score 20");
            Tap(9); Tap(10); Tap(11); Message("Device 1   Archive 1   Ledger 1");
            Tap(13); Stats("B v2   Seq 0   Score 0"); Message("Device 1   Archive 0   Ledger 0");
            Tap(2); Tap(12); Stats("A v2   Seq 2   Score 20");
            Tap(14); Tap(3); Tap(15); Stats("Score 0"); Message("Device 1   Archive 0   Ledger 1");
            Tap(13); Stats("B v2   Seq 1   Score 10");
            Tap(4); Message("No valid slot"); Stats("Seq 0   Score 0");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.IsTrue(services.Resolve<IPlayerSession>().IsCurrent(owner));
        }

        [Test]
        public void CloudBoard_RejectsLegacyTruncatedTamperedAndOversizedPayloads()
        {
            var board = new Game.Core.OrbitMergeBoard();
            for (int i = 0; i < 100; i++)
            {
                board.TryMergeFirstMatchingPair(out _, out _);
                var frame = OrbitBoardCheckpoint.Encode(board);
                Assert.IsTrue(OrbitBoardCheckpoint.TryRead(frame, out var copy), "tap " + (i + 1));
                Assert.AreEqual(frame, OrbitBoardCheckpoint.Encode(copy));
            }
            var payload = OrbitBoardCheckpoint.Encode(board);
            Assert.IsTrue(OrbitBoardCheckpoint.TryRead(payload, out var restored));
            for (int i = 0; i < 16; i++) Assert.AreEqual(board.GetCell(i), restored.GetCell(i));
            foreach (var invalid in new[] { null, "", payload.Substring(4), payload + "AAAA", new string('!', payload.Length),
                System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("score=30;merges=1")) })
                Assert.IsFalse(OrbitBoardCheckpoint.TryRead(invalid, out _));
            foreach (int offset in new[] { 0, 2, 4, 11, 12, 75 })
            {
                var bytes = System.Convert.FromBase64String(payload);
                bytes[offset] ^= 127;
                Assert.IsFalse(OrbitBoardCheckpoint.TryRead(System.Convert.ToBase64String(bytes), out _));
            }
        }
    }
}
