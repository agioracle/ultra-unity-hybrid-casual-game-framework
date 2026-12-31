using System;

namespace HCGF.Contracts.Modules
{
    /// <summary>UnityLinker recognizes PreserveAttribute by name, including in engine-free assemblies.
    /// Apply to the default-constructible class or to the specific constructor used by DI.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Constructor, Inherited = false)]
    public sealed class PreserveAttribute : Attribute { }

    [Flags]
    public enum HcgfPlatforms
    {
        None = 0,
        Editor = 1 << 0,
        DevelopmentBuild = 1 << 1,
        Android = 1 << 2,
        Ios = 1 << 3,
        WeChatMiniGame = 1 << 4,
        DouyinMiniGame = 1 << 5,
        NativeApp = Android | Ios,
        MiniGame = WeChatMiniGame | DouyinMiniGame,
        All = Editor | DevelopmentBuild | Android | Ios | WeChatMiniGame | DouyinMiniGame
    }

    public enum ProviderKind : byte
    {
        Production = 0,
        DevelopmentSimulation = 1
    }

    public enum ProviderCardinality : byte
    {
        /// <summary>Exactly one active provider must win per build target; conflicts fail at compile time.</summary>
        Single = 0,

        /// <summary>Multiple providers may be active simultaneously and invoked via a fault-isolated composite.</summary>
        Multiple = 1
    }

    public enum ModuleCategory : byte
    {
        Core = 0,
        Runtime = 1,
        Monetization = 2,
        LiveOps = 3,
        Gameplay = 4,
        Platform = 5,
        Debug = 6,
        Economy = 7,
        Online = 8
    }

    public enum ModuleLifecycleState : byte
    {
        Available = 0,
        Installed = 1,
        Registered = 2,
        Ready = 3,
        Enabled = 4,
        Deactivated = 5
    }

    /// <summary>
    /// DI-agnostic registration facade bridged to VContainer inside HCGF.Runtime.
    /// Keeps contracts and kits free of concrete DI container dependencies.
    /// </summary>
    public interface IServiceRegistrar
    {
        void RegisterSingleton<TImpl>() where TImpl : class;
        void RegisterSingleton<TImpl, TContract>() where TImpl : class, TContract;
        void RegisterSingleton<TImpl, TContract1, TContract2>() where TImpl : class, TContract1, TContract2;
        void RegisterSingletonAsSelfAnd<TImpl, TContract>() where TImpl : class, TContract;
        void RegisterSingletonAsSelfAnd<TImpl, TContract1, TContract2>() where TImpl : class, TContract1, TContract2;
        void RegisterTransient<TImpl, TContract>() where TImpl : class, TContract;
        void RegisterInstance<TInstance>(TInstance instance) where TInstance : class;
        void RegisterFactory<TContract>(Func<IServiceResolver, TContract> factory, bool singleton = true);
    }

    /// <summary>
    /// Minimal resolution hook usable only inside factories wired at composition time. Never inject into features.
    /// </summary>
    public interface IServiceResolver
    {
        T Resolve<T>();
        bool TryResolve<T>(out T service);
    }

    public interface IModuleInstallContext
    {
        HcgfPlatforms ActivePlatform { get; }
        bool IsDevelopmentBuild { get; }
        TSettings GetSettingsOrDefault<TSettings>() where TSettings : class, new();
    }

    public interface IHcgfModuleInstaller
    {
        void Install(IServiceRegistrar registrar, IModuleInstallContext context);
    }

    public interface IHcgfProviderInstaller
    {
        void Install(IServiceRegistrar registrar, IModuleInstallContext context);
    }

