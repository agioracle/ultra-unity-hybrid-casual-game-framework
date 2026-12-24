using System.Collections;
using Game.Bootstrap;
using Game.Features.Starter;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// Game-team owned starter PlayMode tests (never overwritten by HCGF tooling after creation).
    /// </summary>
    public sealed class StarterPlayTests
    {
        [UnityTest]
        public IEnumerator StarterGame_CompletesLevelIdempotentlyThroughRealCompositionRoot()
        {
            var go = new GameObject("TestBootstrap");
            try
            {
                var scope = go.AddComponent<GameLifetimeScope>();
                scope.Build();

                var entry = scope.Container.Resolve<GameEntry>();
                var waitFrames = 0;
                while (!entry.FirstInteractiveReached && waitFrames++ < 60)
                    yield return null;

                Assert.IsTrue(entry.FirstInteractiveReached, "GameEntry did not reach FirstInteractive.");

                var readiness = scope.Container.Resolve<IModuleReadinessRegistry>();
                Assert.AreEqual(ModuleLifecycleState.Enabled, readiness.GetModuleState("hcgf.runtime.core"));
                Assert.IsTrue(readiness.QueryCapability<ISaveService>().IsOperational);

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
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
