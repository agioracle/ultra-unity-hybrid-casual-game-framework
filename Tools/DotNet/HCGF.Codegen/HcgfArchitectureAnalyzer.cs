using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace HCGF.Codegen
{
    /// <summary>
    /// Compile-time architectural fitness functions (HCGF001-HCGF002, HCGF007-HCGF012).
    /// Paired with HcgfBootstrapGenerator (HCGF003-HCGF006, HCGF013) to enforce all 13 compile-time rules.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class HcgfArchitectureAnalyzer : DiagnosticAnalyzer
    {
        private const string ModuleAttr = "HCGF.Contracts.Modules.HcgfModuleAttribute";
        private const string ProviderAttr = "HCGF.Contracts.Modules.HcgfProviderAttribute";

        private static readonly string[] PlatformDefines =
        {
            "UNITY_ANDROID",
            "UNITY_IOS",
            "WECHAT_MINIGAME",
            "DOUYIN_MINIGAME"
        };

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(
            DiagnosticDescriptors.NoUnityInPureAssembly,
            DiagnosticDescriptors.NoVContainerInContractsOrKits,
            DiagnosticDescriptors.CrossFeatureInternalAccess,
            DiagnosticDescriptors.PlatformDirectiveInBusinessCode,
            DiagnosticDescriptors.RuntimeReflectionForbidden,
            DiagnosticDescriptors.WallClockInPureCoreForbidden,
            DiagnosticDescriptors.NonDeterministicRandomInPureCoreForbidden,
            DiagnosticDescriptors.ModuleOrProviderRequiresParameterlessCtor,
            DiagnosticDescriptors.NoR3InPureOrHotPathAssembly);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterCompilationStartAction(startCtx =>
            {
                var asmName = startCtx.Compilation.AssemblyName ?? string.Empty;
                var isEditorOrToolOrTest =
                    asmName.EndsWith(".Editor", StringComparison.Ordinal) ||
                    asmName.EndsWith(".Tests", StringComparison.Ordinal) ||
                    asmName.EndsWith(".EditorTests", StringComparison.Ordinal) ||
                    asmName.EndsWith(".PlayModeTests", StringComparison.Ordinal) ||
                    asmName == "HCGF.Tooling.Core" ||
                    asmName.Contains(".Tooling.");
                var isGameCore = !isEditorOrToolOrTest &&
                                 (asmName == "Game.Core" || asmName.EndsWith(".Core", StringComparison.Ordinal)) &&
                                 !asmName.StartsWith("HCGF.", StringComparison.Ordinal) &&
                                 !asmName.StartsWith("Unity.", StringComparison.Ordinal) &&
                                 !asmName.StartsWith("UnityEngine", StringComparison.Ordinal);
                var isAlgorithms = asmName == "HCGF.Algorithms" ||
                                   asmName.StartsWith("HCGF.Algorithms.", StringComparison.Ordinal);
                var isPure = asmName == "HCGF.Kernel" || asmName == "HCGF.Contracts" || isGameCore ||
                             asmName == "HCGF.Tooling.Core" || isAlgorithms ||
                             asmName.StartsWith("HCGF.Kit.", StringComparison.Ordinal) ||
                             asmName.StartsWith("HCGF.Monetization.", StringComparison.Ordinal) ||
                             asmName == "HCGF.Online" || asmName.StartsWith("HCGF.Online.", StringComparison.Ordinal);
                var isFeatures = !isEditorOrToolOrTest &&
                                 (asmName == "Game.Features" || asmName.EndsWith(".Features", StringComparison.Ordinal));
                var forbidVContainer = asmName == "HCGF.Contracts" || isFeatures || isAlgorithms ||
                                       asmName.StartsWith("HCGF.Kit.", StringComparison.Ordinal) || asmName.Contains(".Kit.");
                var forbidR3 = asmName == "HCGF.Kernel" || asmName == "HCGF.Contracts" || isGameCore || isAlgorithms ||
                               asmName.StartsWith("HCGF.Kit.", StringComparison.Ordinal) || asmName.Contains(".Kit.");
                var isBusiness = isFeatures || isGameCore;
                var isRuntimeAssembly = !isEditorOrToolOrTest &&
                                        (asmName.StartsWith("HCGF.", StringComparison.Ordinal) ||
                                         asmName.StartsWith("Game.", StringComparison.Ordinal));

                // HCGF012: Verify every [HcgfModule]/[HcgfProvider] type has an accessible parameterless constructor
                startCtx.RegisterSymbolAction(symCtx =>
                {
                    if (!(symCtx.Symbol is INamedTypeSymbol named) || named.TypeKind != TypeKind.Class || named.IsAbstract)
                        return;

                    var isAnnotated = named.GetAttributes().Any(a =>
                    {
                        var full = a.AttributeClass?.ToDisplayString();
                        return full == ModuleAttr || full == ProviderAttr;
                    });
                    if (!isAnnotated)
                        return;

                    var hasAccessibleDefaultCtor = named.InstanceConstructors.Any(c =>
                        c.Parameters.Length == 0 &&
                        c.DeclaredAccessibility != Accessibility.Private &&
                        c.DeclaredAccessibility != Accessibility.Protected);

                    if (!hasAccessibleDefaultCtor)
                    {
                        var loc = named.Locations.FirstOrDefault() ?? Location.None;
                        symCtx.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.ModuleOrProviderRequiresParameterlessCtor,
                            loc,
                            named.ToDisplayString()));
                    }
                }, SymbolKind.NamedType);

                if (isPure || forbidVContainer || forbidR3 || isFeatures || isRuntimeAssembly)
                {
                    startCtx.RegisterSyntaxNodeAction(nodeCtx =>
                    {
                        var symbol = nodeCtx.SemanticModel.GetSymbolInfo(nodeCtx.Node).Symbol;
                        if (symbol == null)
                            return;

                        var typeSym = symbol as ITypeSymbol ?? symbol.ContainingType;
                        if (typeSym == null)
                            return;

                        var ns = typeSym.ContainingNamespace?.ToDisplayString() ?? string.Empty;
                        var typeFull = typeSym.ToDisplayString();

                        if (isPure && (ns == "UnityEngine" || ns.StartsWith("UnityEngine.", StringComparison.Ordinal)))
                        {
                            nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.NoUnityInPureAssembly,
                                nodeCtx.Node.GetLocation(),
                                asmName,
                                typeFull));
                        }

                        if (forbidVContainer && (ns == "VContainer" || ns.StartsWith("VContainer.", StringComparison.Ordinal)))
                        {
                            nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.NoVContainerInContractsOrKits,
                                nodeCtx.Node.GetLocation(),
                                asmName,
                                typeFull));
                        }

                        if (forbidR3 && (ns == "R3" || ns.StartsWith("R3.", StringComparison.Ordinal)))
                        {
                            nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.NoR3InPureOrHotPathAssembly,
                                nodeCtx.Node.GetLocation(),
                                asmName,
                                typeFull));
                        }

                        if (isFeatures && SymbolEqualityComparer.Default.Equals(typeSym.ContainingAssembly, nodeCtx.Compilation.Assembly))
                        {
                            var callerFeature = ExtractFeatureName(nodeCtx.ContainingSymbol?.ContainingNamespace?.ToDisplayString());
                            var targetFeature = ExtractFeatureName(ns);
                            if (callerFeature != null && targetFeature != null &&
                                !string.Equals(targetFeature, "Shared", StringComparison.Ordinal) &&
                                !string.Equals(callerFeature, targetFeature, StringComparison.Ordinal) &&
                                !ns.EndsWith(".Contracts", StringComparison.Ordinal))
                            {
                                nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                    DiagnosticDescriptors.CrossFeatureInternalAccess,
                                    nodeCtx.Node.GetLocation(),
                                    callerFeature,
                                    typeFull,
                                    targetFeature));
                            }
                        }

                        if (isRuntimeAssembly && symbol is IMethodSymbol methodSym)
                        {
                            var methodFull = $"{typeFull}.{methodSym.Name}";
                            if (methodFull == "System.AppDomain.GetAssemblies" ||
                                methodFull == "System.Reflection.Assembly.GetTypes" ||
                                methodFull == "System.Reflection.Assembly.GetExportedTypes" ||
                                methodFull == "System.Activator.CreateInstance")
                            {
                                nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                    DiagnosticDescriptors.RuntimeReflectionForbidden,
                                    nodeCtx.Node.GetLocation(),
                                    asmName,
                                    methodFull));
                            }
                        }

                        if (isGameCore && symbol is IPropertySymbol propSym)
                        {
                            var propFull = $"{typeFull}.{propSym.Name}";
                            if (propFull == "System.DateTime.Now" ||
                                propFull == "System.DateTime.UtcNow" ||
                                propFull == "System.DateTime.Today" ||
                                propFull == "System.DateTimeOffset.Now" ||
                                propFull == "System.DateTimeOffset.UtcNow" ||
                                propFull == "System.Environment.TickCount" ||
                                propFull == "System.Environment.TickCount64")
                            {
                                nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                    DiagnosticDescriptors.WallClockInPureCoreForbidden,
                                    nodeCtx.Node.GetLocation(),
                                    asmName,
                                    propFull));
                            }
                        }

                        if (isGameCore && typeFull == "System.Random")
                        {
                            nodeCtx.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.NonDeterministicRandomInPureCoreForbidden,
                                nodeCtx.Node.GetLocation(),
                                asmName,
                                typeFull));
                        }
                    }, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
                }

                if (isBusiness)
                {
                    startCtx.RegisterSyntaxTreeAction(treeCtx =>
                    {
                        var root = treeCtx.Tree.GetRoot(treeCtx.CancellationToken);
                        foreach (var trivia in root.DescendantTrivia())
                        {
                            if (!trivia.IsKind(SyntaxKind.IfDirectiveTrivia) && !trivia.IsKind(SyntaxKind.ElifDirectiveTrivia))
                                continue;
                            var text = trivia.ToString();
                            foreach (var sym in PlatformDefines)
                            {
                                if (text.IndexOf(sym, StringComparison.Ordinal) >= 0)
                                {
                                    treeCtx.ReportDiagnostic(Diagnostic.Create(
                                        DiagnosticDescriptors.PlatformDirectiveInBusinessCode,
                                        trivia.GetLocation(),
                                        sym,
                                        asmName));
                                }
                            }
                        }
                    });
                }
            });
        }

        private static string ExtractFeatureName(string ns)
        {
            if (string.IsNullOrEmpty(ns)) return null;
            const string prefix = "Game.Features.";
            if (!ns.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var rest = ns.Substring(prefix.Length);
            var dot = rest.IndexOf('.');
            return dot < 0 ? rest : rest.Substring(0, dot);
        }
    }
}