    /// <summary>
    /// Implemented by per-assembly Roslyn generated manifests (Stage A) for zero-reflection wiring.
    /// Supports both bulk assembly registration and granular per-module topological registration.
    /// </summary>
    public interface IHcgfAssemblyManifest
    {
        string AssemblyName { get; }
        void RegisterModules(IServiceRegistrar registrar, IModuleInstallContext context);
        bool TryInstallModule(string moduleId, IServiceRegistrar registrar, IModuleInstallContext context);
        bool TryInstallProvider(string providerId, IServiceRegistrar registrar, IModuleInstallContext context);
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class HcgfModuleAssemblyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class HcgfProviderAssemblyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class HcgfBootstrapAssemblyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class HcgfGeneratedManifestAttribute : Attribute
    {
        public Type ManifestType { get; }
        public HcgfGeneratedManifestAttribute(Type manifestType) => ManifestType = manifestType;
    }

    /// <summary>Emitted onto Stage A __HcgfAssemblyManifest by Roslyn for O(1) Stage B discovery and topological sorting.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class HcgfModuleDescriptorAttribute : Attribute
    {
        public string Id { get; }
        public int Order { get; }
        public HcgfPlatforms Platforms { get; }
        public Type[] RequiredCapabilities { get; }
        public Type[] ProvidedCapabilities { get; }

        public HcgfModuleDescriptorAttribute(
            string id,
            int order,
            HcgfPlatforms platforms,
            Type[] requiredCapabilities,
            Type[] providedCapabilities = null)
        {
            Id = id;
            Order = order;
            Platforms = platforms;
            RequiredCapabilities = requiredCapabilities ?? Array.Empty<Type>();
            ProvidedCapabilities = providedCapabilities ?? Array.Empty<Type>();
        }
    }

    /// <summary>Emitted onto Stage A __HcgfAssemblyManifest by Roslyn for O(1) Stage B provider resolution.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class HcgfProviderDescriptorAttribute : Attribute
    {
        public Type Contract { get; }
        public string Id { get; }
        public ProviderKind Kind { get; }
        public HcgfPlatforms Platforms { get; }
        public int Order { get; }
        public Type[] RequiredCapabilities { get; }

        public HcgfProviderDescriptorAttribute(
            Type contract,
            string id,
            ProviderKind kind,
            HcgfPlatforms platforms,
            int order,
            Type[] requiredCapabilities = null)
        {
            Contract = contract;
            Id = id;
            Kind = kind;
            Platforms = platforms;
            Order = order;
            RequiredCapabilities = requiredCapabilities ?? Array.Empty<Type>();
        }
    }

