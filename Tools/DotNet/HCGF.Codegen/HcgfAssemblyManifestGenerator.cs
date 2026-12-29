using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HCGF.Codegen
{
    /// <summary>
    /// Stage A Incremental Generator: runs per assembly on local syntax trees only (O(local files)).
    /// Emits a zero-reflection __HcgfAssemblyManifest with per-entry direct static methods
    /// (InstallModule_<SafeId> / InstallProvider_<SafeId>) enabling true IL2CPP static stripping
    /// of unselected providers and deactivated modules, plus static window metadata.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class HcgfAssemblyManifestGenerator : IIncrementalGenerator
    {
        private const string ModuleAttr = "HCGF.Contracts.Modules.HcgfModuleAttribute";
        private const string ProviderAttr = "HCGF.Contracts.Modules.HcgfProviderAttribute";
        private const string RequiresAttr = "HCGF.Contracts.Modules.HcgfRequiresCapabilityAttribute";
        private const string ProvidesAttr = "HCGF.Contracts.Modules.HcgfProvidesCapabilityAttribute";
        private const string WindowAttr = "HCGF.Contracts.Modules.HcgfWindowAttribute";
        private const string FeatureAttr = "HCGF.Contracts.Modules.HcgfFeatureAttribute";
        private const string SaveAttr = "HCGF.Contracts.Save.HcgfSaveAttribute";
        private const string WindowPresenterIface = "HCGF.Contracts.UI.IWindowPresenter";

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var candidates = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: static (node, _) => node is ClassDeclarationSyntax cds && cds.AttributeLists.Count > 0,
                    transform: static (ctx, _) => ExtractCandidates(ctx))
                .SelectMany(static (arr, _) => arr)
                .Collect();

            var assemblyName = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Unnamed");

            context.RegisterSourceOutput(candidates.Combine(assemblyName), static (spc, pair) =>
            {
                var items = pair.Left;
                var asmName = pair.Right;
                if (items.IsDefaultOrEmpty)
                    return;

                EmitManifest(spc, asmName, items);
            });
        }

        private static ImmutableArray<CandidateEntry> ExtractCandidates(GeneratorSyntaxContext ctx)
        {
            var symbol = ctx.SemanticModel.GetDeclaredSymbol(ctx.Node) as INamedTypeSymbol;
            if (symbol == null || symbol.IsAbstract || symbol.TypeKind != TypeKind.Class)
                return ImmutableArray<CandidateEntry>.Empty;

            var attrs = symbol.GetAttributes();
            var fullType = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var builder = ImmutableArray.CreateBuilder<CandidateEntry>();

            foreach (var attr in attrs)
            {
                var attrName = attr.AttributeClass?.ToDisplayString();
                if (attrName == ModuleAttr)
                {
                    var id = GetNamedString(attr, "Id") ?? symbol.Name;
                    var order = GetNamedInt(attr, "Order", 100);
                    var platforms = GetNamedInt(attr, "Platforms", 63);
                    var reqs = new List<string>();
                    var provs = new List<string>();
                    foreach (var other in attrs)
                    {
                        var otherName = other.AttributeClass?.ToDisplayString();
                        if (otherName == RequiresAttr && other.ConstructorArguments.Length == 1 &&
                            other.ConstructorArguments[0].Value is INamedTypeSymbol reqType)
                        {
                            reqs.Add(reqType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                        }
                        else if (otherName == ProvidesAttr && other.ConstructorArguments.Length == 1 &&
                                 other.ConstructorArguments[0].Value is INamedTypeSymbol provType)
                        {
                            provs.Add(provType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                        }
                    }

                    builder.Add(new CandidateEntry(
                        kind: CandidateKind.Module,
                        typeName: fullType,
                        id: id,
                        order: order,
                        platforms: platforms,
                        contractType: string.Empty,
                        providerKind: 0,
                        requiredCapabilities: string.Join("|", reqs),
                        providedCapabilities: string.Join("|", provs),
                        windowLayer: 0,
                        windowCache: false,
                        windowFullscreen: false,
                        windowCloseOnBack: false,
                        windowAddress: string.Empty));
                }
                else if (attrName == ProviderAttr)
                {
                    var contract = GetNamedType(attr, "Contract");
                    var id = GetNamedString(attr, "Id") ?? symbol.Name;
                    var pKind = GetNamedInt(attr, "Kind", 0);
                    var platforms = GetNamedInt(attr, "Platforms", 63);
                    var order = GetNamedInt(attr, "Order", 100);
                    if (string.IsNullOrEmpty(contract))
                        continue;

                    var reqs = new List<string>();
                    foreach (var other in attrs)
                    {
                        var otherName = other.AttributeClass?.ToDisplayString();
                        if (otherName == RequiresAttr && other.ConstructorArguments.Length == 1 &&
                            other.ConstructorArguments[0].Value is INamedTypeSymbol reqType)
                        {
                            reqs.Add(reqType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                        }
                    }

                    builder.Add(new CandidateEntry(
                        kind: CandidateKind.Provider,
                        typeName: fullType,
                        id: id,
                        order: order,
                        platforms: platforms,
                        contractType: contract,
                        providerKind: pKind,
                        requiredCapabilities: string.Join("|", reqs),
                        providedCapabilities: string.Empty,
                        windowLayer: 0,
                        windowCache: false,
                        windowFullscreen: false,
                        windowCloseOnBack: false,
                        windowAddress: string.Empty));
                }
                else if (attrName == WindowAttr)
                {
                    var layer = GetNamedInt(attr, "Layer", 3);
                    var cache = GetNamedBool(attr, "Cache", false);
                    var fullscreen = GetNamedBool(attr, "Fullscreen", false);
                    var closeOnBack = GetNamedBool(attr, "CloseOnBack", true);
                    var address = GetNamedString(attr, "Address");
                    if (string.IsNullOrWhiteSpace(address))
                        address = BuildDefaultWindowAddress(symbol.Name);

                    var autoWireExpr = ImplementsInterface(symbol, WindowPresenterIface)
                        ? BuildFactoryBody(symbol, fullType)
                        : string.Empty;

                    builder.Add(new CandidateEntry(
                        kind: CandidateKind.Window,
                        typeName: fullType,
                        id: symbol.Name,
                        order: 0,
                        platforms: 63,
                        contractType: autoWireExpr,
                        providerKind: 0,
                        requiredCapabilities: string.Empty,
                        providedCapabilities: string.Empty,
                        windowLayer: layer,
                        windowCache: cache,
                        windowFullscreen: fullscreen,
                        windowCloseOnBack: closeOnBack,
                        windowAddress: address));
                }
                else if (attrName == FeatureAttr)
                {
                    var asType = GetNamedType(attr, "As") ?? string.Empty;
                    var lifetime = GetNamedInt(attr, "Lifetime", 0); // 0 = Singleton, 1 = Transient
                    var factoryBody = BuildFactoryBody(symbol, fullType);
                    if (!string.IsNullOrEmpty(factoryBody))
                    {
                        builder.Add(new CandidateEntry(
                            kind: CandidateKind.Feature,
                            typeName: fullType,
                            id: fullType,
                            order: lifetime,
                            platforms: 63,
                            contractType: asType,
                            providerKind: 0,
                            requiredCapabilities: factoryBody,
                            providedCapabilities: string.Empty,
                            windowLayer: 0,
                            windowCache: false,
                            windowFullscreen: false,
                            windowCloseOnBack: false,
                            windowAddress: string.Empty));
                    }
                }
                else if (attrName == SaveAttr)
                {
                    var hasDefaultCtor = symbol.InstanceConstructors.Any(c =>
                        c.Parameters.Length == 0 &&
                        c.DeclaredAccessibility != Accessibility.Private &&
                        c.DeclaredAccessibility != Accessibility.Protected);
                    if (hasDefaultCtor)
                    {
                        builder.Add(new CandidateEntry(
                            kind: CandidateKind.SaveModel,
                            typeName: fullType,
                            id: fullType,
                            order: 0,
                            platforms: 63,
                            contractType: string.Empty,
                            providerKind: 0,
                            requiredCapabilities: string.Empty,
                            providedCapabilities: string.Empty,
                            windowLayer: 0,
                            windowCache: false,
                            windowFullscreen: false,
                            windowCloseOnBack: false,
                            windowAddress: string.Empty));
                    }
                }
            }

            return builder.ToImmutable();
        }

        private static void EmitManifest(SourceProductionContext spc, string assemblyName, ImmutableArray<CandidateEntry> items)
        {
            var safeNs = "HCGF.Generated.Manifests._" + SanitizeIdentifier(assemblyName);

            // Deduplicate partial-class declarations & duplicate IDs so Stage A never emits CS0152
            var modules = DeduplicateByKey(
                items.Where(i => i.Kind == CandidateKind.Module).OrderBy(i => i.Order).ThenBy(i => i.Id, StringComparer.Ordinal),
                i => i.Id);
            var providers = DeduplicateByKey(
                items.Where(i => i.Kind == CandidateKind.Provider).OrderBy(i => i.Order).ThenBy(i => i.Id, StringComparer.Ordinal),
                i => i.Id);
            var windows = DeduplicateByKey(
                items.Where(i => i.Kind == CandidateKind.Window).OrderBy(i => i.TypeName, StringComparer.Ordinal),
                i => i.TypeName);
            var features = DeduplicateByKey(
                items.Where(i => i.Kind == CandidateKind.Feature).OrderBy(i => i.TypeName, StringComparer.Ordinal),
                i => i.TypeName);
            var saveModels = DeduplicateByKey(
                items.Where(i => i.Kind == CandidateKind.SaveModel).OrderBy(i => i.TypeName, StringComparer.Ordinal),
                i => i.TypeName);
            var autoWiredWindows = windows.Where(w => !string.IsNullOrEmpty(w.ContractType)).ToArray();

            var sb = new StringBuilder(2048);
            sb.AppendLine("// <auto-generated />");
            sb.AppendLine("using System;");
            sb.AppendLine("using HCGF.Contracts.Modules;");
            sb.AppendLine();
            sb.AppendLine($"[assembly: HcgfGeneratedManifest(typeof(global::{safeNs}.__HcgfAssemblyManifest))]");
            sb.AppendLine();
            sb.AppendLine($"namespace {safeNs}");
            sb.AppendLine("{");

            foreach (var m in modules)
            {
                var reqExpr = FormatTypeArray(m.RequiredCapabilities);
                var provExpr = FormatTypeArray(m.ProvidedCapabilities);
                sb.AppendLine($"    [HcgfModuleDescriptor(\"{Escape(m.Id)}\", {m.Order}, (HcgfPlatforms){m.Platforms}, {reqExpr}, {provExpr})]");
            }

            foreach (var p in providers)
            {
                var reqExpr = FormatTypeArray(p.RequiredCapabilities);
                sb.AppendLine($"    [HcgfProviderDescriptor(typeof({p.ContractType}), \"{Escape(p.Id)}\", (ProviderKind){p.ProviderKind}, (HcgfPlatforms){p.Platforms}, {p.Order}, {reqExpr})]");
            }

            sb.AppendLine("    public sealed class __HcgfAssemblyManifest : IHcgfAssemblyManifest");
            sb.AppendLine("    {");
            sb.AppendLine($"        public string AssemblyName => \"{Escape(assemblyName)}\";");
            sb.AppendLine();

            // Direct per-entry static installers: Stage B calls ONLY selected/active ones so IL2CPP strips all unselected types!
            foreach (var m in modules)
            {
                var methodName = "InstallModule_" + SanitizeIdentifier(m.Id);
                sb.AppendLine($"        public static void {methodName}(IServiceRegistrar registrar, IModuleInstallContext context)");
                sb.AppendLine("        {");
                sb.AppendLine($"            if ((context.ActivePlatform & (HcgfPlatforms){m.Platforms}) != 0)");
                sb.AppendLine($"                new {m.TypeName}().Install(registrar, context);");
                sb.AppendLine("        }");
            }

            foreach (var p in providers)
            {
                var methodName = "InstallProvider_" + SanitizeIdentifier(p.Id);
                sb.AppendLine($"        public static void {methodName}(IServiceRegistrar registrar, IModuleInstallContext context)");
                sb.AppendLine("        {");
                sb.AppendLine($"            new {p.TypeName}().Install(registrar, context);");
                sb.AppendLine("        }");
            }

            sb.AppendLine();
            sb.AppendLine("        public void RegisterModules(IServiceRegistrar registrar, IModuleInstallContext context)");
            sb.AppendLine("        {");
            foreach (var m in modules)
                sb.AppendLine($"            InstallModule_{SanitizeIdentifier(m.Id)}(registrar, context);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public bool TryInstallModule(string moduleId, IServiceRegistrar registrar, IModuleInstallContext context)");
            sb.AppendLine("        {");
            sb.AppendLine("            switch (moduleId)");
            sb.AppendLine("            {");
            foreach (var m in modules)
            {
                sb.AppendLine($"                case \"{Escape(m.Id)}\":");
                sb.AppendLine($"                    InstallModule_{SanitizeIdentifier(m.Id)}(registrar, context);");
                sb.AppendLine("                    return true;");
            }
            sb.AppendLine("                default:");
            sb.AppendLine("                    return false;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public bool TryInstallProvider(string providerId, IServiceRegistrar registrar, IModuleInstallContext context)");
            sb.AppendLine("        {");
            sb.AppendLine("            switch (providerId)");
            sb.AppendLine("            {");
            foreach (var p in providers)
            {
                sb.AppendLine($"                case \"{Escape(p.Id)}\":");
                sb.AppendLine($"                    InstallProvider_{SanitizeIdentifier(p.Id)}(registrar, context);");
                sb.AppendLine("                    return true;");
            }
            sb.AppendLine("                default:");
            sb.AppendLine("                    return false;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");

            sb.AppendLine();
            sb.AppendLine("        public static readonly RegisteredWindowDescriptor[] Windows = new RegisteredWindowDescriptor[]");
            sb.AppendLine("        {");
            foreach (var w in windows)
            {
                sb.AppendLine($"            new RegisteredWindowDescriptor(typeof({w.TypeName}), (UILayer){w.WindowLayer}, {(w.WindowCache ? "true" : "false")}, {(w.WindowFullscreen ? "true" : "false")}, {(w.WindowCloseOnBack ? "true" : "false")}, \"{Escape(w.WindowAddress)}\"),");
            }
            sb.AppendLine("        };");

            if (saveModels.Length > 0 || features.Length > 0 || autoWiredWindows.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("        public static void RegisterAutoWired(IServiceRegistrar registrar)");
                sb.AppendLine("        {");
                foreach (var s in saveModels)
                {
                    sb.AppendLine($"            registrar.RegisterFactory<{s.TypeName}>(_ => new {s.TypeName}(), true);");
                    sb.AppendLine($"            registrar.RegisterFactory<global::HCGF.Contracts.Save.ISaveableModel>(r => r.Resolve<{s.TypeName}>(), true);");
                }
                foreach (var f in features)
                {
                    var isSingleton = f.Order == 0 ? "true" : "false";
                    sb.AppendLine($"            registrar.RegisterFactory<{f.TypeName}>(r => {f.RequiredCapabilities}, {isSingleton});");
                    if (!string.IsNullOrEmpty(f.ContractType))
                        sb.AppendLine($"            registrar.RegisterFactory<{f.ContractType}>(r => r.Resolve<{f.TypeName}>(), {isSingleton});");
                }
                foreach (var w in autoWiredWindows)
                {
                    sb.AppendLine($"            registrar.RegisterFactory<{w.TypeName}>(r => {w.ContractType}, false);");
                    sb.AppendLine($"            registrar.RegisterFactory<global::HCGF.Contracts.UI.WindowFactoryRegistration>(r => new global::HCGF.Contracts.UI.WindowFactoryRegistration(typeof({w.TypeName}), () => r.Resolve<{w.TypeName}>()), true);");
                }
                sb.AppendLine("        }");
            }

            sb.AppendLine("    }");
            sb.AppendLine("}");

            spc.AddSource("__HcgfAssemblyManifest.g.cs", sb.ToString());
        }

        private static CandidateEntry[] DeduplicateByKey(IEnumerable<CandidateEntry> seq, Func<CandidateEntry, string> keySel)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<CandidateEntry>();
            foreach (var item in seq)
                if (seen.Add(keySel(item))) list.Add(item);
            return list.ToArray();
        }

        private static string FormatTypeArray(string pipeSeparated)
        {
            if (string.IsNullOrEmpty(pipeSeparated))
                return "new Type[0]";
            return "new Type[] { " + string.Join(", ", pipeSeparated.Split('|').Select(t => $"typeof({t})")) + " }";
        }

        private static string GetNamedString(AttributeData attr, string name)
        {
            foreach (var kv in attr.NamedArguments)
                if (kv.Key == name && kv.Value.Value is string s) return s;
            return null;
        }

        private static int GetNamedInt(AttributeData attr, string name, int fallback)
        {
            foreach (var kv in attr.NamedArguments)
                if (kv.Key == name && kv.Value.Value != null) return Convert.ToInt32(kv.Value.Value);
            return fallback;
        }

        private static bool GetNamedBool(AttributeData attr, string name, bool fallback)
        {
            foreach (var kv in attr.NamedArguments)
                if (kv.Key == name && kv.Value.Value is bool b) return b;
            return fallback;
        }

        private static string GetNamedType(AttributeData attr, string name)
        {
            foreach (var kv in attr.NamedArguments)
                if (kv.Key == name && kv.Value.Value is INamedTypeSymbol ts)
                    return ts.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return null;
        }

        internal static string SanitizeIdentifier(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (var c in name)
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            if (sb.Length == 0 || char.IsDigit(sb[0]))
                sb.Insert(0, '_');
            return sb.ToString();
        }

        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static string BuildDefaultWindowAddress(string presenterName)
        {
            var baseName = presenterName ?? string.Empty;
            if (baseName.EndsWith("Presenter", StringComparison.Ordinal) && baseName.Length > "Presenter".Length)
                baseName = baseName.Substring(0, baseName.Length - "Presenter".Length);
            return "ui/" + baseName.ToLowerInvariant();
        }

        private static bool ImplementsInterface(INamedTypeSymbol symbol, string fullInterfaceName)
        {
            foreach (var iface in symbol.AllInterfaces)
                if (iface.ToDisplayString() == fullInterfaceName)
                    return true;
            return false;
        }

        private static string BuildFactoryBody(INamedTypeSymbol symbol, string fullTypeName)
        {
            var ctors = symbol.InstanceConstructors
                .Where(c =>
                    !c.IsImplicitlyDeclared &&
                    c.DeclaredAccessibility != Accessibility.Private &&
                    c.DeclaredAccessibility != Accessibility.Protected &&
                    c.Parameters.All(p => p.RefKind == RefKind.None))
                .OrderByDescending(c => c.DeclaredAccessibility == Accessibility.Public ? 1 : 0)
                .ThenByDescending(c => c.Parameters.Length)
                .ToList();

            var ctor = ctors.FirstOrDefault();
            if (ctor == null)
            {
                var implicitDefault = symbol.InstanceConstructors.FirstOrDefault(c =>
                    c.Parameters.Length == 0 &&
                    c.DeclaredAccessibility != Accessibility.Private &&
                    c.DeclaredAccessibility != Accessibility.Protected);
                return implicitDefault != null ? $"new {fullTypeName}()" : string.Empty;
            }

            if (ctor.Parameters.Length == 0)
                return $"new {fullTypeName}()";

            var args = new List<string>(ctor.Parameters.Length);
            for (var i = 0; i < ctor.Parameters.Length; i++)
            {
                var p = ctor.Parameters[i];
                var pType = p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (p.HasExplicitDefaultValue)
                {
                    var defExpr = FormatDefaultLiteral(p.ExplicitDefaultValue, pType);
                    args.Add($"(r.TryResolve<{pType}>(out var __p{i}) ? __p{i} : {defExpr})");
                }
                else
                {
                    args.Add($"r.Resolve<{pType}>()");
                }
            }
            return $"new {fullTypeName}({string.Join(", ", args)})";
        }

        private static string FormatDefaultLiteral(object value, string fullTypeName)
        {
            if (value == null) return $"default({fullTypeName})";
            if (value is bool b) return b ? "true" : "false";
            if (value is string s) return $"\"{Escape(s)}\"";
            if (value is char ch) return $"'\\u{((int)ch):X4}'";
            if (value is float f) return f.ToString(System.Globalization.CultureInfo.InvariantCulture) + "f";
            if (value is double d) return d.ToString(System.Globalization.CultureInfo.InvariantCulture) + "d";
            if (value is long l) return l.ToString(System.Globalization.CultureInfo.InvariantCulture) + "L";
            if (value is ulong ul) return ul.ToString(System.Globalization.CultureInfo.InvariantCulture) + "UL";
            if (value is uint u) return u.ToString(System.Globalization.CultureInfo.InvariantCulture) + "U";
            if (value is IFormattable fmt) return $"({fullTypeName}){fmt.ToString(null, System.Globalization.CultureInfo.InvariantCulture)}";
            return $"default({fullTypeName})";
        }

        private enum CandidateKind : byte { Module = 0, Provider = 1, Window = 2, Feature = 3, SaveModel = 4 }

        private readonly struct CandidateEntry : IEquatable<CandidateEntry>
        {
            public readonly CandidateKind Kind;
            public readonly string TypeName;
            public readonly string Id;
            public readonly int Order;
            public readonly int Platforms;
            public readonly string ContractType;
            public readonly int ProviderKind;
            public readonly string RequiredCapabilities;
            public readonly string ProvidedCapabilities;
            public readonly int WindowLayer;
            public readonly bool WindowCache;
            public readonly bool WindowFullscreen;
            public readonly bool WindowCloseOnBack;
            public readonly string WindowAddress;

            public CandidateEntry(CandidateKind kind, string typeName, string id, int order, int platforms,
                string contractType, int providerKind, string requiredCapabilities, string providedCapabilities,
                int windowLayer, bool windowCache, bool windowFullscreen, bool windowCloseOnBack, string windowAddress)
            {
                Kind = kind;
                TypeName = typeName;
                Id = id;
                Order = order;
                Platforms = platforms;
                ContractType = contractType;
                ProviderKind = providerKind;
                RequiredCapabilities = requiredCapabilities;
                ProvidedCapabilities = providedCapabilities;
                WindowLayer = windowLayer;
                WindowCache = windowCache;
                WindowFullscreen = windowFullscreen;
                WindowCloseOnBack = windowCloseOnBack;
                WindowAddress = windowAddress;
            }

            public bool Equals(CandidateEntry other)
                => Kind == other.Kind && TypeName == other.TypeName && Id == other.Id && Order == other.Order
                   && Platforms == other.Platforms && ContractType == other.ContractType && ProviderKind == other.ProviderKind
                   && RequiredCapabilities == other.RequiredCapabilities && ProvidedCapabilities == other.ProvidedCapabilities
                   && WindowLayer == other.WindowLayer && WindowCache == other.WindowCache
                   && WindowFullscreen == other.WindowFullscreen && WindowCloseOnBack == other.WindowCloseOnBack
                   && WindowAddress == other.WindowAddress;

            public override bool Equals(object obj) => obj is CandidateEntry other && Equals(other);

            public override int GetHashCode()
                => unchecked(((int)Kind * 397) ^ (TypeName?.GetHashCode() ?? 0) ^ (Id?.GetHashCode() ?? 0) ^ Order ^ Platforms);
        }
    }
}
