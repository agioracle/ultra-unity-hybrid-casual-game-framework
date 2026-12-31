using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HCGF.Codegen;
using HCGF.Contracts.Modules;
using HCGF.Kernel.Results;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace HCGF.Codegen.Tests
{
    internal static partial class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(StageAB_UnifiedProviderAndModuleCapabilities_AndGranularTopoOrder), StageAB_UnifiedProviderAndModuleCapabilities_AndGranularTopoOrder);
            Run(nameof(StageAB_ThirdPartyInternalModule_And_RegisteredWindowsMetadata), StageAB_ThirdPartyInternalModule_And_RegisteredWindowsMetadata);
            Run(nameof(StageAB_InactiveManifestNotInstantiated), StageAB_InactiveManifestNotInstantiated);
            Run(nameof(HCGF003_ReleaseBuildRejectsSimulationProvider), HCGF003_ReleaseBuildRejectsSimulationProvider);
            Run(nameof(HCGF004_AmbiguousSingleProviderRejected), HCGF004_AmbiguousSingleProviderRejected);
            Run(nameof(HCGF005_InvalidProviderSelectionRejected), HCGF005_InvalidProviderSelectionRejected);
            Run(nameof(HCGF006_MissingRequiredCapabilityRejected), HCGF006_MissingRequiredCapabilityRejected);
            Run(nameof(HCGF013_CircularModuleDependencyRejected), HCGF013_CircularModuleDependencyRejected);
            Run(nameof(HCGF001_PureGameCoreForbidsUnityEngine), HCGF001_PureGameCoreForbidsUnityEngine);
            Run(nameof(HCGF002_KitForbidsVContainer), HCGF002_KitForbidsVContainer);
            Run(nameof(HCGF007_CrossFeatureInternalAccessForbidden), HCGF007_CrossFeatureInternalAccessForbidden);
            Run(nameof(HCGF008_PlatformDirectiveInFeaturesWarned), HCGF008_PlatformDirectiveInFeaturesWarned);
            Run(nameof(HCGF009_RuntimeReflectionForbidden_And_ToolingCoreAllowed), HCGF009_RuntimeReflectionForbidden_And_ToolingCoreAllowed);
            Run(nameof(HCGF010_WallClockInPureCoreForbidden), HCGF010_WallClockInPureCoreForbidden);
            Run(nameof(HCGF011_SystemRandomInPureCoreForbidden), HCGF011_SystemRandomInPureCoreForbidden);
            Run(nameof(HCGF012_ModuleMissingParameterlessCtorForbidden), HCGF012_ModuleMissingParameterlessCtorForbidden);
            Run(nameof(Benchmark_1001Files_IncrementalStageA_Under150ms), Benchmark_1001Files_IncrementalStageA_Under150ms);
            Run(nameof(L4_MinimalOfflineZeroTax_RealRuntimeStageAB_And_ZeroOptionalLeaks), L4_MinimalOfflineZeroTax_RealRuntimeStageAB_And_ZeroOptionalLeaks);
            Run(nameof(DeactivateModule_ExcludesFromInstall_And_BlocksBrokenDependentWithHCGF006), DeactivateModule_ExcludesFromInstall_And_BlocksBrokenDependentWithHCGF006);
            Run(nameof(MultipleCardinalityProvider_InstallsAllWithoutHCGF004), MultipleCardinalityProvider_InstallsAllWithoutHCGF004);
            Run(nameof(ScenarioD_ExternalBattlePass_ZeroFrameworkChanges_And_ZeroEconomyCoupling), ScenarioD_ExternalBattlePass_ZeroFrameworkChanges_And_ZeroEconomyCoupling);
            Run(nameof(ScenarioB_IaaToHybrid_ZeroGameCodeAndAsmdefChanges), ScenarioB_IaaToHybrid_ZeroGameCodeAndAsmdefChanges);
            Run(nameof(DevSimulationProviders_EditorReady_And_ReleaseBlocked), DevSimulationProviders_EditorReady_And_ReleaseBlocked);
            Run(nameof(AndroidDevelopmentBuild_MatchesDevSimProvider), AndroidDevelopmentBuild_MatchesDevSimProvider);
            Run(nameof(SwitchProviderPriorityMinus10_OverridesDefaultPriorityZeroSelection), SwitchProviderPriorityMinus10_OverridesDefaultPriorityZeroSelection);
            Run(nameof(GenericActivatorCreateInstance_And_GameFeaturesVContainer_Caught), GenericActivatorCreateInstance_And_GameFeaturesVContainer_Caught);
            Run(nameof(HCGF014_R3ForbiddenInCoreAndKits_AllowedInFeatures), HCGF014_R3ForbiddenInCoreAndKits_AllowedInFeatures);
            Run(nameof(ProviderRequiresCapability_MissingTriggersHCGF006_And_SatisfiedPasses), ProviderRequiresCapability_MissingTriggersHCGF006_And_SatisfiedPasses);
            Run(nameof(Wave4_HcgfAlgorithmsEnforcesHcgf001_002_014), Wave4_HcgfAlgorithmsEnforcesHcgf001_002_014);
            Run(nameof(V2_HcgfSaveModelGenerator_RoundTrip_AdditiveEvolution_And_Migrate), V2_HcgfSaveModelGenerator_RoundTrip_AdditiveEvolution_And_Migrate);
            Run(nameof(V2_HcgfSaveModelGenerator_Dictionary_And_HashSet_RoundTrip), V2_HcgfSaveModelGenerator_Dictionary_And_HashSet_RoundTrip);
            Run(nameof(GeneratedCollections_EnforceReadLimitOnCommit), GeneratedCollections_EnforceReadLimitOnCommit);
            Run(nameof(GeneratedNestedValues_EvolveWithinTheirOwnFrame), GeneratedNestedValues_EvolveWithinTheirOwnFrame);
            Run(nameof(GeneratedMigrations_LoadThroughService_WithoutBypassingChains), GeneratedMigrations_LoadThroughService_WithoutBypassingChains);
            Run(nameof(V2_HcgfSaveModelGenerator_Diagnostics_HCGF015_016_017), V2_HcgfSaveModelGenerator_Diagnostics_HCGF015_016_017);
            Run(nameof(V2_ZeroTouchAutoWiring_Save_Feature_Window_In_Bootstrap), V2_ZeroTouchAutoWiring_Save_Feature_Window_In_Bootstrap);
            Run(nameof(Starters_CompileUnityFeatures), Starters_CompileUnityFeatures);

            Console.WriteLine($"HCGF Ultra Roslyn 4.3 Codegen Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void StageAB_UnifiedProviderAndModuleCapabilities_AndGranularTopoOrder()
        {
            // Consumer has smaller Order (10) than Supplier (200), but requires Supplier's provided capability!
            // Kahn topological sort MUST install Supplier BEFORE Consumer via granular TryInstallModule.
            var modAsm = CompileWithStageA("Test.Modules", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Save;
using HCGF.Contracts.Economy;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using Cysharp.Threading.Tasks;
using System.Threading;
using System;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace Test.Modules
{
    public sealed class FakeAsset : IAssets
    {
        public bool ContainsAddress(string a) => false;
        public UniTask<AssetLease<T>> LoadAsync<T>(string a, CancellationToken ct = default) where T : class => throw new NotImplementedException();
        public UniTask PreloadGroupAsync(string g, CancellationToken ct = default) => UniTask.CompletedTask;
        public UniTask UnloadUnusedAsync(CancellationToken ct = default) => UniTask.CompletedTask;
    }

    [HcgfProvider(Contract = typeof(IAssets), Id = ""test.assets"", Kind = ProviderKind.Production)]
    internal sealed class AssetProv : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar r, IModuleInstallContext c) => r.RegisterSingleton<FakeAsset, IAssets>();
    }

    [HcgfModule(Id = ""mod.consumer"", Order = 10)]
    [HcgfRequiresCapability(typeof(IAssets))]
    [HcgfRequiresCapability(typeof(IRewardFulfillmentPort))]
    internal sealed class ConsumerMod : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar r, IModuleInstallContext c) => r.RegisterInstance(""consumer"");
    }

    [HcgfModule(Id = ""mod.supplier"", Order = 200)]
    [HcgfProvidesCapability(typeof(IRewardFulfillmentPort))]
    internal sealed class SupplierMod : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar r, IModuleInstallContext c) => r.RegisterInstance(""supplier"");
    }
}");

            var (bootGen, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { modAsm }, new[] { "UNITY_EDITOR" });

            AssertNoErrors(diags);
            var idxSup = bootGen.IndexOf("InstallModule_mod_supplier(", StringComparison.Ordinal);
            var idxCon = bootGen.IndexOf("InstallModule_mod_consumer(", StringComparison.Ordinal);
            Assert(idxSup > 0 && idxCon > 0 && idxSup < idxCon, $"Expected mod.supplier before mod.consumer:\n{bootGen}");
            Assert(bootGen.Contains("ProvidedCapabilities"), "Expected ProvidedCapabilities metadata in generated bootstrap");
        }

        private static void StageAB_ThirdPartyInternalModule_And_RegisteredWindowsMetadata()
        {
            var thirdParty = CompileWithStageA("Acme.BattlePass", @"
using HCGF.Contracts.Modules;
[assembly: HcgfModuleAssembly]
namespace Acme.BattlePass
{
    [HcgfModule(Id = ""acme.battlepass"", Order = 50)]
    internal sealed class InternalPassInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar r, IModuleInstallContext c) { }
    }

    [HcgfWindow(Layer = UILayer.Popup, Cache = true, Fullscreen = false, CloseOnBack = true, Address = ""ui/battlepass"")]
    public sealed class BattlePassPresenter { }
}");
            var (bootGen, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { thirdParty }, new[] { "UNITY_EDITOR" });

            AssertNoErrors(diags);
            Assert(bootGen.Contains("\"acme.battlepass\""), "Missing acme.battlepass in RegisteredModuleIds");
            Assert(bootGen.Contains("GetRegisteredWindows"), "Missing GetRegisteredWindows");
            Assert(bootGen.Contains("Acme_BattlePass.__HcgfAssemblyManifest.Windows"), "Missing window manifest reference");
        }

        private static void StageAB_InactiveManifestNotInstantiated()
        {
            var iosOnly = CompileWithStageA("Test.IosOnly", @"
using HCGF.Contracts.Modules;
[assembly: HcgfModuleAssembly]
namespace Test.IosOnly
{
    [HcgfModule(Id = ""ios.only"", Platforms = HcgfPlatforms.Ios)]
    internal sealed class IosMod : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar r, IModuleInstallContext c) { }
    }
}");
            var (bootGen, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { iosOnly }, new[] { "UNITY_ANDROID" });

            AssertNoErrors(diags);
            Assert(!bootGen.Contains("new global::HCGF.Generated.Manifests._Test_IosOnly.__HcgfAssemblyManifest()"),
                $"Inactive manifest must not be instantiated on Android:\n{bootGen}");
        }

        private static void HCGF003_ReleaseBuildRejectsSimulationProvider()
        {
            var simAsm = CompileWithStageA("Test.Sim", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Assets;
[assembly: HcgfProviderAssembly]
namespace Test.Sim
{
    [HcgfProvider(Contract = typeof(IAssets), Id = ""sim.assets"", Kind = ProviderKind.DevelopmentSimulation)]
    internal sealed class SimProv : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            const string bootstrap = "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]";
            foreach (var platform in new[] { "UNITY_ANDROID", "UNITY_IOS", "WECHAT_MINIGAME", "DOUYIN_MINIGAME" })
            {
                foreach (var symbols in new[] { new[] { platform }, new[] { platform, "HCGF_DEV_TEST" } })
                {
                    var (_, release) = RunStageB("Game.Bootstrap", bootstrap, new[] { simAsm }, symbols);
                    AssertHasDiag(release, "HCGF003");
                }
                var (_, dev) = RunStageB("Game.Bootstrap", bootstrap, new[] { simAsm }, new[] { platform, "DEVELOPMENT_BUILD" });
                AssertNoErrors(dev);
            }
            var (_, editor) = RunStageB("Game.Bootstrap", bootstrap, new[] { simAsm }, new[] { "UNITY_EDITOR" });
            AssertNoErrors(editor);
        }

        private static void HCGF004_AmbiguousSingleProviderRejected()
        {
            var dupAsm = CompileWithStageA("Test.Dup", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Assets;
[assembly: HcgfProviderAssembly]
namespace Test.Dup
{
    [HcgfProvider(Contract = typeof(IAssets), Id = ""p1"")]
    internal sealed class P1 : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
    [HcgfProvider(Contract = typeof(IAssets), Id = ""p2"")]
    internal sealed class P2 : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (_, diags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]", new[] { dupAsm }, new[] { "UNITY_EDITOR" });
            AssertHasDiag(diags, "HCGF004");
        }

        private static void HCGF005_InvalidProviderSelectionRejected()
        {
            var (_, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Assets;
[assembly: HcgfBootstrapAssembly]
[assembly: HcgfSelectProvider(typeof(IAssets), ""nonexistent.provider"")]
", Array.Empty<MetadataReference>(), new[] { "UNITY_EDITOR" });
            AssertHasDiag(diags, "HCGF005");
        }

        private static void HCGF006_MissingRequiredCapabilityRejected()
        {
            var mod = CompileWithStageA("Test.Req", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Assets;
[assembly: HcgfModuleAssembly]
namespace Test.Req
{
    [HcgfModule(Id = ""needs.assets"")]
    [HcgfRequiresCapability(typeof(IAssets))]
    internal sealed class M : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (_, diags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]", new[] { mod }, new[] { "UNITY_EDITOR" });
            AssertHasDiag(diags, "HCGF006");
        }

        private static void HCGF013_CircularModuleDependencyRejected()
        {
            var cyc = CompileWithStageA("Test.Cycle", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
[assembly: HcgfModuleAssembly]
namespace Test.Cycle
{
    [HcgfModule(Id = ""mod.a"")]
    [HcgfProvidesCapability(typeof(IRewardFulfillmentPort))]
    [HcgfRequiresCapability(typeof(ISaveService))]
    internal sealed class A : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }

    [HcgfModule(Id = ""mod.b"")]
    [HcgfProvidesCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(IRewardFulfillmentPort))]
    internal sealed class B : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (_, diags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]", new[] { cyc }, new[] { "UNITY_EDITOR" });
            AssertHasDiag(diags, "HCGF013");
        }

        private static void HCGF001_PureGameCoreForbidsUnityEngine()
        {
            var diags = RunAnalyzer("Game.Core", @"
namespace UnityEngine { public class MonoBehaviour { } }
namespace Game.Core { public class Bad : UnityEngine.MonoBehaviour { } }
");
            AssertHasDiag(diags, "HCGF001");
        }

        private static void HCGF002_KitForbidsVContainer()
        {
            var diags = RunAnalyzer("HCGF.Kit.CheckIn", @"
namespace VContainer { public interface IContainerBuilder { } }
namespace HCGF.Kit.CheckIn { public class Bad { public VContainer.IContainerBuilder B; } }
");
            AssertHasDiag(diags, "HCGF002");
        }

        private static void HCGF007_CrossFeatureInternalAccessForbidden()
        {
            var diags = RunAnalyzer("Game.Features", @"
namespace Game.Features.Shop { internal class Secret { } }
namespace Game.Features.Home { public class Intruder { private Game.Features.Shop.Secret _s; } }
");
            AssertHasDiag(diags, "HCGF007");
        }

        private static void HCGF008_PlatformDirectiveInFeaturesWarned()
        {
            var diags = RunAnalyzer("Game.Features", @"
namespace Game.Features.Home
{
    public class Bad
    {
#if WECHAT_MINIGAME
        public int X;
#endif
    }
}");
            AssertHasDiag(diags, "HCGF008");
        }

        private static void HCGF009_RuntimeReflectionForbidden_And_ToolingCoreAllowed()
        {
            var rtDiags = RunAnalyzer("HCGF.Runtime", @"
using System;
namespace HCGF.Runtime { public class Bad { public object Make() => Activator.CreateInstance(typeof(object)); } }
");
            AssertHasDiag(rtDiags, "HCGF009");

            var toolDiags = RunAnalyzer("HCGF.Tooling.Core", @"
using System;
namespace HCGF.Tooling.Core { public class Ok { public object Make() => Activator.CreateInstance(typeof(object)); } }
");
            Assert(!toolDiags.Any(d => d.Id == "HCGF009"), "HCGF.Tooling.Core must be exempt from HCGF009");
        }

        private static void HCGF010_WallClockInPureCoreForbidden()
        {
            var diags = RunAnalyzer("Game.Core", @"
using System;
namespace Game.Core { public class Bad { public DateTime Now() => DateTime.UtcNow; } }
");
            AssertHasDiag(diags, "HCGF010");
        }

        private static void HCGF011_SystemRandomInPureCoreForbidden()
        {
            var diags = RunAnalyzer("Game.Core", @"
using System;
namespace Game.Core { public class Bad { private readonly Random _r = new Random(); } }
");
            AssertHasDiag(diags, "HCGF011");
        }

        private static void HCGF012_ModuleMissingParameterlessCtorForbidden()
        {
            var diags = RunAnalyzer("HCGF.Runtime", @"
using HCGF.Contracts.Modules;
namespace HCGF.Runtime
{
    [HcgfModule(Id = ""bad.ctor"")]
    internal sealed class BadMod : IHcgfModuleInstaller
    {
        public BadMod(int x) { }
        public void Install(IServiceRegistrar r, IModuleInstallContext c) { }
    }
}");
            AssertHasDiag(diags, "HCGF012");
        }

        private static void Benchmark_1001Files_IncrementalStageA_Under150ms()
        {
            var trees = new List<SyntaxTree>(1001);
            for (var i = 0; i < 1000; i++)
                trees.Add(CSharpSyntaxTree.ParseText($"namespace Bench {{ public sealed class Plain_{i} {{ public int Value => {i}; }} }}"));
            trees.Add(CSharpSyntaxTree.ParseText(@"
using HCGF.Contracts.Modules;
[assembly: HcgfModuleAssembly]
namespace Bench
{
    [HcgfModule(Id = ""bench.mod"")]
    internal sealed class BenchMod : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}"));

            var comp = CSharpCompilation.Create("Bench.Asm", trees, BaseRefs(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new HcgfAssemblyManifestGenerator());
            driver = driver.RunGenerators(comp); // Warm cache

            // Modify 1 unrelated file and measure incremental step
            var updatedComp = comp.ReplaceSyntaxTree(trees[0], CSharpSyntaxTree.ParseText("namespace Bench { public sealed class Plain_0 { public int Value => 999; } }"));
            var sw = Stopwatch.StartNew();
            driver.RunGenerators(updatedComp);
            sw.Stop();
            Console.WriteLine($"    [BENCH] 1,001-file warm incremental Stage-A Roslyn step: {sw.Elapsed.TotalMilliseconds:F2} ms (budget < 150 ms)");
            Assert(sw.Elapsed.TotalMilliseconds < 150.0, $"Incremental Roslyn exceeded 150 ms: {sw.Elapsed.TotalMilliseconds:F2} ms");
        }

        private static void L4_MinimalOfflineZeroTax_RealRuntimeStageAB_And_ZeroOptionalLeaks()
        {
            // Locate the real Packages/com.hcgf.framework/Runtime source files in ultra repo.
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.framework/Runtime")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate repo root containing Packages/com.hcgf.framework/Runtime");
            var repoRoot = dir.FullName;
            var runtimeDir = Path.Combine(repoRoot, "Packages/com.hcgf.framework/Runtime");
            var runtimeFiles = Directory.GetFiles(runtimeDir, "*.cs", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();
            Assert(runtimeFiles.Length >= 10, $"Expected >=10 Runtime .cs files under {runtimeDir}, found {runtimeFiles.Length}");

            var runtimeTrees = runtimeFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)).ToArray();
            var runtimeComp = CSharpCompilation.Create(
                "HCGF.Runtime",
                runtimeTrees,
                BaseRefs(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var stageADriver = CSharpGeneratorDriver.Create(new HcgfAssemblyManifestGenerator());
            stageADriver.RunGeneratorsAndUpdateCompilation(runtimeComp, out var runtimeOutComp, out var stageADiags);
            AssertNoErrors(stageADiags);

            using var rtStream = new MemoryStream();
            var rtEmit = runtimeOutComp.Emit(rtStream);
            Assert(rtEmit.Success, "Real HCGF.Runtime Stage-A emit failed:\n" + string.Join("\n", rtEmit.Diagnostics));
            var runtimeRef = MetadataReference.CreateFromImage(rtStream.ToArray());

            // Stage B: Minimal Offline Bootstrap referencing ONLY Kernel + Contracts + Runtime
            var parseOpts = CSharpParseOptions.Default.WithPreprocessorSymbols("UNITY_ANDROID");
            var bootTree = CSharpSyntaxTree.ParseText(@"
using HCGF.Contracts.Modules;
using HCGF.Generated;
[assembly: HcgfBootstrapAssembly]
namespace Minimal.Bootstrap
{
    public static class MinimalSmoke
    {
        public static void Wire(IServiceRegistrar r, IModuleInstallContext c) => HcgfGeneratedBootstrap.InstallAll(r, c);
    }
}", parseOpts);

            var bootRefs = BaseRefs().Concat(new[] { runtimeRef }).ToArray();
            var bootComp = CSharpCompilation.Create(
                "Minimal.Bootstrap",
                new[] { bootTree },
                bootRefs,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var stageBDriver = CSharpGeneratorDriver.Create(new[] { new HcgfBootstrapGenerator().AsSourceGenerator() }, parseOptions: parseOpts);
            stageBDriver.RunGeneratorsAndUpdateCompilation(bootComp, out var bootOutComp, out var stageBDiags);
            AssertNoErrors(stageBDiags);

            using var bootStream = new MemoryStream();
            var bootEmit = bootOutComp.Emit(bootStream);
            Assert(bootEmit.Success, "Minimal.Bootstrap Stage-B emit failed:\n" + string.Join("\n", bootEmit.Diagnostics));

            var genSrc = bootOutComp.SyntaxTrees.LastOrDefault()?.ToString() ?? string.Empty;
            Assert(genSrc.Contains("\"hcgf.runtime.core\""), "Missing hcgf.runtime.core in minimal bootstrap");
            Assert(genSrc.Contains("InstallProvider_hcgf_assets_local("), "Missing hcgf.assets.local in minimal bootstrap");
            Assert(genSrc.Contains("InstallProvider_hcgf_scenes_local("), "Missing hcgf.scenes.local in minimal bootstrap");
            Assert(genSrc.Contains("InstallProvider_hcgf_save_file("), "Missing hcgf.save.file in minimal bootstrap");

            // Zero-Tax assertion: ZERO optional module/monetization/online/economy tokens leaked into Minimal Offline bootstrap
            foreach (var forbidden in new[] { "HCGF.UI", "HCGF.Audio", "HCGF.Monetization", "HCGF.Online", "HCGF.Economy", "HCGF.Network" })
            {
                Assert(!genSrc.Contains(forbidden), $"Minimal Offline zero-tax violation: generated bootstrap referenced '{forbidden}'");
            }
        }

        private static void DeactivateModule_ExcludesFromInstall_And_BlocksBrokenDependentWithHCGF006()
        {
            var modAsm = CompileWithStageA("Test.Deact", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Economy;
[assembly: HcgfModuleAssembly]
namespace Test.Deact
{
    [HcgfModule(Id = ""mod.sup"", Order = 10)]
    [HcgfProvidesCapability(typeof(IRewardFulfillmentPort))]
    internal sealed class Sup : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }

    [HcgfModule(Id = ""mod.leaf"", Order = 20)]
    [HcgfRequiresCapability(typeof(IRewardFulfillmentPort))]
    internal sealed class Leaf : IHcgfModuleInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");

            // Case 1: Deactivating leaf module succeeds, emits DeactivatedModuleIds, skips installing mod.leaf
            var (okSrc, okDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
[assembly: HcgfDeactivateModule(""mod.leaf"", ""feature_off"")]
", new[] { modAsm }, new[] { "UNITY_EDITOR" });
            AssertNoErrors(okDiags);
            Assert(okSrc.Contains("DeactivatedModuleIds") && okSrc.Contains("\"mod.leaf\""), "Missing mod.leaf in DeactivatedModuleIds");
            Assert(!okSrc.Contains("InstallModule_mod_leaf("), "Deactivated mod.leaf must not be installed");
            Assert(okSrc.Contains("InstallModule_mod_sup("), "Active mod.sup must still be installed");

            // Case 2: Deactivating supplier while consumer stays active MUST fail with HCGF006
            var (_, badDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
[assembly: HcgfDeactivateModule(""mod.sup"")]
", new[] { modAsm }, new[] { "UNITY_EDITOR" });
            AssertHasDiag(badDiags, "HCGF006");
        }

        private static void MultipleCardinalityProvider_InstallsAllWithoutHCGF004()
        {
            var multiAsm = CompileWithStageA("Test.MultiAnalytics", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Analytics;
[assembly: HcgfProviderAssembly]
namespace Test.MultiAnalytics
{
    [HcgfProvider(Contract = typeof(IAnalyticsSink), Id = ""sink.a"", Order = 10)]
    internal sealed class SinkA : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }

    [HcgfProvider(Contract = typeof(IAnalyticsSink), Id = ""sink.b"", Order = 20)]
    internal sealed class SinkB : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (genSrc, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { multiAsm }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(diags);
            Assert(genSrc.Contains("GetSelectedProviders()") && genSrc.Contains("\"sink.a\"") && genSrc.Contains("\"sink.b\""),
                "Diagnostics must expose both selected multi providers");
            Assert(genSrc.Contains("InstallProvider_sink_a("), "Expected sink.a");
            Assert(genSrc.Contains("InstallProvider_sink_b("), "Expected sink.b");
        }

        private static void ScenarioD_ExternalBattlePass_ZeroFrameworkChanges_And_ZeroEconomyCoupling()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.framework/Runtime")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate repo root");
            var repoRoot = dir.FullName;

            // 1. Compile real HCGF.Runtime via Stage A
            var rtFiles = Directory.GetFiles(Path.Combine(repoRoot, "Packages/com.hcgf.framework/Runtime"), "*.cs", SearchOption.AllDirectories);
            var rtComp = CSharpCompilation.Create("HCGF.Runtime",
                rtFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)),
                BaseRefs(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            CSharpGeneratorDriver.Create(new HcgfAssemblyManifestGenerator()).RunGeneratorsAndUpdateCompilation(rtComp, out var rtOut, out var rtDiags);
            AssertNoErrors(rtDiags);
            using var rtMs = new MemoryStream();
            Assert(rtOut.Emit(rtMs).Success, "HCGF.Runtime emit failed");
            var rtRef = MetadataReference.CreateFromImage(rtMs.ToArray());

            // 2. Compile real external third-party com.acme.hcgf.battlepass via Stage A (0 framework edits, 0 Economy!)
            var bpPath = Path.Combine(repoRoot, "Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass/Runtime/AcmeBattlePassModule.cs");
            var bpRef = CompileWithStageA("Acme.BattlePass", File.ReadAllText(bpPath));

            // 3. Stage B Bootstrap referencing ONLY Kernel + Contracts + Runtime + Acme.BattlePass
            var (genSrc, bootDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { rtRef, bpRef }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(bootDiags);

            var idxCore = genSrc.IndexOf("InstallModule_hcgf_runtime_core(", StringComparison.Ordinal);
            var idxBp = genSrc.IndexOf("InstallModule_acme_battlepass(", StringComparison.Ordinal);
            Assert(idxCore > 0 && idxBp > idxCore, $"Expected hcgf.runtime.core installed before acme.battlepass:\n{genSrc}");
        }

        private static MetadataReference CompileDirWithStageA(string asmName, string dirPath, IEnumerable<MetadataReference> extraRefs, string excludeSubdir = null,
            Dictionary<string, (long bytes, double ms)> costs = null)
        {
            var watch = Stopwatch.StartNew();
            var files = Directory.GetFiles(dirPath, "*.cs", SearchOption.AllDirectories)
                .Where(f => string.IsNullOrEmpty(excludeSubdir) || f.Replace('\\', '/').IndexOf("/" + excludeSubdir + "/", StringComparison.OrdinalIgnoreCase) < 0)
                .ToArray();
            var comp = CSharpCompilation.Create(asmName,
                files.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)),
                BaseRefs().Concat(extraRefs ?? Array.Empty<MetadataReference>()),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            CSharpGeneratorDriver.Create(new HcgfAssemblyManifestGenerator()).RunGeneratorsAndUpdateCompilation(comp, out var outComp, out var diags);
            AssertNoErrors(diags);
            using var ms = new MemoryStream();
            var emit = outComp.Emit(ms);
            Assert(emit.Success, $"{asmName} emit failed:\n" + string.Join("\n", emit.Diagnostics));
            if (costs != null) costs.Add(asmName, (ms.Length, watch.Elapsed.TotalMilliseconds));
            return MetadataReference.CreateFromImage(ms.ToArray());
        }

        private static void ScenarioB_IaaToHybrid_ZeroGameCodeAndAsmdefChanges()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.monetization/Runtime")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate repo root");
            var repoRoot = dir.FullName;

            var costs = new Dictionary<string, (long bytes, double ms)>();
            var rtRef = CompileDirWithStageA("HCGF.Runtime", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Runtime"), null, costs: costs);
            var netRef = CompileDirWithStageA("HCGF.Network", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Modules/Network"), null, costs: costs);
            var ecoRef = CompileDirWithStageA("HCGF.Economy", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Modules/Economy"), new[] { rtRef }, costs: costs);
            var onlineRef = CompileDirWithStageA("HCGF.Online", Path.Combine(repoRoot, "Packages/com.hcgf.online/Runtime"), new[] { rtRef }, excludeSubdir: "Simulation", costs: costs);
            var monCoreRef = CompileDirWithStageA("HCGF.Monetization.Core", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Core"), new[] { rtRef }, costs: costs);
            var monAdsRef = CompileDirWithStageA("HCGF.Monetization.Ads", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Ads"), new[] { rtRef, monCoreRef }, costs: costs);
            var monIapRef = CompileDirWithStageA("HCGF.Monetization.Purchases", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Purchases"), new[] { rtRef, monCoreRef }, costs: costs);
            var monOppRef = CompileDirWithStageA("HCGF.Monetization.Opportunities", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Opportunities"), null, costs: costs);

            // Actual Stage A images, excluding platform SDKs, fixtures and simulation providers.
            long shared = new FileInfo(typeof(OperationResult).Assembly.Location).Length +
                new FileInfo(typeof(IHcgfModuleInstaller).Assembly.Location).Length;
            foreach (var pair in costs)
                Console.WriteLine($"[PERF] {pair.Key} IL={pair.Value.bytes} compileMs={pair.Value.ms:F2}");
            void Report(string profile, params string[] modules)
            {
                long il = shared + modules.Sum(name => costs[name].bytes);
                double ms = modules.Sum(name => costs[name].ms);
                Console.WriteLine($"[PERF] {profile} IL={il} stageAMs={ms:F2} sharedIL={shared}");
            }
            Report("Minimal", "HCGF.Runtime");
            Report("IAA", "HCGF.Runtime", "HCGF.Monetization.Core", "HCGF.Monetization.Ads");
            Report("Hybrid", costs.Keys.ToArray());

            // Production ad + IAP providers (BFF HTTP, Cloud HTTP, & IAP HTTP Gateway are built-in production providers!)
            var prodAdapters = CompileWithStageA("Test.ProdAdapters", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
[assembly: HcgfProviderAssembly]
namespace Test.ProdAdapters
{
    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = ""prod.ads"", Kind = ProviderKind.Production)]
    internal sealed class AdsP : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = ""prod.iap"", Kind = ProviderKind.Production)]
    internal sealed class IapP : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}", new[] { rtRef });

            // 1. Pure IAA Composition (ONLY Runtime + Monetization.Core + Monetization.Ads — zero Online, zero IAP, zero Economy required!)
            var (iaaSrc, iaaDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { rtRef, monCoreRef, monAdsRef, prodAdapters }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(iaaDiags);
            Assert(iaaSrc.Contains("InstallModule_hcgf_monetization_core("), "IAA missing monetization core");
            Assert(iaaSrc.Contains("InstallModule_hcgf_monetization_ads("), "IAA missing ads module");
            Assert(!iaaSrc.Contains("InstallModule_hcgf_monetization_iap("), "IAA must not install IAP");
            Assert(!iaaSrc.Contains("InstallModule_hcgf_online_cloud("), "IAA must not install Online Cloud");

            // 2. Hybrid Composition (add Economy + Network + Online + IAP + Opportunities -> ZERO Game.Core / Game.Features changes!)
            var (hybSrc, hybDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { rtRef, netRef, ecoRef, onlineRef, monCoreRef, monAdsRef, monIapRef, monOppRef, prodAdapters }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(hybDiags);
            Assert(hybSrc.Contains("InstallModule_hcgf_economy("), "Hybrid missing economy");
            Assert(hybSrc.Contains("InstallModule_hcgf_online_cloud("), "Hybrid missing online cloud");
            Assert(hybSrc.Contains("InstallModule_hcgf_monetization_core("), "Hybrid missing monetization core");
            Assert(hybSrc.Contains("InstallModule_hcgf_monetization_ads("), "Hybrid missing ads");
            Assert(hybSrc.Contains("InstallModule_hcgf_monetization_iap("), "Hybrid missing iap");
            Assert(hybSrc.Contains("InstallModule_hcgf_monetization_opportunities("), "Hybrid missing opportunities");
            Assert(hybSrc.Contains("InstallProvider_hcgf_online_bff_http("), "Hybrid missing built-in production hcgf.online.bff.http");
            Assert(hybSrc.Contains("InstallProvider_hcgf_online_cloud_http("), "Hybrid missing built-in production hcgf.online.cloud.http");
            Assert(hybSrc.Contains("InstallProvider_hcgf_monetization_iap_http("), "Hybrid missing built-in production hcgf.monetization.iap.http");
        }

        private static void DevSimulationProviders_EditorReady_And_ReleaseBlocked()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.monetization/Runtime")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate repo root");
            var repoRoot = dir.FullName;

            var rtRef = CompileDirWithStageA("HCGF.Runtime", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Runtime"), null);
            var onlineRef = CompileDirWithStageA("HCGF.Online", Path.Combine(repoRoot, "Packages/com.hcgf.online/Runtime"), new[] { rtRef }, excludeSubdir: "Simulation");
            var onlineSimRef = CompileDirWithStageA("HCGF.Online.Simulation", Path.Combine(repoRoot, "Packages/com.hcgf.online/Runtime/Simulation"), null);
            var monCoreRef = CompileDirWithStageA("HCGF.Monetization.Core", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Core"), new[] { rtRef });
            var monAdsRef = CompileDirWithStageA("HCGF.Monetization.Ads", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Ads"), new[] { rtRef, monCoreRef });
            var monIapRef = CompileDirWithStageA("HCGF.Monetization.Purchases", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Purchases"), new[] { rtRef, monCoreRef });
            var monSimRef = CompileDirWithStageA("HCGF.Monetization.Simulation", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Simulation"), null);

            var allRefs = new[] { rtRef, onlineRef, onlineSimRef, monCoreRef, monAdsRef, monIapRef, monSimRef };

            // 1. In UNITY_EDITOR with zero external SDKs, DevSim providers auto-satisfy Ads/IAP/Cloud!
            var (edSrc, edDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", allRefs, new[] { "UNITY_EDITOR" });
            AssertNoErrors(edDiags);
            Assert(edSrc.Contains("(\"HCGF.Contracts.Monetization.IAdMediationProvider\", \"hcgf.monetization.ads.sim\", (ProviderKind)1)"),
                "Diagnostics must distinguish simulated advertising");
            Assert(edSrc.Contains("InstallProvider_hcgf_monetization_ads_sim("), "Editor missing hcgf.monetization.ads.sim");
            Assert(edSrc.Contains("InstallProvider_hcgf_monetization_iap_channel_sim("), "Editor missing hcgf.monetization.iap.channel.sim");
            Assert(edSrc.Contains("InstallProvider_hcgf_monetization_iap_gateway_sim("), "Editor missing hcgf.monetization.iap.gateway.sim");
            Assert(edSrc.Contains("InstallProvider_hcgf_online_cloud_sim("), "Editor missing hcgf.online.cloud.sim");

            // 2. In Android Release (no UNITY_EDITOR / DEVELOPMENT_BUILD), DevSim providers CANNOT ship -> fails with HCGF006!
            var (relSrc, relDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", allRefs, new[] { "UNITY_ANDROID" });
            AssertHasDiag(relDiags, "HCGF006");
            Assert(!relSrc.Contains("hcgf.monetization.ads.sim"), "Release must NEVER wire DevSim providers");
        }

        private static void AndroidDevelopmentBuild_MatchesDevSimProvider()
        {
            var simAsm = CompileWithStageA("Test.DevSim", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
[assembly: HcgfProviderAssembly]
namespace Test.DevSim
{
    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = ""sim.ads"", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class SimP : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (devSrc, devDiags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { simAsm }, new[] { "UNITY_ANDROID", "DEVELOPMENT_BUILD" });
            AssertNoErrors(devDiags);
            Assert(devSrc.Contains("InstallProvider_sim_ads("), "Android DEVELOPMENT_BUILD must include DevelopmentBuild platform flag:\n" + devSrc);
        }

        private static void SwitchProviderPriorityMinus10_OverridesDefaultPriorityZeroSelection()
        {
            var provAsm = CompileWithStageA("Test.DualProviders", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
[assembly: HcgfProviderAssembly]
namespace Test.DualProviders
{
    [HcgfProvider(Contract = typeof(IPlatform), Id = ""plat.default"", Kind = ProviderKind.Production)]
    internal sealed class P1 : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
    [HcgfProvider(Contract = typeof(IPlatform), Id = ""plat.override"", Kind = ProviderKind.Production)]
    internal sealed class P2 : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}");
            var (src, diags) = RunStageB("Game.Bootstrap", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
[assembly: HcgfBootstrapAssembly]
[assembly: HcgfSelectProvider(typeof(IPlatform), ""plat.default"")]
[assembly: HcgfSelectProvider(typeof(IPlatform), ""plat.override"", -10)]
", new[] { provAsm }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(diags);
            Assert(src.Contains("(\"HCGF.Contracts.Platform.IPlatform\", \"plat.override\", (ProviderKind)0)") && !src.Contains("\"plat.default\""),
                "Diagnostics must include only the selected production provider");
            Assert(src.Contains("InstallProvider_plat_override(") && !src.Contains("InstallProvider_plat_default("),
                "Priority -10 switch-provider must beat priority 0 default selection:\n" + src);
        }

        private static void GenericActivatorCreateInstance_And_GameFeaturesVContainer_Caught()
        {
            var reflDiags = RunAnalyzer("Game.Features", @"
using System;
namespace Game.Features.Demo
{
    public static class Bad { public static object Make() => Activator.CreateInstance<object>(); }
}");
            AssertHasDiag(reflDiags, "HCGF009");

            var vcDiags = RunAnalyzer("Game.Features", @"
namespace VContainer { public interface IObjectResolver {} }
namespace Game.Features.Demo { public sealed class Bad { public VContainer.IObjectResolver R; } }");
            AssertHasDiag(vcDiags, "HCGF002");
        }

        private static MetadataReference CompileWithStageA(string asmName, string source, MetadataReference[] extraRefs = null)
        {
            var tree = CSharpSyntaxTree.ParseText(source);
            var refs = extraRefs == null ? BaseRefs() : BaseRefs().Concat(extraRefs).ToArray();
            var comp = CSharpCompilation.Create(asmName, new[] { tree }, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var driver = CSharpGeneratorDriver.Create(new HcgfAssemblyManifestGenerator());
            driver.RunGeneratorsAndUpdateCompilation(comp, out var outComp, out var genDiags);
            AssertNoErrors(genDiags);

            using var ms = new MemoryStream();
            var emit = outComp.Emit(ms);
            Assert(emit.Success, $"Failed to compile {asmName}:\n" + string.Join("\n", emit.Diagnostics));
            return MetadataReference.CreateFromImage(ms.ToArray());
        }

        private static (string GeneratedSource, ImmutableArray<Diagnostic> Diagnostics) RunStageB(
            string asmName, string source, MetadataReference[] extraRefs, string[] defines)
        {
            var parseOpts = CSharpParseOptions.Default.WithPreprocessorSymbols(defines);
            var tree = CSharpSyntaxTree.ParseText(source, parseOpts);
            var refs = BaseRefs().Concat(extraRefs).ToArray();
            var comp = CSharpCompilation.Create(asmName, new[] { tree }, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var driver = CSharpGeneratorDriver.Create(new[] { new HcgfBootstrapGenerator().AsSourceGenerator() }, parseOptions: parseOpts);
            driver.RunGeneratorsAndUpdateCompilation(comp, out var outComp, out var genDiags);
            var genSrc = outComp.SyntaxTrees.LastOrDefault()?.ToString() ?? string.Empty;
            return (genSrc, genDiags);
        }

        private static ImmutableArray<Diagnostic> RunAnalyzer(string asmName, string source)
        {
            var tree = CSharpSyntaxTree.ParseText(source);
            var comp = CSharpCompilation.Create(asmName, new[] { tree }, BaseRefs(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var withAnalyzers = comp.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new HcgfArchitectureAnalyzer()));
            return withAnalyzers.GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();
        }

        private static MetadataReference[] BaseRefs()
        {
            var list = new List<MetadataReference>();
            var tpa = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty).Split(Path.PathSeparator);
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "System.Private.CoreLib.dll",
                "System.Private.Uri.dll",
                "System.Runtime.dll",
                "System.Runtime.Extensions.dll",
                "System.Collections.dll",
                "System.Linq.dll",
                "System.Memory.dll",
                "System.IO.FileSystem.dll",
                "System.Text.RegularExpressions.dll",
                "System.Threading.dll",
                "System.Threading.Tasks.dll",
                "netstandard.dll"
            };
            foreach (var p in tpa)
                if (wanted.Contains(Path.GetFileName(p)))
                    list.Add(MetadataReference.CreateFromFile(p));

            list.Add(MetadataReference.CreateFromFile(typeof(OperationResult).Assembly.Location));
            list.Add(MetadataReference.CreateFromFile(typeof(IHcgfModuleInstaller).Assembly.Location));
            return list.ToArray();
        }

        private static void HCGF014_R3ForbiddenInCoreAndKits_AllowedInFeatures()
        {
            const string src = @"
namespace R3 { public sealed class ReactiveProperty<T> { } }
namespace Demo { public sealed class Bad { public R3.ReactiveProperty<int> X = new R3.ReactiveProperty<int>(); } }
";
            AssertHasDiag(RunAnalyzer("Game.Core", src), "HCGF014");
            AssertHasDiag(RunAnalyzer("OrbitMerge.Core", src), "HCGF014");
            AssertHasDiag(RunAnalyzer("HCGF.Kit.UtilityAI", src), "HCGF014");
            AssertNoErrors(RunAnalyzer("Game.Features", src));
        }

        private static void ProviderRequiresCapability_MissingTriggersHCGF006_And_SatisfiedPasses()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Packages/com.hcgf.monetization/Runtime")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate repo root");
            var repoRoot = dir.FullName;

            var rtRef = CompileDirWithStageA("HCGF.Runtime", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Runtime"), null);
            var netRef = CompileDirWithStageA("HCGF.Network", Path.Combine(repoRoot, "Packages/com.hcgf.framework/Modules/Network"), null);
            var onlineRef = CompileDirWithStageA("HCGF.Online", Path.Combine(repoRoot, "Packages/com.hcgf.online/Runtime"), new[] { rtRef }, excludeSubdir: "Simulation");
            var monCoreRef = CompileDirWithStageA("HCGF.Monetization.Core", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Core"), new[] { rtRef });
            var monIapRef = CompileDirWithStageA("HCGF.Monetization.Purchases", Path.Combine(repoRoot, "Packages/com.hcgf.monetization/Runtime/Purchases"), new[] { rtRef, monCoreRef });
            var iapChan = CompileWithStageA("Test.IapChan", @"
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
[assembly: HcgfProviderAssembly]
namespace Test.IapChan
{
    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = ""prod.iap"", Kind = ProviderKind.Production)]
    internal sealed class Chan : IHcgfProviderInstaller { public void Install(IServiceRegistrar r, IModuleInstallContext c) { } }
}", new[] { rtRef });

            // Case 1: Purchases in Android Release WITHOUT HCGF.Online -> winning provider hcgf.monetization.iap.http requires IBffHttpClient -> HCGF006!
            var (_, missingOnlineDiags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]",
                new[] { rtRef, monCoreRef, monIapRef, iapChan }, new[] { "UNITY_ANDROID" });
            AssertHasDiag(missingOnlineDiags, "HCGF006");

            // Case 2: Purchases + Online WITHOUT HCGF.Network -> winning provider hcgf.online.bff.http requires IHttpService -> HCGF006!
            var (_, missingNetDiags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]",
                new[] { rtRef, onlineRef, monCoreRef, monIapRef, iapChan }, new[] { "UNITY_ANDROID" });
            AssertHasDiag(missingNetDiags, "HCGF006");

            // Case 3: Purchases + Online + Network -> all transitive provider capabilities satisfied -> 0 errors!
            var (okSrc, okDiags) = RunStageB("Game.Bootstrap", "[assembly: HCGF.Contracts.Modules.HcgfBootstrapAssembly]",
                new[] { rtRef, netRef, onlineRef, monCoreRef, monIapRef, iapChan }, new[] { "UNITY_ANDROID" });
            AssertNoErrors(okDiags);
            Assert(okSrc.Contains("InstallProvider_hcgf_online_bff_http("), "Expected hcgf.online.bff.http");
            Assert(okSrc.Contains("InstallProvider_hcgf_monetization_iap_http("), "Expected hcgf.monetization.iap.http");
        }

        private static void Wave4_HcgfAlgorithmsEnforcesHcgf001_002_014()
        {
            var d1 = RunAnalyzer("HCGF.Algorithms", @"
namespace UnityEngine { public class MonoBehaviour { } }
namespace HCGF.Algorithms { public class Bad : UnityEngine.MonoBehaviour { } }
");
            AssertHasDiag(d1, "HCGF001");

            var d2 = RunAnalyzer("HCGF.Algorithms", @"
namespace VContainer { public interface IContainerBuilder { } }
namespace HCGF.Algorithms { public class Bad { public VContainer.IContainerBuilder B; } }
");
            AssertHasDiag(d2, "HCGF002");

            var d3 = RunAnalyzer("HCGF.Algorithms", @"
namespace R3 { public class ReactiveProperty<T> { } }
namespace HCGF.Algorithms { public class Bad { public R3.ReactiveProperty<int> P; } }
");
            AssertHasDiag(d3, "HCGF014");
        }

        private static void V2_HcgfSaveModelGenerator_RoundTrip_AdditiveEvolution_And_Migrate()
        {
            const string src = @"
using System.Collections.Generic;
using HCGF.Contracts.Save;

namespace Demo.Saves
{
    public enum HeroRank : byte { Bronze = 0, Silver = 1, Gold = 2 }

    [HcgfSaveStruct]
    public partial struct CombatStats
    {
        [SaveField(0)] public int Hp;
        [SaveField(1)] public float CritRate;
    }

    [HcgfSaveStruct]
    public sealed partial class NestedNote
    {
        [SaveField(0)] public string Author { get; set; }
    }

    [HcgfSave(""demo.hero"", Version = 2, Bucket = SaveBucket.HotProgress)]
    public sealed partial class HeroSave
    {
        [SaveField(0)] public int Level { get; set; }
        [SaveField(1)] public string Name { get; set; }
        [SaveField(2)] public HeroRank Rank { get; set; }
        [SaveField(3)] public CombatStats Stats { get; set; }
        [SaveField(4)] public int[] Medals { get; set; }
        [SaveField(5)] public List<string> Tags { get; } = new List<string>();
        [SaveField(6)] public NestedNote Note { get; set; }
        [SaveField(7)] public double ExtraTrailing { get; set; } = 3.5;

        partial void OnMigrate(int fromVersion, ref SaveReader reader, ref bool handled)
        {
            if (fromVersion == 1 && reader.TryReadInt32(out var oldLevel))
            {
                Level = oldLevel * 10;
                Name = ""Migrated"";
                handled = true;
            }
        }
    }
}";
            var parseOpts = new CSharpParseOptions(LanguageVersion.CSharp9);
            var tree = CSharpSyntaxTree.ParseText(src, parseOpts);
            var comp = CSharpCompilation.Create(
                "Demo.Saves.Test",
                new[] { tree },
                BaseRefs(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var driver = CSharpGeneratorDriver.Create(new[] { new HcgfSaveModelGenerator().AsSourceGenerator() }, parseOptions: parseOpts);
            driver.RunGeneratorsAndUpdateCompilation(comp, out var updatedComp, out var genDiags);
            AssertNoErrors(genDiags);

            using var ms = new MemoryStream();
            var emit = updatedComp.Emit(ms);
            Assert(emit.Success, "Generated [HcgfSave] code failed to compile:\n" + string.Join("\n", emit.Diagnostics));

            var asm = Assembly.Load(ms.ToArray());
            var heroType = asm.GetType("Demo.Saves.HeroSave");
            var statsType = asm.GetType("Demo.Saves.CombatStats");
            var noteType = asm.GetType("Demo.Saves.NestedNote");
            var rankType = asm.GetType("Demo.Saves.HeroRank");
            Assert(heroType != null && statsType != null && noteType != null, "Missing generated types");

            var model = (HCGF.Contracts.Save.ISaveableModel)Activator.CreateInstance(heroType);
            Assert(model.SaveKey == "demo.hero", "Wrong SaveKey");
            Assert(model.SchemaVersion == 2, "Wrong SchemaVersion");
            Assert(model.Bucket == HCGF.Contracts.Save.SaveBucket.HotProgress, "Wrong Bucket");

            heroType.GetProperty("Level").SetValue(model, 7);
            heroType.GetProperty("Name").SetValue(model, "Aria");
            heroType.GetProperty("Rank").SetValue(model, Enum.ToObject(rankType, (byte)2));
            var stats = Activator.CreateInstance(statsType);
            statsType.GetField("Hp").SetValue(stats, 42);
            statsType.GetField("CritRate").SetValue(stats, 0.25f);
            heroType.GetProperty("Stats").SetValue(model, stats);
            heroType.GetProperty("Medals").SetValue(model, new[] { 10, 20, 30 });
            ((List<string>)heroType.GetProperty("Tags").GetValue(model)).AddRange(new[] { "alpha", "beta" });
            var note = Activator.CreateInstance(noteType);
            noteType.GetProperty("Author").SetValue(note, "Lead");
            heroType.GetProperty("Note").SetValue(model, note);
            heroType.GetProperty("ExtraTrailing").SetValue(model, 9.25);

            var writer = new HCGF.Contracts.Save.SaveByteBufferWriter(128);
            model.Serialize(writer);
            var bytes = writer.ToArray();

            var restored = (HCGF.Contracts.Save.ISaveableModel)Activator.CreateInstance(heroType);
            restored.Deserialize(bytes, 2);
            Assert((int)heroType.GetProperty("Level").GetValue(restored) == 7, "Level mismatch");
            Assert((string)heroType.GetProperty("Name").GetValue(restored) == "Aria", "Name mismatch");
            Assert((byte)heroType.GetProperty("Rank").GetValue(restored) == 2, "Rank mismatch");
            var rStats = heroType.GetProperty("Stats").GetValue(restored);
            Assert((int)statsType.GetField("Hp").GetValue(rStats) == 42, "Nested struct Hp mismatch");
            Assert(Math.Abs((float)statsType.GetField("CritRate").GetValue(rStats) - 0.25f) < 0.0001f, "Nested struct CritRate mismatch");
            var rMedals = (int[])heroType.GetProperty("Medals").GetValue(restored);
            Assert(rMedals.Length == 3 && rMedals[2] == 30, "Array mismatch");
            var rTags = (List<string>)heroType.GetProperty("Tags").GetValue(restored);
            Assert(rTags.Count == 2 && rTags[1] == "beta", "List mismatch");
            var rNote = heroType.GetProperty("Note").GetValue(restored);
            Assert((string)noteType.GetProperty("Author").GetValue(rNote) == "Lead", "Nested class mismatch");
            Assert(Math.Abs((double)heroType.GetProperty("ExtraTrailing").GetValue(restored) - 9.25) < 0.0001, "Double mismatch");

            // Additive backward compat: payload missing trailing double field (last 8 bytes) still deserializes cleanly!
            var truncatedTrailing = bytes.Take(bytes.Length - 8).ToArray();
            restored.Deserialize(truncatedTrailing, 2);
            Assert((int)heroType.GetProperty("Level").GetValue(restored) == 7, "Additive compat failed");
            Assert(Math.Abs((double)heroType.GetProperty("ExtraTrailing").GetValue(restored)) < 0.0001, "Trailing field should stay default");

            // Schema migration v1 -> v2 via OnMigrate partial hook
            var v1Writer = new HCGF.Contracts.Save.SaveByteBufferWriter(16);
            HCGF.Contracts.Save.SaveBinaryIO.WriteInt32(v1Writer, 4);
            restored.Deserialize(v1Writer.WrittenSpan, 1);
            Assert((int)heroType.GetProperty("Level").GetValue(restored) == 40, "OnMigrate Level mismatch");
            Assert((string)heroType.GetProperty("Name").GetValue(restored) == "Migrated", "OnMigrate Name mismatch");
        }

        private static void V2_HcgfSaveModelGenerator_Dictionary_And_HashSet_RoundTrip()
        {
            const string src = @"
using System;
using System.Collections.Generic;
using HCGF.Contracts.Save;

namespace Demo.Collections
{
    [HcgfSaveStruct]
    public partial struct ItemMeta
    {
        [SaveField(0)] public int Level;
        [SaveField(1)] public bool Equipped;
    }

    [HcgfSave(""demo.inventory"", Version = 1)]
    public sealed partial class InventorySave
    {
        [SaveField(0)] public Dictionary<string, int> Counts { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        [SaveField(1)] public HashSet<string> UnlockedSkins { get; } = new HashSet<string>(StringComparer.Ordinal);
        [SaveField(2)] public Dictionary<int, ItemMeta> Items { get; set; } = new Dictionary<int, ItemMeta>();
        [SaveField(3)] public HashSet<int> ClearedStages { get; set; } = new HashSet<int>();
    }
}";
            var parseOpts = new CSharpParseOptions(LanguageVersion.CSharp9);
            var tree = CSharpSyntaxTree.ParseText(src, parseOpts);
            var comp = CSharpCompilation.Create("Demo.Collections", new[] { tree }, BaseRefs(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var driver = CSharpGeneratorDriver.Create(new[] { new HcgfSaveModelGenerator().AsSourceGenerator() }, parseOptions: parseOpts);
            driver.RunGeneratorsAndUpdateCompilation(comp, out var outComp, out var genDiags);
            AssertNoErrors(genDiags);

            using var ms = new MemoryStream();
            var emit = outComp.Emit(ms);
            Assert(emit.Success, "Collection save emit failed:\n" + string.Join("\n", emit.Diagnostics));

            var asm = Assembly.Load(ms.ToArray());
            var invType = asm.GetType("Demo.Collections.InventorySave");
            var metaType = asm.GetType("Demo.Collections.ItemMeta");
            var model = (HCGF.Contracts.Save.ISaveableModel)Activator.CreateInstance(invType);

            var counts = (Dictionary<string, int>)invType.GetProperty("Counts").GetValue(model);
            counts["sword"] = 3;
            counts["potion"] = 12;
            var skins = (HashSet<string>)invType.GetProperty("UnlockedSkins").GetValue(model);
            skins.Add("gold");
            skins.Add("cyber");
            var items = invType.GetProperty("Items").GetValue(model);
            var m1 = Activator.CreateInstance(metaType);
            metaType.GetField("Level").SetValue(m1, 9);
            metaType.GetField("Equipped").SetValue(m1, true);
            items.GetType().GetMethod("Add").Invoke(items, new object[] { 101, m1 });
            var stages = (HashSet<int>)invType.GetProperty("ClearedStages").GetValue(model);
            stages.Add(1);
            stages.Add(5);

            var writer = new HCGF.Contracts.Save.SaveByteBufferWriter(256);
            model.Serialize(writer);

            var restored = (HCGF.Contracts.Save.ISaveableModel)Activator.CreateInstance(invType);
            restored.Deserialize(writer.WrittenSpan, 1);

            var rCounts = (Dictionary<string, int>)invType.GetProperty("Counts").GetValue(restored);
            var rSkins = (HashSet<string>)invType.GetProperty("UnlockedSkins").GetValue(restored);
            var rStages = (HashSet<int>)invType.GetProperty("ClearedStages").GetValue(restored);
            var rItems = invType.GetProperty("Items").GetValue(restored);
            Assert(rCounts.Count == 2 && rCounts["sword"] == 3 && rCounts["potion"] == 12, "Dictionary<string,int> mismatch");
            Assert(rSkins.Count == 2 && rSkins.Contains("gold") && rSkins.Contains("cyber"), "HashSet<string> mismatch");
            Assert(rStages.Count == 2 && rStages.Contains(1) && rStages.Contains(5), "HashSet<int> mismatch");
            Assert((int)rItems.GetType().GetProperty("Count").GetValue(rItems) == 1, "Dictionary<int,struct> count mismatch");
            var getItemArgs = new object[] { 101, null };
            var found = (bool)rItems.GetType().GetMethod("TryGetValue").Invoke(rItems, getItemArgs);
            Assert(found && (int)metaType.GetField("Level").GetValue(getItemArgs[1]) == 9 && (bool)metaType.GetField("Equipped").GetValue(getItemArgs[1]),
                "Dictionary<int,struct> value mismatch");

            // Invalid Dictionary key (List<int> key) must trigger HCGF015
            var badTree = CSharpSyntaxTree.ParseText(@"
using System.Collections.Generic;
using HCGF.Contracts.Save;
namespace Bad { [HcgfSave(""bad.dict"")] public sealed partial class BadDict { [SaveField(0)] public Dictionary<List<int>, int> M { get; set; } } }
", parseOpts);
            var badComp = CSharpCompilation.Create("Bad.Dict", new[] { badTree }, BaseRefs(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            driver.RunGeneratorsAndUpdateCompilation(badComp, out _, out var badDiags);
            AssertHasDiag(badDiags, "HCGF015");
        }

        private static void V2_HcgfSaveModelGenerator_Diagnostics_HCGF015_016_017()
        {
            ImmutableArray<Diagnostic> RunSaveGen(string src)
            {
                var tree = CSharpSyntaxTree.ParseText(src, new CSharpParseOptions(LanguageVersion.CSharp9));
                var comp = CSharpCompilation.Create("Diag.Save", new[] { tree }, BaseRefs(),
                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                var driver = CSharpGeneratorDriver.Create(new HcgfSaveModelGenerator());
                driver.RunGeneratorsAndUpdateCompilation(comp, out _, out var diags);
                return diags;
            }

            // HCGF016: missing partial
            AssertHasDiag(RunSaveGen(@"
using HCGF.Contracts.Save;
namespace T { [HcgfSave(""k1"")] public sealed class NotPartial { [SaveField(0)] public int A { get; set; } } }
"), "HCGF016");

            // HCGF015: duplicate order & unsupported type
            AssertHasDiag(RunSaveGen(@"
using System;
using HCGF.Contracts.Save;
namespace T { [HcgfSave(""k2"")] public sealed partial class BadField { [SaveField(0)] public int A { get; set; } [SaveField(0)] public int B { get; set; } [SaveField(1)] public DateTime Bad { get; set; } } }
"), "HCGF015");

            // HCGF017: duplicate save key
            AssertHasDiag(RunSaveGen(@"
using HCGF.Contracts.Save;
namespace T {
    [HcgfSave(""dup.key"")] public sealed partial class S1 { [SaveField(0)] public int A { get; set; } }
    [HcgfSave(""dup.key"")] public sealed partial class S2 { [SaveField(0)] public int B { get; set; } }
}
"), "HCGF017");
        }

        private static void V2_ZeroTouchAutoWiring_Save_Feature_Window_In_Bootstrap()
        {
            var parseOpts = new CSharpParseOptions(LanguageVersion.CSharp9);
            const string featSrc = @"
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;

namespace Demo.Features.DailyBonus
{
    [HcgfSave(""demo.dailybonus"", Version = 1)]
    public sealed partial class DailyBonusSave
    {
        [SaveField(0)] public int ClaimCount { get; set; }
    }

    public interface IDailyBonusApi { int Count { get; } }

    [HcgfFeature(As = typeof(IDailyBonusApi))]
    public sealed class DailyBonusUseCase : IDailyBonusApi
    {
        private readonly IGameSave _save;
        public DailyBonusUseCase(IGameSave save, int bonus = 10) => _save = save;
        public int Count => _save.Read<DailyBonusSave>().ClaimCount;
    }

    [HcgfWindow(Layer = UILayer.Popup, Cache = true)]
    public sealed class DailyBonusPresenter : IWindowPresenter
    {
        private readonly DailyBonusUseCase _uc;
        public DailyBonusPresenter(DailyBonusUseCase uc) => _uc = uc;
        public UILayer Layer => UILayer.Popup;
        public bool CacheOnClose => true;
        public bool Fullscreen => false;
        public bool CloseOnBack => true;
        public bool IsOpen => false;
        public UniTask OpenInternalAsync(object args, CancellationToken ct) => UniTask.CompletedTask;
        public void BeginClose() { }
        public void CloseInternal() { }
        public void Dispose() { }
    }
}";
            var tree = CSharpSyntaxTree.ParseText(featSrc, parseOpts);
            var comp = CSharpCompilation.Create("Demo.Features", new[] { tree }, BaseRefs(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var driver = CSharpGeneratorDriver.Create(
                new[] { new HcgfSaveModelGenerator().AsSourceGenerator(), new HcgfAssemblyManifestGenerator().AsSourceGenerator() },
                parseOptions: parseOpts);
            driver.RunGeneratorsAndUpdateCompilation(comp, out var outComp, out var genDiags);
            AssertNoErrors(genDiags);

            using var ms = new MemoryStream();
            var emit = outComp.Emit(ms);
            Assert(emit.Success, "Auto-wired feature assembly failed to emit:\n" + string.Join("\n", emit.Diagnostics));
            var featRef = MetadataReference.CreateFromImage(ms.ToArray());

            var (bootGen, bootDiags) = RunStageB("Demo.Bootstrap", @"
using HCGF.Contracts.Modules;
[assembly: HcgfBootstrapAssembly]
", new[] { featRef }, new[] { "UNITY_EDITOR" });
            AssertNoErrors(bootDiags);
            Assert(bootGen.Contains("Demo_Features.__HcgfAssemblyManifest.RegisterAutoWired(registrar)"),
                "Bootstrap did not emit RegisterAutoWired call:\n" + bootGen);
            Assert(bootGen.Contains("RegisterFactory<IReadOnlyList<RegisteredWindowDescriptor>>(_ => GetRegisteredWindows(), true)"),
                "Bootstrap did not auto-register RegisteredWindowDescriptors:\n" + bootGen);
        }

        private static void AssertNoErrors(ImmutableArray<Diagnostic> diags)
        {
            var errs = diags.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (errs.Count > 0)
                throw new InvalidOperationException("Unexpected errors:\n" + string.Join("\n", errs));
        }

        private static void AssertHasDiag(ImmutableArray<Diagnostic> diags, string id)
        {
            if (!diags.Any(d => d.Id == id))
                throw new InvalidOperationException($"Expected diagnostic {id}, got: [{string.Join(", ", diags.Select(d => d.Id))}]");
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"  [PASS] {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"  [FAIL] {name}: {ex.Message}"); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }
    }
}
