using System;
using System.Collections.Generic;
using System.IO;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Contracts.Debug;
using HCGF.Kernel.Time;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Runtime.Time;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace HCGF.Runtime.Providers
{
    public sealed class RuntimeSystemClock : IClock
    {
        public long UtcNowMilliseconds => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public long MonotonicMilliseconds
        {
            get
            {
#if UNITY_5_3_OR_NEWER
                return (long)(UnityEngine.Time.realtimeSinceStartupAsDouble * 1000.0);
#else
                return System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency;
#endif
            }
        }
    }

    [HcgfProvider(Contract = typeof(IAssetService), Id = "hcgf.assets.local", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class LocalAssetProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<LocalAssetService>(_ =>
            {
                var svc = new LocalAssetService();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HcgfLiveDiagnosticsBridge.QueryAssetLeases = () =>
                {
                    var active = svc.GetActiveLeaseDiagnostics();
                    var lines = new List<string>(active.Count);
                    for (var i = 0; i < active.Count; i++)
                    {
                        var a = active[i];
                        lines.Add($"{a.Address} | refs={a.RefCount} | owners=[{string.Join(", ", a.Owners)}]");
                    }
                    return lines;
                };
#endif
                return svc;
            });
            registrar.RegisterFactory<IAssetService>(r => r.Resolve<LocalAssetService>());
            registrar.RegisterFactory<IMemoryPressureResponder>(r => r.Resolve<LocalAssetService>());
        }
    }

    [HcgfProvider(Contract = typeof(ISceneService), Id = "hcgf.scenes.local", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class LocalSceneProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<LocalSceneService>(r =>
            {
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                return new LocalSceneService(scopes);
            });
            registrar.RegisterFactory<ISceneService>(r => r.Resolve<LocalSceneService>());
        }
    }

    [HcgfProvider(Contract = typeof(ISaveBucketStore), Id = "hcgf.save.file", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild | HcgfPlatforms.NativeApp)]
    internal sealed class NativeFileSaveProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
#if UNITY_5_3_OR_NEWER
            var root = Path.Combine(UnityEngine.Application.persistentDataPath, "hcgf_saves");
#else
            var root = Path.Combine(Path.GetTempPath(), "hcgf_ultra_saves");
#endif
            registrar.RegisterInstance<ISaveBucketStore>(new FileBucketStore(root));
        }
    }

    /// <summary>
    /// Minimal mandatory core runtime module. Uses explicit RegisterFactory wiring for ISaveService,
    /// StagedBootPipeline, and MemoryPressureService so VContainer 1.17 never trips on optional IEnumerable parameters.
    /// </summary>
    [HcgfModule(Id = "hcgf.runtime.core", DisplayName = "HCGF Core Runtime", Order = 10, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Core)]
    [HcgfModuleSave(LocalClaimLedgerModel.Key, 1)]
    [HcgfModuleSave(CommercialPendingGrantsModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveBucketStore))]
    [HcgfProvidesCapability(typeof(IClock))]
    [HcgfProvidesCapability(typeof(IEventBus))]
    [HcgfProvidesCapability(typeof(IPlayerSession))]
    [HcgfProvidesCapability(typeof(ISaveService))]
    [HcgfProvidesCapability(typeof(ILocalClaimLedger))]
    [HcgfProvidesCapability(typeof(IMemoryPressureService))]
    [HcgfProvidesCapability(typeof(IOperationTracer))]
    [HcgfProvidesCapability(typeof(IModuleReadinessRegistry))]
    [HcgfProvidesCapability(typeof(ITrustedClock))]
    [HcgfProvidesCapability(typeof(ITimerService))]
    [HcgfProvidesCapability(typeof(IShutdownCoordinator))]
    [HcgfProvidesCapability(typeof(LifecycleScopeRegistry))]
    internal sealed class CoreRuntimeModule : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingleton<RuntimeSystemClock, IClock>();
            registrar.RegisterFactory<ITrustedClock>(resolver =>
            {
                var baseClock = resolver.Resolve<IClock>();
                resolver.TryResolve<ISimulationFaultSource>(out var faults);
                return new TrustedClockService(baseClock, null, faults);
            });
            registrar.RegisterSingleton<LifecycleScopeRegistry>();
            registrar.RegisterSingletonAsSelfAnd<StructEventBus, IEventBus>();
            registrar.RegisterSingletonAsSelfAnd<ShutdownCoordinator, IShutdownCoordinator>();
            registrar.RegisterFactory<TimerService>(_ => new TimerService());
            registrar.RegisterFactory<ITimerService>(resolver => resolver.Resolve<TimerService>());
            registrar.RegisterFactory<PlayerSessionService>(resolver =>
            {
                resolver.TryResolve<LifecycleScopeRegistry>(out var scopes);
                return new PlayerSessionService(scopes);
            });
            registrar.RegisterFactory<IPlayerSession>(resolver => resolver.Resolve<PlayerSessionService>());
            registrar.RegisterSingletonAsSelfAnd<CapabilityReadinessService, IModuleReadinessRegistry>();
            registrar.RegisterSingletonAsSelfAnd<LocalClaimLedgerModel, ISaveableModel, ILocalClaimLedger>();
            registrar.RegisterSingletonAsSelfAnd<CommercialPendingGrantsModel, ISaveableModel>();

            registrar.RegisterFactory<IOperationTracer>(resolver =>
            {
                resolver.TryResolve<IClock>(out var clock);
                var tracer = new OperationTracer(clock);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HcgfLiveDiagnosticsBridge.QueryOperationTraces = filter =>
                {
                    var entries = !string.IsNullOrWhiteSpace(filter) && HCGF.Kernel.Identity.OperationId.TryParse(filter, out var opId)
                        ? tracer.GetEntries(opId)
                        : tracer.GetRecent(64);
                    var lines = new List<string>(entries.Count);
                    for (var i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        lines.Add($"[{e.TimestampUtcMs}] {e.OperationId} | {e.Stage} | {e.Detail}");
                    }
                    return lines;
                };
#endif
                return tracer;
            });

            registrar.RegisterFactory<IMemoryPressureService>(resolver =>
            {
                resolver.TryResolve<IEnumerable<IMemoryPressureResponder>>(out var responders);
                return new MemoryPressureService(responders);
            });

            registrar.RegisterFactory<ISaveService>(resolver =>
            {
                var store = resolver.Resolve<ISaveBucketStore>();
                var session = resolver.Resolve<IPlayerSession>();
                resolver.TryResolve<IEnumerable<ISaveableModel>>(out var models);
                resolver.TryResolve<IEnumerable<ISaveMigrator>>(out var migrators);
                resolver.TryResolve<IEventBus>(out var bus);
                resolver.TryResolve<IOperationTracer>(out var tracer);
                resolver.TryResolve<ISimulationFaultSource>(out var faults);
                return new ShardedSaveService(store, session, models, migrators, bus, tracer, faults);
            });

            registrar.RegisterFactory<TwoPhaseCommercialReconciler>(resolver =>
            {
                var save = resolver.Resolve<ISaveService>();
                var pending = resolver.Resolve<CommercialPendingGrantsModel>();
                var claims = resolver.Resolve<ILocalClaimLedger>();
                resolver.TryResolve<IRewardFulfillmentPort>(out var localFulfill);
                resolver.TryResolve<IRemoteRewardFulfillmentPort>(out var remoteFulfill);
                return new TwoPhaseCommercialReconciler(save, pending, claims, localFulfill, remoteFulfill);
            });

            registrar.RegisterFactory<StagedBootPipeline>(resolver =>
            {
                resolver.TryResolve<IEnumerable<IBootStep>>(out var steps);
                resolver.TryResolve<IConsentService>(out var consent);
                resolver.TryResolve<IEventBus>(out var bus);
                return new StagedBootPipeline(steps, consent, bus);
            });
        }
    }
}
