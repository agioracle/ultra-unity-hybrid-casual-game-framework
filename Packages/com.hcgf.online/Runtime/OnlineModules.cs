using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Online.CloudSave;

[assembly: HcgfModuleAssembly]
[assembly: HcgfProviderAssembly]

namespace HCGF.Online
{
    [HcgfModule(Id = "hcgf.online.cloud", DisplayName = "HCGF Cloud Save & Guest Migration", Order = 80, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Online)]
    [HcgfRequiresCapability(typeof(IPlayerSession))]
    [HcgfRequiresCapability(typeof(ICloudSaveTransport))]
    [HcgfProvidesCapability(typeof(ICloud))]
    [HcgfProvidesCapability(typeof(ICloudSaveService))]
    [HcgfProvidesCapability(typeof(IGuestAccountMigrationService))]
    internal sealed class CloudSaveModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<CloudSaveSyncService>(r =>
            {
                var transport = r.Resolve<ICloudSaveTransport>();
                var session = r.Resolve<IPlayerSession>();
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new CloudSaveSyncService(transport, session, faults);
            });
            registrar.RegisterFactory<ICloudSaveService>(r => r.Resolve<CloudSaveSyncService>());

            registrar.RegisterFactory<GuestAccountMigrationService>(r =>
            {
                var transport = r.Resolve<ICloudSaveTransport>();
                var session = r.Resolve<IPlayerSession>();
                r.TryResolve<ISaveBucketStore>(out var localStore);
                r.TryResolve<ISaveService>(out var save);
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new GuestAccountMigrationService(transport, session, localStore, save, faults);
            });
            registrar.RegisterFactory<IGuestAccountMigrationService>(r => r.Resolve<GuestAccountMigrationService>());
            registrar.RegisterFactory<ICloud>(r => new CloudFacade(
                r.Resolve<ICloudSaveService>(),
                r.Resolve<IGuestAccountMigrationService>()));
        }
    }
}
