using Game.Features.Expedition;
using Manifests = HCGF.Generated.Manifests;
using HCGF.Kernel.Identity;
using HCGF.Economy;
using System.Collections;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Contracts.Modules;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Lifecycle;
using HCGF.Network;
using HCGF.Online.Bff;
using HCGF.Online.CloudSave;
using HCGF.Runtime.Save;
using HCGF.Runtime.Privacy;
using VContainer.Unity;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Config;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Platform;
using HCGF.Contracts.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        // Match Unity Test Framework's AllocatingGCMemoryConstraint. Mono byte counters can
        // silently return zero. Count allocation events only inside the measured operation.
        private static int Allocations(System.Action operation)
        {
            var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
            try { operation(); }
            finally
            {
                recorder.enabled = false;
                recorder.CollectFromAllThreads();
            }
            return recorder.sampleBlockCount;
        }

        // Registration only. No container resolution, SDK initialization or application startup.
        [Test]
        public void Performance_ModuleRegistration()
        {
            var ctx = new HCGF.Runtime.Settings.RuntimeModuleInstallContext(HcgfPlatforms.Editor, true);
            void Minimal(IServiceRegistrar r) =>
                Manifests._HCGF_Runtime.__HcgfAssemblyManifest.InstallModule_hcgf_runtime_core(r, ctx);
            void Iaa(IServiceRegistrar r)
            {
                Minimal(r);
                Manifests._HCGF_Monetization_Core.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_core(r, ctx);
                Manifests._HCGF_Monetization_Ads.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_ads(r, ctx);
            }
            void Hybrid(IServiceRegistrar r)
            {
                Iaa(r);
                Manifests._HCGF_Network.__HcgfAssemblyManifest.InstallProvider_hcgf_network_unity(r, ctx);
                Manifests._HCGF_Economy.__HcgfAssemblyManifest.InstallModule_hcgf_economy(r, ctx);
                Manifests._HCGF_Online.__HcgfAssemblyManifest.InstallModule_hcgf_online_cloud(r, ctx);
                Manifests._HCGF_Monetization_Purchases.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_iap(r, ctx);
                Manifests._HCGF_Monetization_Opportunities.__HcgfAssemblyManifest.InstallModule_hcgf_monetization_opportunities(r, ctx);
            }
            void Measure(string profile, System.Action<IServiceRegistrar> install)
            {
                var times = new double[100];
                int allocations = 0;
                for (int i = -5; i < times.Length; i++)
                {
                    var registrar = new HCGF.Runtime.DI.VContainerRegistrar(new ContainerBuilder());
                    double start = 0, end = 0;
                    int count = Allocations(() =>
                    {
                        start = Time.realtimeSinceStartupAsDouble;
                        install(registrar);
                        end = Time.realtimeSinceStartupAsDouble;
                    });
                    if (i < 0) continue;
                    times[i] = (end - start) * 1000;
                    allocations += count;
                }
                System.Array.Sort(times);
                Assert.Greater(allocations, 0);
                Debug.Log($"[PERF] {profile} registrationAllocations={allocations/100.0:F2} registrationP95ms={times[94]:F4}");
            }
            Measure("Minimal", Minimal);
            Measure("IAA", Iaa);
            Measure("Hybrid", Hybrid);
        }

        [UnityTest]
        public IEnumerator Performance_HudIdleAndInbox()
        {
            var start = Time.realtimeSinceStartupAsDouble;
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.FirstInteractiveReached; i++) yield return null;
            Assert.IsTrue(boot.FirstInteractiveReached);
            double elapsed = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var timings = root.Container.Resolve<BootTimings>();
            var idle = new HCGF.Runtime.Time.TimerService();
            idle.Tick(0, 0);
            int control = Allocations(() => System.GC.KeepAlive(new byte[65536]));
            Assert.Greater(control, 0, "GC.Alloc calibration failed");
            int idleCount = Allocations(() =>
            {
                for (int i = 0; i < 1000; i++) idle.Tick(.016f, .016f);
            });
            Assert.AreEqual(0, idleCount);
            for (int i = 0; i < 10; i++) yield return null;
            long editorCount = 0;
            // Stop within the same frame. In headless Editor the previous-frame aggregate
            // may be unavailable. Include an allocation in the first interval as a control.
            yield return UniTask.ToCoroutine(async () =>
            {
                var frames = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
                frames.enabled = false;
                frames.FilterToCurrentThread();
                try
                {
                    for (int i = -1; i < 60; i++)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Initialization);
                        frames.enabled = true;
                        if (i < 0) System.GC.KeepAlive(new byte[65536]);
                        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                        frames.enabled = false;
                        if (i < 0) Assert.Greater(frames.sampleBlockCount, 0, "Frame calibration failed");
                        else editorCount += frames.sampleBlockCount;
                    }
                }
                finally
                {
                    frames.enabled = false;
                    frames.CollectFromAllThreads();
                }
            });

            var game = root.Container.Resolve<OrbitMergeUseCase>();
            var save = root.Container.Resolve<ISaveService>();
            Assert.AreEqual(0, game.CreatedLabCount);
            var sequence = save.GetSequence(SaveBucket.HotProgress);
            var board = view.RenderedCells;
            var renders = view.BoardRenderCount;
            Click(view.InboxButton);
            var times = new double[100];
            int allocations = 0;
            double t = 0, end = 0;
            void Inbox()
            {
                t = Time.realtimeSinceStartupAsDouble;
                view.InboxButton.onClick.Invoke();
                end = Time.realtimeSinceStartupAsDouble;
            }
            for (int i = 0; i < times.Length; i++)
            {
                yield return null;
                var previous = view.RenderedStatusText;
                allocations += Allocations(Inbox);
                times[i] = (end - t) * 1000;
                Assert.AreNotEqual(previous, view.RenderedStatusText);
                Assert.AreSame(board, view.RenderedCells);
            }
            Assert.LessOrEqual(allocations, 2000, "Inbox averaged over 20 main-thread GC.Alloc events");
            Assert.AreEqual(renders, view.BoardRenderCount);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.AreEqual(0, game.CreatedLabCount);
            var original = new int[board.Count];
            for (int i = 0; i < board.Count; ++i) original[i] = board[i];
            var modes = new[] { Game.Core.BoardMode.Duel, Game.Core.BoardMode.Memory,
                Game.Core.BoardMode.Cargo, Game.Core.BoardMode.Snake, Game.Core.BoardMode.Pulse };
            for (int i = 0; i < 500; i++)
            {
                game.SelectMode(modes[i % modes.Length]);
                Assert.AreEqual(modes[i % modes.Length], game.CurrentMode);
                game.SelectMode(Game.Core.BoardMode.Merge);
                Assert.AreEqual(Game.Core.BoardMode.Merge, game.CurrentMode);
                if (i % 10 == 0) yield return null;
            }
            CollectionAssert.AreEqual(original, board);
            CollectionAssert.AreEqual(original, view.RenderedCells);
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Assert.AreEqual(0, game.CreatedLabCount);
            for (int i = 0; i < 20; ++i)
            {
                game.SelectMode(Game.Core.BoardMode.Rail);
                Assert.AreEqual(1, game.CreatedLabCount);
                game.SelectMode(Game.Core.BoardMode.Merge);
            }
            Assert.AreEqual(sequence, save.GetSequence(SaveBucket.HotProgress));
            Debug.Log("[Samples] idleLabs=0 switches=1000 railVisits=20 extraHotCommits=0 inboxBoardRedraws=0");
            System.Array.Sort(times);
            Debug.Log($"[PERF] sceneToHudMs={elapsed:F2} bootHudMs={timings.HudMs} idleTickAllocations={idleCount} calibration={control} editorAllocationsPerFrame={editorCount/60.0:F2} inboxAllocations={allocations/100.0:F2} inboxP95ms={times[94]:F3} inboxP99ms={times[98]:F3}");
        }
    }
}