    [AttributeUsage(AttributeTargets.Interface)]
    public sealed class HcgfCapabilityAttribute : Attribute
    {
        public ProviderCardinality Cardinality { get; }
        public HcgfCapabilityAttribute(ProviderCardinality cardinality = ProviderCardinality.Single)
            => Cardinality = cardinality;
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfModuleAttribute : Attribute
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public HcgfPlatforms Platforms { get; set; } = HcgfPlatforms.All;
        public int Order { get; set; } = 100;
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfModuleCategoryAttribute : Attribute
    {
        public ModuleCategory Category { get; }
        public HcgfModuleCategoryAttribute(ModuleCategory category) => Category = category;
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class HcgfModuleSaveAttribute : Attribute
    {
        public string SaveKey { get; }
        public int SchemaVersion { get; }

        public HcgfModuleSaveAttribute(string saveKey, int schemaVersion)
        {
            SaveKey = saveKey ?? string.Empty;
            SchemaVersion = schemaVersion;
        }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfProviderAttribute : Attribute
    {
        public Type Contract { get; set; }
        public string Id { get; set; }
        public ProviderKind Kind { get; set; } = ProviderKind.Production;
        public HcgfPlatforms Platforms { get; set; } = HcgfPlatforms.All;
        public int Order { get; set; } = 100;
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class HcgfRequiresCapabilityAttribute : Attribute
    {
        public Type CapabilityType { get; }
        public HcgfRequiresCapabilityAttribute(Type capabilityType) => CapabilityType = capabilityType;
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class HcgfProvidesCapabilityAttribute : Attribute
    {
        public Type CapabilityType { get; }
        public HcgfProvidesCapabilityAttribute(Type capabilityType) => CapabilityType = capabilityType;
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class HcgfOptionalCapabilityAttribute : Attribute
    {
        public Type CapabilityType { get; }
        public HcgfOptionalCapabilityAttribute(Type capabilityType) => CapabilityType = capabilityType;
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class HcgfSelectProviderAttribute : Attribute
    {
        public Type Contract { get; }
        public string ProviderId { get; }
        public int Priority { get; }

        public HcgfSelectProviderAttribute(Type contract, string providerId, int priority = 0)
        {
            Contract = contract;
            ProviderId = providerId;
            Priority = priority;
        }
    }

    /// <summary>
    /// Safely deactivates an installed module at compile time without uninstalling its package or deleting its save data.
    /// ShardedSaveService preserves the deactivated module's SaveKey payload verbatim until reactivated.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class HcgfDeactivateModuleAttribute : Attribute
    {
        public string ModuleId { get; }
        public string Reason { get; }

        public HcgfDeactivateModuleAttribute(string moduleId, string reason = null)
        {
            ModuleId = moduleId ?? string.Empty;
            Reason = reason ?? string.Empty;
        }
    }

    public readonly struct ModuleCapabilityStatus
    {
        public ModuleLifecycleState State { get; }
        /// <summary>Operational ONLY when both technically Ready AND Enabled by product policy (Ch 4.4).</summary>
        public bool IsOperational => State == ModuleLifecycleState.Enabled;
        public string ModuleId { get; }
        public string Reason { get; }

        public ModuleCapabilityStatus(ModuleLifecycleState state, string moduleId = null, string reason = null)
        {
            State = state;
            ModuleId = moduleId ?? string.Empty;
            Reason = reason ?? string.Empty;
        }
    }

    /// <summary>
    /// Unified runtime readiness query across the 5+1 module lifecycle states
    /// (Available / Installed / Registered / Ready / Enabled / Deactivated).
    /// Business code queries readiness by capability or module ID instead of scattered null checks.
    /// </summary>
    public interface IModuleReadinessRegistry
    {
        ModuleLifecycleState GetModuleState(string moduleId);
        bool IsModuleOperational(string moduleId);
        ModuleCapabilityStatus QueryCapability(Type capabilityContract);
        ModuleCapabilityStatus QueryCapability<TCapability>() where TCapability : class;
        System.Collections.Generic.IReadOnlyList<string> GetRegisteredModuleIds();
        System.Collections.Generic.IReadOnlyList<string> GetDeactivatedModuleIds();
    }

    public enum UILayer : byte
    {
        Background = 0,
        Hud = 1,
        Main = 2,
        Popup = 3,
        Overlay = 4,
        Toast = 5,
        Loading = 6,
        System = 7
    }

    public enum FeatureLifetime : byte
    {
        Singleton = 0,
        Transient = 1
    }

    /// <summary>
    /// Marks a business feature service/use-case for zero-reflection compile-time DI auto-registration.
    /// Eliminates manual edits to GameLifetimeScope when adding vertical-slice features.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfFeatureAttribute : Attribute
    {
        public Type As { get; set; }
        public FeatureLifetime Lifetime { get; set; } = FeatureLifetime.Singleton;
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class HcgfWindowAttribute : Attribute
    {
        public UILayer Layer { get; set; } = UILayer.Popup;
        public bool Cache { get; set; } = false;
        public bool Fullscreen { get; set; } = false;
        public bool CloseOnBack { get; set; } = true;
        public string Address { get; set; }
    }

    public readonly struct RegisteredWindowDescriptor
    {
        public Type PresenterType { get; }
        public UILayer Layer { get; }
        public bool Cache { get; }
        public bool Fullscreen { get; }
        public bool CloseOnBack { get; }
        public string Address { get; }

        public RegisteredWindowDescriptor(Type presenterType, UILayer layer, bool cache, bool fullscreen, bool closeOnBack, string address)
        {
            PresenterType = presenterType;
            Layer = layer;
            Cache = cache;
            Fullscreen = fullscreen;
            CloseOnBack = closeOnBack;
            Address = address ?? string.Empty;
        }
    }
}
