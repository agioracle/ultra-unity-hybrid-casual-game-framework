using System.Collections;
using System.Linq;
using HCGF.Contracts.Privacy;
using Game.Bootstrap;
using Game.Features.Starter;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// Game-team owned starter PlayMode tests (never overwritten by HCGF tooling after creation).
    /// Loads the real Assets/Game/Scenes/Boot.unity scene so scene serialization & DI boot are verified end-to-end.
    /// </summary>
    public sealed class StarterPlayTests
    {
        [UnityTest]
        public IEnumerator StarterGame_CompletesLevelIdempotentlyThroughRealCompositionRoot()
        {
            var loadOp = SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            while (!loadOp.isDone)
                yield return null;

            var scope = Object.FindObjectOfType<GameLifetimeScope>();
            Assert.IsNotNull(scope, "GameLifetimeScope missing from Boot.unity");

            var entry = scope.Container.Resolve<GameEntry>();
            var waitFrames = 0;
            while (!entry.FirstInteractiveReached && waitFrames++ < 90)
                yield return null;

            Assert.IsTrue(entry.FirstInteractiveReached, "GameEntry did not reach FirstInteractive.");

            var readiness = scope.Container.Resolve<IModuleReadinessRegistry>();
            Assert.AreEqual(ModuleLifecycleState.Enabled, readiness.GetModuleState("hcgf.runtime.core"));
            Assert.IsTrue(readiness.QueryCapability<ISaveService>().IsOperational);

            var reset = scope.Container.Resolve<System.Collections.Generic.IEnumerable<ISaveMigrator>>()
                .Single(m => m.SaveKey == "hcgf.privacy.consent" && m.FromVersion == 1);
            Assert.AreEqual(2, reset.ToVersion);
            var frame = reset.Migrate(new byte[] { (byte)ConsentState.GrantedPersonalized });
            Assert.AreEqual(9, frame.Length);
            Assert.AreEqual((byte)ConsentState.Unknown, frame[0]);

            var useCase = scope.Container.Resolve<StarterSessionUseCase>();
            var startLevel = useCase.CurrentLevel;
            var startCoins = useCase.Coins;
            var opId = OperationId.Compose("playtest", System.Guid.NewGuid().ToString("N"));

            var r1 = useCase.CompleteCurrentLevel(opId);
            Assert.IsTrue(r1.Succeeded);
            Assert.AreEqual(startLevel + 1, useCase.CurrentLevel);
            Assert.Greater(useCase.Coins, startCoins);

            // Replaying identical OperationId MUST be idempotent (zero duplicate coins)
            var afterFirstCoins = useCase.Coins;
            var r2 = useCase.CompleteCurrentLevel(opId);
            Assert.IsTrue(r2.Succeeded);
            Assert.AreEqual(afterFirstCoins, useCase.Coins);
        }
    }
}
