using System;
using System.Threading;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Privacy;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Runtime.Tests
{
    internal static partial class Program
    {
        private static void Session_DisposalStopsNotification()
        {
            using var session = new PlayerSessionService();
            bool notified = false, stopped = false;
            session.SessionChanged += _ => session.Dispose();
            session.SessionChanged += _ => notified = true;
            try { session.SignIn(new PlatformScope("com.studio.ultra", "app", PlayerId.Parse("a")), true); }
            catch (ObjectDisposedException) { stopped = true; }
            Assert(stopped && !notified && !session.Current.IsReady, "disposal propagated a stale owner");
        }

        private static void Boot_StepTimeoutBlocksDependent()
        {
            var duplicate = false;
            try
            {
                _ = new StagedBootPipeline(new IBootStep[]
                {
                    new TestDepStep("source", "First", BootStage.Stage1_Background, 0, Array.Empty<string>(), false, false, () => { }),
                    new TestDepStep(" source ", "Second", BootStage.Stage2_CommercialReady, 0, Array.Empty<string>(), false, false, () => { })
                });
            }
            catch (InvalidOperationException error) { duplicate = error.Message.Contains("Duplicate BootStep"); }
            Assert(duplicate, "duplicate IDs across stages must not share completion markers");
            int attempts = 0, ready = 0;
            var pipe = new StagedBootPipeline(new IBootStep[]
            {
                new TestDepStep("source", "Source", BootStage.Stage1_Background, 0, Array.Empty<string>(), false, true, () =>
                {
                    if (++attempts == 1) throw new OperationCanceledException();
                }),
                new TestDepStep("ready", "Ready", BootStage.Stage2_CommercialReady, 0, new[] { " source " }, false, false, () => ready++)
            });
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            Assert(attempts == 1 && ready == 0 && !pipe.CommercialReadyReached && pipe.Outcomes.Count == 0, "timeout bypassed dependency");
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            Assert(attempts == 2 && ready == 1 && pipe.CommercialReadyReached && pipe.Outcomes.Count == 2, "retry did not converge");
        }

        private static void Boot_ResumeCancellationRetainsDependencies()
        {
            using var cancel = new CancellationTokenSource();
            int started = 0, ready = 0;
            var consent = new DeniedConsent();
            var pipe = new StagedBootPipeline(new IBootStep[]
            {
                new TestDepStep("ads", "Ads", BootStage.Stage1_Background, 0, Array.Empty<string>(), true, true, () =>
                {
                    if (++started > 1) return;
                    cancel.Cancel();
                    cancel.Token.ThrowIfCancellationRequested();
                }),
                new TestDepStep("ready", "Ready", BootStage.Stage2_CommercialReady, 0, new[] { "ads" }, false, false, () => ready++)
            }, consent);
            pipe.RunBackgroundAndCommercialStagesAsync().GetAwaiter().GetResult();
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            Assert(pipe.ResumeConsentGatedStepsAsync(new CancellationToken(true)).GetAwaiter().GetResult() == 0 && started == 0, "pre-cancel");
            Assert(pipe.ResumeConsentGatedStepsAsync(cancel.Token).GetAwaiter().GetResult() == 0 &&
                started == 1 && ready == 0 && pipe.Outcomes.Count == 2 && !pipe.CommercialReadyReached, "mid-step cancellation");
            pipe.RunStage2CommercialReadyAsync().GetAwaiter().GetResult();
            Assert(ready == 0 && !pipe.CommercialReadyReached, "dependent ran before retry");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 2 &&
                started == 2 && ready == 1 && pipe.CommercialReadyReached, "retry");
            Assert(pipe.ResumeConsentGatedStepsAsync().GetAwaiter().GetResult() == 0 && ready == 1, "duplicate");
        }
    }
}
