#if UNITY_5_3_OR_NEWER
using HCGF.Audio;
using HCGF.Commerce.Simulation;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Audio;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Debug;
using HCGF.Feedback;
using HCGF.Kernel.Time;
using HCGF.Runtime.Assets;
using HCGF.UI;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace HCGF.Samples.OrbitMergeFlagship
{
    /// <summary>
    /// Single VContainer Composition Root for OrbitMergeFlagship (Ch 20.1 / Ch 5.1).
    /// Composes the unified pure-C# OrbitMergeFlagshipSession + Unity uGUI presentation services cleanly.
    /// </summary>
    public sealed class OrbitMergeFlagshipLifetimeScope : LifetimeScope
    {
        [SerializeField] private OrbitMergeFlagshipRunner _runner;

        protected override void Configure(IContainerBuilder builder)
        {
            var faults = new RuntimeSimulationFaultSource();
            var audioPrefs = new AudioPrefsModel();
            var session = new OrbitMergeFlagshipSession(
                new DevSimAdMediationProvider(faults),
                new DevSimPurchaseChannel(faults),
                new DevSimBffPurchaseClient(faults),
                new DevSimCloudSaveTransport(faults),
                faults,
                new ISaveableModel[] { audioPrefs });

            var assets = new LocalAssetService();
            var uiService = new UIService(assets, session.Tracer);
            var audio = new AudioService(audioPrefs, session.Save, session.Clock, assets, session.EventBus);
            var toasts = new ToastService();
            var flyingRewards = new FlyingRewardService();

            builder.RegisterInstance(session);
            builder.RegisterInstance(session.Clock).AsSelf().As<IClock>();
            builder.RegisterInstance(session.EventBus).AsSelf().As<IEventBus>();
            builder.RegisterInstance(session.Save).AsSelf().As<ISaveService>();
            builder.RegisterInstance(session.Ads).AsSelf().As<IAdService>().As<ICommercialAdService>();
            builder.RegisterInstance(session.Purchases).AsSelf().As<IPurchaseService>();
            builder.RegisterInstance(session.Config).AsSelf().As<IConfigService>();
            builder.RegisterInstance(session.Localization).AsSelf().As<ILocalizationService>();
            builder.RegisterInstance(session.FaultSource).AsSelf().As<ISimulationFaultSource>();
            builder.RegisterInstance(assets).AsSelf().As<IAssetService>();
            builder.RegisterInstance(uiService).AsSelf().As<IUIService>();
            builder.RegisterInstance(toasts).AsSelf().As<IToastService>();
            builder.RegisterInstance(flyingRewards).AsSelf().As<IFlyingRewardService>();
            builder.RegisterInstance(audio).AsSelf().As<IAudioService>();

            var runner = _runner != null ? _runner : GetComponent<OrbitMergeFlagshipRunner>();
            if (runner != null) builder.RegisterComponent(runner);
        }
    }
}
#endif
