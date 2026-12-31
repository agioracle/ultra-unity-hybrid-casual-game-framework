using System;
using System.Collections.Generic;
using System.IO;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.Time;
using HCGF.Contracts.Debug;
using HCGF.Kernel.Time;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;
using HCGF.Runtime.Time;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace HCGF.Runtime.Providers
{
    [HCGF.Contracts.Modules.Preserve]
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

    [HCGF.Contracts.Modules.Preserve]
    public sealed class RuntimeNetworkStatusService : INetworkStatus
    {
        private readonly ISimulationFaultSource _faults;
        private NetworkReachabilityKind? _overrideReachability;
        private NetworkReachabilityKind _unityReachability = NetworkReachabilityKind.Unknown;
        private bool _lastObservedOnline = true;

        public event Action<bool> OnlineChanged;

        public RuntimeNetworkStatusService(ISimulationFaultSource faults = null)
        {
            _faults = faults;
            _unityReachability = ReadUnityReachability();
            _lastObservedOnline = ComputeIsOnline();
        }

        public NetworkReachabilityKind Reachability
        {
            get
            {
                if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                    return NetworkReachabilityKind.Offline;
                if (_overrideReachability.HasValue)
                    return _overrideReachability.Value;
                return ReadUnityReachability();
            }
        }

        public bool IsOnline => ComputeIsOnline();

        public void SetReachability(NetworkReachabilityKind? reachability)
        {
            _overrideReachability = reachability;
            NotifyIfChanged();
        }

        public void Poll()
        {
            _unityReachability = ReadUnityReachability();
            NotifyIfChanged();
        }

        private bool ComputeIsOnline()
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return false;
            var r = _overrideReachability ?? ReadUnityReachability();
            return r != NetworkReachabilityKind.Offline;
        }

        private void NotifyIfChanged()
        {
            var current = ComputeIsOnline();
            if (current == _lastObservedOnline) return;
            _lastObservedOnline = current;
            var handler = OnlineChanged;
            if (handler == null) return;
            foreach (var d in handler.GetInvocationList())
            {
                try { ((Action<bool>)d)(current); }
                catch { /* isolate observer exceptions */ }
            }
        }

        private NetworkReachabilityKind ReadUnityReachability()
        {
#if UNITY_5_3_OR_NEWER
            switch (UnityEngine.Application.internetReachability)
            {
                case UnityEngine.NetworkReachability.NotReachable:
                    return NetworkReachabilityKind.Offline;
                case UnityEngine.NetworkReachability.ReachableViaCarrierDataNetwork:
                    return NetworkReachabilityKind.Cellular;
                case UnityEngine.NetworkReachability.ReachableViaLocalAreaNetwork:
                    return NetworkReachabilityKind.Wifi;
                default:
                    return NetworkReachabilityKind.Unknown;
            }
#else
            return _unityReachability;
#endif
        }
    }

    [HcgfProvider(Contract = typeof(IAssets), Id = "hcgf.assets.local", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class LocalAssetProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<LocalAssetService>(resolver =>
            {
                var svc = new LocalAssetService();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Func<IReadOnlyList<string>> query = () =>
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
                HcgfLiveDiagnosticsBridge.QueryAssetLeases = query;
                if (resolver.TryResolve<LifecycleScopeRegistry>(out var scopes))
                    scopes.ApplicationScope.Track(new DiagnosticsHookDetach(() =>
                    {
                        if (ReferenceEquals(HcgfLiveDiagnosticsBridge.QueryAssetLeases, query))
                            HcgfLiveDiagnosticsBridge.QueryAssetLeases = null;
                    }));
#endif
                return svc;
            });
            registrar.RegisterFactory<IAssets>(r => r.Resolve<LocalAssetService>());
            registrar.RegisterFactory<IMemoryPressureResponder>(r => r.Resolve<LocalAssetService>());
        }
    }

    [HcgfProvider(Contract = typeof(IScenes), Id = "hcgf.scenes.local", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class LocalSceneProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<LocalSceneService>(r =>
            {
                r.TryResolve<LifecycleScopeRegistry>(out var scopes);
                return new LocalSceneService(scopes);
            });
            registrar.RegisterFactory<IScenes>(r => r.Resolve<LocalSceneService>());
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
    [HcgfModuleSave(ConsentPrefsModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveBucketStore))]
    [HcgfProvidesCapability(typeof(IClock))]
    [HcgfProvidesCapability(typeof(IEventBus))]
    [HcgfProvidesCapability(typeof(IPlayerSession))]
    [HcgfProvidesCapability(typeof(ISaveService))]
    [HcgfProvidesCapability(typeof(ICoalescedSaveService))]
    [HcgfProvidesCapability(typeof(IGameSave))]
    [HcgfProvidesCapability(typeof(ILocalClaimLedger))]
    [HcgfProvidesCapability(typeof(IPrivacy))]
    [HcgfProvidesCapability(typeof(IMemoryPressureService))]
    [HcgfProvidesCapability(typeof(IOperationTracer))]
    [HcgfProvidesCapability(typeof(IModuleReadinessRegistry))]
    [HcgfProvidesCapability(typeof(ITrustedClock))]
    [HcgfProvidesCapability(typeof(ITimer))]
    [HcgfProvidesCapability(typeof(IShutdownCoordinator))]
    [HcgfProvidesCapability(typeof(LifecycleScopeRegistry))]
    [HcgfProvidesCapability(typeof(INetworkStatus))]
    internal sealed class CoreRuntimeModule : IHcgfModuleInstaller
    {
        // A decision without a grant epoch cannot authorize SDKs. Reset only
        // this record, leaving the rest of the device preference bucket intact.
        private sealed class ResetUnversionedConsent : ISaveMigrator
        {
            public string SaveKey => ConsentPrefsModel.Key;
            public int FromVersion => 1;
            public int ToVersion => 2;
            public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
            {
                var buffer = new SaveByteBufferWriter(16);
                new ConsentPrefsModel().Serialize(buffer);
                return buffer.ToArray();
            }
        }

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
            registrar.RegisterFactory<RuntimeNetworkStatusService>(resolver =>
            {
                resolver.TryResolve<ISimulationFaultSource>(out var faults);
                return new RuntimeNetworkStatusService(faults);
            });
            registrar.RegisterFactory<INetworkStatus>(resolver => resolver.Resolve<RuntimeNetworkStatusService>());
            registrar.RegisterSingletonAsSelfAnd<StructEventBus, IEventBus>();
            registrar.RegisterSingletonAsSelfAnd<ShutdownCoordinator, IShutdownCoordinator>();
            registrar.RegisterFactory<TimerService>(_ => new TimerService());
            registrar.RegisterFactory<ITimer>(resolver => resolver.Resolve<TimerService>());
            registrar.RegisterFactory<PlayerSessionService>(resolver =>
            {
                resolver.TryResolve<LifecycleScopeRegistry>(out var scopes);
                return new PlayerSessionService(scopes);
            });
            registrar.RegisterFactory<IPlayerSession>(resolver => resolver.Resolve<PlayerSessionService>());
            registrar.RegisterSingletonAsSelfAnd<CapabilityReadinessService, IModuleReadinessRegistry>();
            registrar.RegisterSingletonAsSelfAnd<LocalClaimLedgerModel, ISaveableModel, ILocalClaimLedger>();
            registrar.RegisterSingletonAsSelfAnd<ConsentPrefsModel, ISaveableModel>();
            registrar.RegisterFactory<ISaveMigrator>(_ => new ResetUnversionedConsent());
            registrar.RegisterFactory<LocalConsentService>(resolver =>
            {
                var model = resolver.Resolve<ConsentPrefsModel>();
                resolver.TryResolve<ISaveService>(out var save);
                return new LocalConsentService(model, save);
            });
            registrar.RegisterFactory<IPrivacy>(resolver => resolver.Resolve<LocalConsentService>());

            registrar.RegisterFactory<IOperationTracer>(resolver =>
            {
                resolver.TryResolve<IClock>(out var clock);
                var tracer = new OperationTracer(clock);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Func<string, IReadOnlyList<string>> query = filter =>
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
                HcgfLiveDiagnosticsBridge.QueryOperationTraces = query;
                if (resolver.TryResolve<LifecycleScopeRegistry>(out var scopes))
                    scopes.ApplicationScope.Track(new DiagnosticsHookDetach(() =>
                    {
                        if (ReferenceEquals(HcgfLiveDiagnosticsBridge.QueryOperationTraces, query))
                            HcgfLiveDiagnosticsBridge.QueryOperationTraces = null;
                    }));
#endif
                return tracer;
            });

            registrar.RegisterFactory<IMemoryPressureService>(resolver =>
            {
                resolver.TryResolve<IEnumerable<IMemoryPressureResponder>>(out var responders);
                return new MemoryPressureService(responders);
            });

            registrar.RegisterFactory<ShardedSaveService>(resolver =>
            {
                var store = resolver.Resolve<ISaveBucketStore>();
                var session = resolver.Resolve<IPlayerSession>();
                resolver.TryResolve<IEnumerable<ISaveableModel>>(out var models);
                resolver.TryResolve<IEnumerable<ISaveMigrator>>(out var migrators);
                resolver.TryResolve<IEventBus>(out var bus);
                resolver.TryResolve<IOperationTracer>(out var tracer);
                resolver.TryResolve<ISimulationFaultSource>(out var faults);
                var svc = new ShardedSaveService(store, session, models, migrators, bus, tracer, faults);
                if (resolver.TryResolve<IShutdownCoordinator>(out var shutdown))
                    shutdown.Register(10, "hcgf.save.flush", svc.OnShutdownAsync);
                if (resolver.TryResolve<ITimer>(out var timer) && resolver.TryResolve<LifecycleScopeRegistry>(out var scopes))
                {
                    var flushHandle = timer.ScheduleRepeating(3.0f, () =>
                    {
                        if (svc.IsLoaded && svc.HasPendingFlush)
                            svc.FlushPending();
                    }, unscaled: true);
                    scopes.ApplicationScope.Track(new TimerHandleLease(timer, flushHandle));
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Func<IReadOnlyList<string>> saveQuery = svc.GetDiagnosticsSummary;
                HcgfLiveDiagnosticsBridge.QuerySaveBuckets = saveQuery;
                if (resolver.TryResolve<LifecycleScopeRegistry>(out var diagScopes))
                    diagScopes.ApplicationScope.Track(new DiagnosticsHookDetach(() =>
                    {
                        if (ReferenceEquals(HcgfLiveDiagnosticsBridge.QuerySaveBuckets, saveQuery))
                            HcgfLiveDiagnosticsBridge.QuerySaveBuckets = null;
                    }));
#endif
                return svc;
            });
            registrar.RegisterFactory<ISaveService>(resolver => resolver.Resolve<ShardedSaveService>());
            registrar.RegisterFactory<ICoalescedSaveService>(resolver => resolver.Resolve<ShardedSaveService>());

            registrar.RegisterFactory<IGameSave>(resolver =>
            {
                var save = resolver.Resolve<ISaveService>();
                resolver.TryResolve<IEnumerable<ISaveableModel>>(out var models);
                resolver.TryResolve<ILocalClaimLedger>(out var claims);
                resolver.TryResolve<ISaveEconomyParticipant>(out var economy);
                return new GameSaveService(save, models, claims, economy);
            });

            registrar.RegisterFactory<StagedBootPipeline>(resolver =>
            {
                resolver.TryResolve<IEnumerable<IBootStep>>(out var steps);
                resolver.TryResolve<IPrivacy>(out var consent);
                resolver.TryResolve<IEventBus>(out var bus);
                return new StagedBootPipeline(steps, consent, bus);
            });
        }
    }

    internal sealed class TimerHandleLease : IDisposable
    {
        private ITimer _timer;
        private TimerHandle _handle;

        public TimerHandleLease(ITimer timer, TimerHandle handle)
        {
            _timer = timer;
            _handle = handle;
        }

        public void Dispose()
        {
            if (_timer != null && _handle.IsValid)
                _timer.Cancel(_handle);
            _timer = null;
            _handle = default;
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal sealed class DiagnosticsHookDetach : IDisposable
    {
        private Action _detach;
        public DiagnosticsHookDetach(Action detach) => _detach = detach;
        public void Dispose()
        {
            var act = _detach;
            _detach = null;
            act?.Invoke();
        }
    }
#endif
}
