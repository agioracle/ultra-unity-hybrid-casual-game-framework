using System;
using System.Threading;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace HCGF.Runtime.Tests
{
    internal static partial class Program
    {
        private static void Boot_ConsentResumeEnablesCommercialModules()
        {
            const string ads = "hcgf.monetization.ads";
            const string store = "hcgf.monetization.iap";
            foreach (var resumeThroughCoordinator in new[] { true, false })
            {
                using var session = new PlayerSessionService();
                using var save = new ShardedSaveService(new InMemoryBucketStore(), session, null);
                var consent = new DeniedConsent();
                var runs = 0;
                var step = new TestDepStep("sdk", "sdk", BootStage.Stage2_CommercialReady, 0,
                    Array.Empty<string>(), true, false, () => runs++);
                var pipeline = new StagedBootPipeline(new[] { step }, consent);
                var readiness = new CapabilityReadinessService();
                readiness.SetProductPolicyPredicate(store, () => false);
                var boot = new HcgfBootCoordinator(session, save, pipeline, readiness, consent);
                boot.RunAsync(new HcgfBootMetadata
                {
                    RegisteredModuleIds = new[] { ads, store },
                    ProvidedCapabilities = new[] { (typeof(IAds), ads) }
                }, null, null).GetAwaiter().GetResult();
                Assert(!boot.CommercialReadyReached && runs == 0 && !readiness.IsModuleOperational(ads),
                    "Denied consent must keep the barrier closed");
                consent.ApplyDecision(ConsentState.GrantedPersonalized);
                boot.ResumeConsentGatedStepsAsync(new CancellationToken(true)).GetAwaiter().GetResult();
                Assert(!boot.CommercialReadyReached && runs == 0, "Cancelled resume enabled ads");
                var resumed = resumeThroughCoordinator
                    ? boot.ResumeConsentGatedStepsAsync() : pipeline.ResumeConsentGatedStepsAsync();
                Assert(resumed.GetAwaiter().GetResult() == 1 && boot.CommercialReadyReached &&
                    readiness.QueryCapability<IAds>().IsOperational, "Resume left ads registered but not enabled");
                Assert(readiness.GetModuleState(store) == ModuleLifecycleState.Ready, "Product policy bypassed");
                Assert(boot.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 0 && runs == 1,
                    "Repeated resume must be idempotent");
                consent.ApplyDecision(ConsentState.Denied);
                Assert(!readiness.QueryCapability<IAds>().IsOperational, "Revocation must close the runtime gate");
            }
        }
    }
}
