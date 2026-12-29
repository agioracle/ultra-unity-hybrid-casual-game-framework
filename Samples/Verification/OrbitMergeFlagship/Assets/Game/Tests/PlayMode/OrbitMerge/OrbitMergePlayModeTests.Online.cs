using HCGF.Kernel.Identity;
using System.Collections;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Contracts.Lifecycle;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Online.CloudSave;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Economy;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        [Test]
        public void BffDevelopmentOrigin_RestrictsLoopback_AndRejectsMalformedFlags()
        {
            Assert.AreEqual("http://127.0.0.1:80", DevelopmentBff.Origin(80, DevelopmentBff.UseHttps(null)));
            Assert.AreEqual("https://127.0.0.1:65535", DevelopmentBff.Origin(65535, DevelopmentBff.UseHttps("1")));
            Assert.IsFalse(DevelopmentBff.UseHttps("0"));
            Assert.Throws<System.ArgumentException>(() => DevelopmentBff.UseHttps("yes"));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => DevelopmentBff.Origin(0, true));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => DevelopmentBff.Origin(65536, false));
        }

        [UnityTest]
        public IEnumerator LocalGoBff_ArchiveRace_Conflict_Union_And_Replay()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var owner = services.Resolve<IPlayerSession>().Current;
            var save = services.Resolve<ISaveService>();
            var before = save.GetSequence(SaveBucket.HotProgress);
            yield return null;
            Click(view.LiveButton);
            Click(view.BuyNoAdsButton);
            var local = view.RenderedStatsText;
            IEnumerator Race(string expected)
            {
                Click(view.FlushButton);
                float limit = Time.realtimeSinceStartup + 14;
                while (view.RenderedStatusText.StartsWith("Checking archive") && Time.realtimeSinceStartup < limit)
                    yield return null;
                StringAssert.Contains("BFF " + expected, view.RenderedStatusText);
                Assert.AreEqual(local, view.RenderedStatsText);
            }
            yield return Race("A v1 Red+Gold");
            yield return Race("B conflict. Retry blocked");
            yield return Race("v2 Red+Gold+Blue");
            yield return Race("Verified v2. 3 badges. Hot v0. Offline 2/0");
            yield return Race("C/D blocked. Proof rejected. Hot 0 Cold 2");
            yield return Race("Verified v2. 3 badges. Hot v0. Offline 2/0");
            Assert.AreEqual(before, save.GetSequence(SaveBucket.HotProgress));
            Assert.IsTrue(services.Resolve<IPlayerSession>().IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator Network_StalledLoopback_Timeout_And_Cancel_While_Paused()
        {
            if (!Application.isEditor) Assert.Ignore("Editor-only loopback listener");
            // The local server queues connections without responding. All client traffic uses the framework.
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            var scale = Time.timeScale;
            try
            {
                listener.Start();
                var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                var http = new UnityHttpService(DevelopmentBff.EditorOrigin(port), timeoutSeconds: 1, maxGetRetries: 0);
                Time.timeScale = 0;
                var start = Time.realtimeSinceStartupAsDouble;
                var fetch = http.GetAsync("/stall", allowRetry: false);
                while (fetch.Status == UniTaskStatus.Pending && Time.realtimeSinceStartupAsDouble - start < 4)
                    yield return null;
                Assert.IsTrue(listener.Pending(), "Request never reached the loopback listener");
                Assert.AreEqual(UniTaskStatus.Succeeded, fetch.Status);
                var failure = fetch.GetAwaiter().GetResult();
                Assert.AreEqual(0, failure.StatusCode);
                Assert.IsFalse(failure.IsSuccess);
                Assert.IsNotEmpty(failure.Error);
                Assert.That(Time.realtimeSinceStartupAsDouble - start, Is.InRange(0.75, 3.0));

                using (var cancel = new System.Threading.CancellationTokenSource())
                {
                    var pending = http.GetAsync("/cancel", allowRetry: false, ct: cancel.Token);
                    Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
                    cancel.Cancel();
                    for (var i = 0; i < 10 && pending.Status == UniTaskStatus.Pending; i++) yield return null;
                    Assert.AreEqual(UniTaskStatus.Canceled, pending.Status);
                    Assert.Catch<System.OperationCanceledException>(() => pending.GetAwaiter().GetResult());
                }
            }
            finally
            {
                Time.timeScale = scale;
                listener.Stop();
            }
        }

        [UnityTest]
        public IEnumerator LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT")))
                Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.UndoButton);
            void Tap(int i) => Click(view.CellButton(i));
            IEnumerator Fetch(bool fail)
            {
                Click(fail ? view.FlushButton : view.QueueButton);
                var limit = Time.realtimeSinceStartup + 12;
                while (view.RenderedStatusText.StartsWith("Fetching") && Time.realtimeSinceStartup < limit)
                    yield return null;
                StringAssert.Contains(fail ? "HTTP 503. Kept previous values." : "BFF applied", view.RenderedStatusText);
            }
            Tap(1);
            yield return Fetch(true);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            Tap(10);
            yield return Fetch(false);
            StringAssert.Contains("Drop 3   go-4", view.RenderedStatsText);
            Tap(11);
            StringAssert.Contains("Drop 4   go-4", view.RenderedStatsText);
            // Polling an unchanged deployment must not erase the previous rollback target.
            yield return Fetch(false);
            yield return Fetch(true);
            Tap(3);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            Tap(3);
            StringAssert.Contains("No previous version", view.RenderedStatusText);
            Click(view.QueueButton);
            Tap(1);
            yield return new WaitForSeconds(.2f);
            StringAssert.Contains("Drop 3   v1", view.RenderedStatsText);
            yield return Fetch(false);
            Tap(15);
            StringAssert.Contains("Drop in 4", view.RenderedStatsText);
            Tap(12);
            StringAssert.Contains("Drop in 3", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator LocalGoBff_MigrationPreservesConflictingOrders()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var client = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(client);
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(client);
                var run = System.Guid.NewGuid().ToString("N");
                var guest = "com.studio.savelab__memory__guest_" + run;
                var member = "com.studio.savelab__memory__member_" + run;
                const string sku = "gems_500";
                const string store = "wechat_midas";
                var first = await gateway.PrecreateOrderAsync(guest, sku, store, run, default);
                var second = await gateway.PrecreateOrderAsync(member, sku, store, run, default);
                Assert.IsTrue(first.Succeeded && second.Succeeded);
                Assert.AreNotEqual(first.Value, second.Value);
                var result = await cloud.MigrateGuestAsync(guest, member, run, default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, result.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.VerificationFailed, result.Reason);
                var original = await gateway.PollOrderStatusAsync(guest, first.Value, sku, store, default);
                var target = await gateway.PollOrderStatusAsync(member, second.Value, sku, store, default);
                Assert.IsTrue(original.Succeeded && original.Value.IsPendingServerPush);
                Assert.IsTrue(target.Succeeded && target.Value.IsPendingServerPush);
                // A separate, empty test account proves that the failed attempt rolled back the migration ID.
                var clean = member + "_clean";
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, clean, run, default)).Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, clean, run, default)).Succeeded);
                var moved = await gateway.PollOrderStatusAsync(clean, first.Value, sku, store, default);
                Assert.IsTrue(moved.Succeeded && moved.Value.IsPendingServerPush);
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_RetiredGuest_CannotResumeCommerce()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var client = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(client);
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(client);
                var run = System.Guid.NewGuid().ToString("N");
                var guest = new PlatformScope("com.studio.savelab", "memory", PlayerId.Parse("guest_" + run));
                var member = new PlatformScope("com.studio.savelab", "memory", PlayerId.Parse("member_" + run));
                using var staleDevice = new HCGF.Runtime.Lifecycle.PlayerSessionService();
                staleDevice.SignIn(guest, true);
                var rewards = new HCGF.Monetization.Core.Fulfillment.HttpRemoteRewardFulfillmentPort(client, staleDevice);
                const string store = "wechat_midas";
                const string sku = "gems_500";
                var order = await gateway.PrecreateOrderAsync(guest.StorageId, sku, store, "before", default);
                Assert.IsTrue(order.Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest.StorageId, member.StorageId, run, default)).Succeeded);

                // Old device still holds its original session. Never acknowledge or cancel a paid receipt here.
                var reserve = await gateway.PrecreateOrderAsync(guest.StorageId, sku, store, "after", default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, reserve.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.OwnerChanged, reserve.Reason);
                var poll = await gateway.PollOrderStatusAsync(guest.StorageId, order.Value, sku, store, default);
                Assert.IsTrue(poll.IsPendingRecovery && poll.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var receipt = await gateway.VerifyReceiptAsync(guest.StorageId, run, sku, "apple", "mock_" + run, default);
                Assert.IsTrue(receipt.IsPendingRecovery && receipt.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var reward = await rewards.FulfillAuthoritativeAsync(
                    new RewardSpec(new ItemAmount("bonus", 7, AssetAuthority.Authoritative)), "lab", OperationId.Compose("bonus", run));
                Assert.IsTrue(reward.IsPendingRecovery && reward.Reason == HCGF.Kernel.Results.ErrorCode.OwnerChanged);
                var moved = await gateway.PollOrderStatusAsync(member.StorageId, order.Value, sku, store, default);
                Assert.IsTrue(moved.Succeeded && moved.Value.IsPendingServerPush);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest.StorageId, member.StorageId, run, default)).Succeeded);
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_SessionStorageOutage_RetainsTokenAndSave()
        {
            var marker = System.Environment.GetEnvironmentVariable("HCGF_TEST_SESSION_MARKER");
            if (string.IsNullOrEmpty(marker)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"), out var port) && port > 0);
            return UniTask.ToCoroutine(async () =>
            {
                async UniTask Signal(string suffix)
                {
                    var path = marker + suffix;
                    System.IO.File.WriteAllText(path, "ready");
                    var deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + 20;
                    while (!System.IO.File.Exists(path + ".done"))
                    {
                        if (UnityEngine.Time.realtimeSinceStartupAsDouble >= deadline)
                            Assert.Fail("Session fixture timed out " + suffix);
                        await UniTask.Yield();
                    }
                }

                var session = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(port)));
                var cloud = new HttpCloudSaveTransport(session);
                var scope = "session-outage-" + System.Guid.NewGuid().ToString("N");
                var original = await session.EnsureScopeTokenAsync(scope);
                Assert.IsFalse(string.IsNullOrEmpty(original));
                const string payload = "b3JiaXQ=";
                var first = await cloud.PutCasAsync(scope, 0, payload, default);
                Assert.IsTrue(first.Succeeded && first.Value.Succeeded);
                try
                {
                    await Signal(".offline");
                    var read = await session.GetAuthenticatedAsync(scope, "/v1/save", allowRetry: false);
                    var write = await session.PostAuthenticatedAsync(scope, "/v1/save",
                        "{\"expectedVersion\":1,\"payloadBase64\":\"Ag==\"}");
                    Assert.AreEqual(503, read.StatusCode);
                    Assert.AreEqual(503, write.StatusCode);
                }
                finally
                {
                    await Signal(".restore");
                }
                var restored = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(restored.Succeeded);
                Assert.AreEqual(1, restored.Value.Version);
                Assert.AreEqual(payload, restored.Value.PayloadBase64);
                var current = await session.EnsureScopeTokenAsync(scope);
                Assert.IsTrue(original == current, "Storage outage replaced a valid session");
            });
        }

        [UnityTest]
        public IEnumerator LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation()
        {
            var port = System.Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT");
            if (string.IsNullOrEmpty(port)) Assert.Ignore("Run Tools/Scripts/run_unity_tests.sh sample");
            Assert.IsTrue(ushort.TryParse(port, out var number) && number > 0);
            return UniTask.ToCoroutine(async () =>
            {
                var session = new BffSessionClient(new UnityHttpService(DevelopmentBff.EditorOrigin(number)));
                var cloud = new HttpCloudSaveTransport(session);
                var scope = "orbit-" + System.Guid.NewGuid().ToString("N");
                Assert.IsTrue((await session.AuthenticateScopeAsync(scope)).Succeeded, "session");
                Assert.IsTrue((await session.FetchServerTimeUtcMsAsync()) > 0, "server time");
                var first = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(first.Succeeded);
                Assert.AreEqual(0, first.Value.Version);
                const string payload = "b3JiaXQ=";
                // A reused header map must never change the account selected by the session.
                var otherToken = await session.EnsureScopeTokenAsync(scope + "-other");
                Assert.IsFalse(string.IsNullOrEmpty(otherToken));
                var staleHeaders = new System.Collections.Generic.Dictionary<string, string>
                    { ["aUtHoRiZaTiOn"] = "Bearer " + otherToken };
                var blocked = await session.PostAuthenticatedAsync(scope, "/v1/save",
                    "{\"expectedVersion\":0,\"payloadBase64\":\"b3JiaXQ=\"}", extraHeaders: staleHeaders);
                Assert.AreEqual(0, blocked.StatusCode);
                Assert.AreEqual("reserved_authorization_header", blocked.Error);
                // An expected version from another device can outlive a cleared bucket.
                // The 409 must still identify the current account and the empty ColdArchive.
                var missing = await cloud.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 2, payload, null, default);
                Assert.IsTrue(missing.Succeeded && missing.Value.Conflict, "Missing bucket conflict");
                Assert.AreEqual(0L, missing.Value.RemoteDocument.Version);
                Assert.IsEmpty(missing.Value.RemoteDocument.PayloadBase64);
                var retried = await cloud.PutBucketCasAsync(scope, SaveBucket.ColdArchive, 0, payload, null, default);
                Assert.IsTrue(retried.Succeeded && retried.Value.Succeeded);
                var archive = await cloud.GetLatestBucketAsync(scope, SaveBucket.ColdArchive, default);
                Assert.IsTrue(archive.Succeeded && archive.Value.Version == 1);
                Assert.AreEqual(payload, archive.Value.PayloadBase64);
                var write = await cloud.PutCasAsync(scope, 0, payload, default);
                Assert.IsTrue(write.Succeeded && write.Value.Succeeded, "CAS");
                Assert.AreEqual(1, write.Value.NewVersion);
                var stale = await cloud.PutCasAsync(scope, 0, "c3RhbGU=", default);
                Assert.IsTrue(stale.Succeeded && stale.Value.Conflict, "expected HTTP 409");
                Assert.AreEqual(payload, stale.Value.RemoteDocument.PayloadBase64);
                var other = await cloud.GetLatestAsync(scope + "-other", default);
                Assert.IsTrue(other.Succeeded);
                Assert.AreEqual(0, other.Value.Version);
                Assert.IsEmpty(other.Value.PayloadBase64);
                var restored = await cloud.GetLatestAsync(scope, default);
                Assert.IsTrue(restored.Succeeded);
                Assert.AreEqual(payload, restored.Value.PayloadBase64);
                Assert.AreEqual(1, restored.Value.Version);

                var prefix = "com.studio.savelab__memory__";
                var guest = prefix + "guest_" + scope;
                var member = prefix + "member_" + scope;
                var moveId = "move-" + scope;
                Assert.IsTrue((await cloud.PutCasAsync(guest, 0, payload, default)).Value.Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, member, moveId, default)).Succeeded);
                Assert.IsTrue((await cloud.MigrateGuestAsync(guest, member, moveId, default)).Succeeded);
                Assert.IsFalse((await cloud.MigrateGuestAsync(guest, member + "_other", moveId, default)).Succeeded);
                var memberData = await cloud.GetLatestAsync(member, default);
                var guestData = await cloud.GetLatestAsync(guest, default);
                Assert.IsTrue(memberData.Succeeded);
                Assert.AreEqual(1L, memberData.Value.Version);
                Assert.AreEqual(payload, memberData.Value.PayloadBase64);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, guestData.Status);
                Assert.AreEqual(HCGF.Kernel.Results.ErrorCode.OwnerChanged, guestData.Reason);

                // Development BFF only. No store SDK, money or webhook is involved.
                var gateway = new HCGF.Monetization.Purchases.Gateways.HttpPurchaseVerificationGateway(session);
                foreach (var store in new[] { "wechat_midas", "douyin_pay" })
                {
                    var key = scope + "-" + store;
                    var order = await gateway.PrecreateOrderAsync(scope, "gems_500", store, key, default);
                    Assert.IsTrue(order.Succeeded, store);
                    var replay = await gateway.PrecreateOrderAsync(scope, "gems_500", store, key, default);
                    Assert.IsTrue(replay.Succeeded);
                    Assert.AreEqual(order.Value, replay.Value);
                    var mismatch = await gateway.PrecreateOrderAsync(scope, "no_ads_pack", store, key, default);
                    Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, mismatch.Status);
                    var wrongProduct = await gateway.PollOrderStatusAsync(scope, order.Value, "no_ads_pack", store, default);
                    Assert.IsTrue(wrongProduct.IsPendingRecovery && wrongProduct.Value == null);
                    var otherStore = store == "wechat_midas" ? "douyin_pay" : "wechat_midas";
                    var wrongChannel = await gateway.PollOrderStatusAsync(scope, order.Value, "gems_500", otherStore, default);
                    Assert.IsTrue(wrongChannel.IsPendingRecovery && wrongChannel.Value == null);
                    var pending = await gateway.PollOrderStatusAsync(scope, order.Value, "gems_500", store, default);
                    Assert.IsTrue(pending.Succeeded && pending.Value.IsPendingServerPush);
                    Assert.IsNull(pending.Value.Rewards);
                    var foreign = await gateway.PollOrderStatusAsync(scope + "-other", order.Value, default);
                    Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, foreign.Status);
                }
                var empty = await gateway.VerifyReceiptAsync(scope, "empty", "gems_500", "apple", "", default);
                Assert.AreEqual(HCGF.Kernel.Results.OperationStatus.Rejected, empty.Status);
            });
        }
    }
}
