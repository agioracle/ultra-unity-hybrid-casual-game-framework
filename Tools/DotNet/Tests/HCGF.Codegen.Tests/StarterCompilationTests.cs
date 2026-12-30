using System;
using System.IO;
using System.Linq;
using HCGF.Runtime.Save;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace HCGF.Codegen.Tests
{
    internal static partial class Program
    {
        // CI has no Editor. Exercise the actual Unity-only button callbacks against
        // HCGF.UI and the bridge doubles, keeping each Starter in its own assembly.
        private static void Starters_CompileUnityFeatures()
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Samples/Starters")))
                root = root.Parent;
            Assert(root != null, "Missing teaching Starters");
            var options = new CSharpParseOptions(LanguageVersion.CSharp9,
                preprocessorSymbols: new[] { "UNITY_5_3_OR_NEWER" });
            var refs = BaseRefs();
            MetadataReference Compile(string name, string directory, params MetadataReference[] extra)
            {
                var files = Directory.GetFiles(Path.Combine(root.FullName, directory), "*.cs", SearchOption.AllDirectories);
                Assert(files.Length > 0, "Missing sources in " + directory);
                if (name == "UnityBridge")
                    files = files.Append(Path.Combine(root.FullName,
                        "Packages/com.hcgf.framework/Runtime/Settings/HcgfModuleSettingsAsset.cs")).ToArray();
                var trees = files.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path));
                var compilation = CSharpCompilation.Create(name, trees, refs.Concat(extra),
                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                CSharpGeneratorDriver.Create(new[] { new HcgfSaveModelGenerator().AsSourceGenerator(),
                    new HcgfAssemblyManifestGenerator().AsSourceGenerator() }, parseOptions: options)
                    .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out var diagnostics);
                AssertNoErrors(diagnostics);
                using var output = new MemoryStream();
                var emit = generated.Emit(output);
                Assert(emit.Success, directory + "\n" + string.Join("\n", emit.Diagnostics));
                return MetadataReference.CreateFromImage(output.ToArray());
            }

            var unity = Compile("UnityBridge", "Tools/DotNet/HCGF.BridgeCompileStubs");
            var runtime = MetadataReference.CreateFromFile(typeof(ShardedSaveService).Assembly.Location);
            var ui = Compile("HCGF.UI", "Packages/com.hcgf.framework/Modules/UI", unity, runtime);
            foreach (var stage in new[] { "01_Prototype", "02_IAA", "03_Hybrid" })
            {
                var game = $"Samples/Starters/{stage}/Assets/Game";
                var core = Compile("Game.Core", game + "/Core");
                Compile("Game.Features", game + "/Features", core, ui, unity);
            }
        }
    }
}
