using Microsoft.CodeAnalysis;

namespace HCGF.Codegen
{
    internal static class DiagnosticDescriptors
    {
        public static readonly DiagnosticDescriptor NoUnityInPureAssembly = new DiagnosticDescriptor(
            id: "HCGF001",
            title: "Pure assembly must not reference UnityEngine",
            messageFormat: "Assembly '{0}' is pure C# and must not reference UnityEngine symbol '{1}'",
            category: "HCGF.Architecture",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NoVContainerInContractsOrKits = new DiagnosticDescriptor(
            id: "HCGF002",
            title: "Contracts and Kits must not reference VContainer",
            messageFormat: "Assembly '{0}' must use IServiceRegistrar and must not reference VContainer symbol '{1}'",
            category: "HCGF.Architecture",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor SimulationProviderInReleaseBuild = new DiagnosticDescriptor(
            id: "HCGF003",
            title: "Development simulation provider selected in Release build",
            messageFormat: "Capability '{0}' selected simulation provider '{1}' in a Release build; bind a Production provider before shipping",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor AmbiguousSingleProvider = new DiagnosticDescriptor(
            id: "HCGF004",
            title: "Multiple providers available for Single-cardinality capability",
            messageFormat: "Single capability '{0}' has multiple providers ({1}) for platform '{2}'; add [HcgfSelectProvider] in CompositionProfile to choose one",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor InvalidProviderSelection = new DiagnosticDescriptor(
            id: "HCGF005",
            title: "Selected provider not found or unsupported on active platform",
            messageFormat: "Selected provider '{0}' for capability '{1}' was not found or does not support platform '{2}'",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor MissingRequiredCapability = new DiagnosticDescriptor(
            id: "HCGF006",
            title: "Module requires an unregistered capability",
            messageFormat: "Module '{0}' requires capability '{1}', but no provider or module supplies it for platform '{2}'",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor CrossFeatureInternalAccess = new DiagnosticDescriptor(
            id: "HCGF007",
            title: "Cross-feature private/internal access is forbidden",
            messageFormat: "Feature '{0}' must not access non-contract type '{1}' belonging to sibling feature '{2}'; expose shared contracts in Game.Core",
            category: "HCGF.Architecture",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor PlatformDirectiveInBusinessCode = new DiagnosticDescriptor(
            id: "HCGF008",
            title: "Platform conditional compilation directive in business code",
            messageFormat: "Avoid platform preprocessor symbol '{0}' inside business assembly '{1}'; move platform differences into com.hcgf.adapter.* packages",
            category: "HCGF.Architecture",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor RuntimeReflectionForbidden = new DiagnosticDescriptor(
            id: "HCGF009",
            title: "Runtime reflection scanning or Activator instantiation is forbidden",
            messageFormat: "Runtime assembly '{0}' must not call '{1}'; use Stage A/B compile-time Roslyn codegen instead",
            category: "HCGF.Performance",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor WallClockInPureCoreForbidden = new DiagnosticDescriptor(
            id: "HCGF010",
            title: "Direct wall-clock access forbidden in Game.Core",
            messageFormat: "Pure assembly '{0}' must not access '{1}'; inject IClock for anti-rollback and deterministic replay",
            category: "HCGF.Determinism",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NonDeterministicRandomInPureCoreForbidden = new DiagnosticDescriptor(
            id: "HCGF011",
            title: "System.Random forbidden in Game.Core",
            messageFormat: "Pure assembly '{0}' must not use '{1}'; use HCGF.Kernel.Random.DeterministicRng for replayable randomness",
            category: "HCGF.Determinism",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor ModuleOrProviderRequiresParameterlessCtor = new DiagnosticDescriptor(
            id: "HCGF012",
            title: "HcgfModule/HcgfProvider must declare an accessible parameterless constructor",
            messageFormat: "Type '{0}' marked with [HcgfModule] or [HcgfProvider] must have a non-private parameterless constructor for zero-reflection static instantiation",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor CircularModuleDependency = new DiagnosticDescriptor(
            id: "HCGF013",
            title: "Circular capability dependency detected between modules",
            messageFormat: "Circular module capability dependency detected involving modules: {0}",
            category: "HCGF.Composition",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NoR3InPureOrHotPathAssembly = new DiagnosticDescriptor(
            id: "HCGF014",
            title: "R3 reactive library is restricted to UI and low-frequency presentation state",
            messageFormat: "Assembly '{0}' must not reference R3 symbol '{1}'; restrict R3 to UI/Passive MVP layers (Ch 20.3 / Ch 23 / Ch 26 #6)",
            category: "HCGF.Performance",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor InvalidSaveFieldDefinition = new DiagnosticDescriptor(
            id: "HCGF015",
            title: "Invalid [SaveField] definition in [HcgfSave] / [HcgfSaveStruct]",
            messageFormat: "Member '{0}' in '{1}' has an invalid [SaveField] definition: {2}",
            category: "HCGF.Save",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor SaveTypeMustBePartial = new DiagnosticDescriptor(
            id: "HCGF016",
            title: "[HcgfSave] / [HcgfSaveStruct] type must be declared partial",
            messageFormat: "Type '{0}' marked with [HcgfSave] or [HcgfSaveStruct] (and any containing type) must be declared partial",
            category: "HCGF.Save",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor DuplicateSaveKey = new DiagnosticDescriptor(
            id: "HCGF017",
            title: "Duplicate [HcgfSave] key in assembly",
            messageFormat: "SaveKey '{0}' is declared by multiple [HcgfSave] types ({1})",
            category: "HCGF.Save",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);
    }
}
