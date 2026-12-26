using HCGF.Contracts.Debug;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;

[assembly: HcgfProviderAssembly]

namespace HCGF.Monetization.Simulation
{
    [HcgfProvider(Contract = typeof(IAdMediationProvider), Id = "hcgf.monetization.ads.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimAdProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            // Allow development tools to exercise a private fault source without changing live ads.
            registrar.RegisterInstance<System.Func<ISimulationFaultSource, IAdMediationProvider>>(
                source => new DevSimAdMediationProvider(source));
            registrar.RegisterFactory<IAdMediationProvider>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimAdMediationProvider(faults);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseChannel), Id = "hcgf.monetization.iap.channel.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimPurchaseChannelProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterInstance<System.Func<ISimulationFaultSource, IPurchaseChannel>>(
                source => new DevSimPurchaseChannel(source));
            registrar.RegisterFactory<IPurchaseChannel>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimPurchaseChannel(faults);
            });
        }
    }

    [HcgfProvider(Contract = typeof(IPurchaseVerificationGateway), Id = "hcgf.monetization.iap.gateway.sim", Kind = ProviderKind.DevelopmentSimulation, Platforms = HcgfPlatforms.Editor | HcgfPlatforms.DevelopmentBuild)]
    internal sealed class DevSimPurchaseGatewayProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterInstance<System.Func<ISimulationFaultSource, IPurchaseVerificationGateway>>(
                source => new DevSimPurchaseVerificationGateway(source));
            registrar.RegisterFactory<IPurchaseVerificationGateway>(r =>
            {
                r.TryResolve<ISimulationFaultSource>(out var faults);
                return new DevSimPurchaseVerificationGateway(faults);
            });
        }
    }
}
