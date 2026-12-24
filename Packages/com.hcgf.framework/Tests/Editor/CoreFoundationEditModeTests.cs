using System;
using System.IO;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Tooling.Core;
using NUnit.Framework;

namespace HCGF.Framework.Tests
{
    public sealed class CoreFoundationEditModeTests
    {
        [Test]
        public void Kernel_OperationResult_And_PlatformScope_WorkInUnityEditor()
        {
            var res = OperationResult.Completed("unity_rcpt");
            Assert.IsTrue(res.Succeeded);
            Assert.AreEqual("unity_rcpt", res.Receipt);

            var scope = new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("editor_player"));
            Assert.IsTrue(scope.IsValid);
        }

        [Test]
        public void ShardedSaveService_RoundTripsAndFencesInEditMode()
        {
            var store = new InMemoryBucketStore();
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("p_edit")), true);
            var claims = new LocalClaimLedgerModel();
            var save = new ShardedSaveService(store, session, new ISaveableModel[] { claims });
            save.LoadForCurrentSession();

            var opId = OperationId.Compose("edit", "1");
            using (var batch = save.BeginBatch(SaveBucket.HotProgress))
            {
                Assert.IsTrue(claims.TryReserveOnce(batch, opId));
                Assert.IsTrue(save.Commit(batch).Succeeded);
            }
            Assert.IsTrue(claims.HasClaimed(opId));
        }

        [Test]
        public void ToolingCore_FileOwnershipAudit_PassesInsideUnityEditor()
        {
            var root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            var issues = FileOwnershipClassifier.AuditGeneratedFiles(root);
            Assert.AreEqual(0, issues.Count, string.Join("\n", issues));
        }
    }
}
