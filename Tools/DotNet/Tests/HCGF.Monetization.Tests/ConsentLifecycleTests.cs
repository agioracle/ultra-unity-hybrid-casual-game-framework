using System;
using System.Collections.Generic;
using System.Text;
using HCGF.Analytics;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Privacy;
using HCGF.Runtime.Save;

namespace HCGF.Monetization.Tests
{
    internal static partial class Program
    {
        private static void Analytics_NestedRegrantInvalidatesQueue()
        {
            var store = new InMemoryBucketStore();
            var prefs = new ConsentPrefsModel();
            var bus = new StructEventBus();
            using var owner = SignIn("nested_analytics");
            var save = new ShardedSaveService(store, owner, new ISaveableModel[] { prefs }, bus: bus);
            save.LoadForCurrentSession();
            var consent = new LocalConsentService(prefs, save);
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            var original = consent.GrantEpoch;
            var messages = new List<AnalyticsEvent>();
            int notified = 0;
            consent.ConsentChanged += () => notified++;
            using var pipe = new AnalyticsPipelineService(new[] { new RecordingSink(messages) }, consent, optionalPersistStore: store);
            pipe.IsOnline = false;
            Assert(pipe.Track("old") && pipe.BufferedCount == 1, "queue not populated");
            bool once = true;
            using var hook = bus.Subscribe<SaveBucketCommittedEvent>(_ =>
            {
                if (!once) return;
                once = false;
                consent.ApplyDecision(ConsentState.GrantedPersonalized);
            });
            consent.ApplyDecision(ConsentState.Denied);
            pipe.IsOnline = true;
            Assert(consent.GrantEpoch > original && consent.AllowsThirdPartySdks && notified == 1 &&
                pipe.BufferedCount == 0 && pipe.FlushBuffered() == 0 && messages.Count == 0, "old queue survived regrant");
            Assert(pipe.Track("fresh") && messages.Count == 1 && messages[0].Name == "fresh", "fresh event lost");
        }

        private static void Analytics_LateResolveAfterWithdrawal()
        {
            var store = new InMemoryBucketStore();
            using var owner = SignIn("cold");
            LocalConsentService Reload()
            {
                var prefs = new ConsentPrefsModel();
                var save = new ShardedSaveService(store, owner, new ISaveableModel[] { prefs });
                save.LoadForCurrentSession();
                return new LocalConsentService(prefs, save);
            }

            var received = new List<AnalyticsEvent>();
            AnalyticsPipelineService Open(LocalConsentService consent) =>
                new AnalyticsPipelineService(new[] { new RecordingSink(received) }, consent, optionalPersistStore: store);
            var current = Reload();
            current.ApplyDecision(ConsentState.GrantedNonPersonalized);
            using (var pipe = Open(current))
            {
                pipe.IsOnline = false;
                Assert(pipe.Track("old_event"), "initial event");
            }
            current = Reload();
            var previous = current.GrantEpoch;
            Assert(previous > 0 && current.AllowsThirdPartySdks, "consent did not survive restart");
            current.ApplyDecision(ConsentState.Denied);
            current.ApplyDecision(ConsentState.GrantedNonPersonalized);
            current = Reload();
            Assert(current.GrantEpoch > previous, "regrant must invalidate the previous queue");
            using (var pipe = Open(current))
            {
                Assert(pipe.FlushBuffered() == 0 && received.Count == 0, "old event crossed withdrawal");
                pipe.IsOnline = false;
                Assert(pipe.Track("fresh"), "new event rejected");
            }
            using var restored = Open(Reload());
            Assert(restored.FlushBuffered() == 1 && received.Count == 1 && received[0].Name == "fresh", "fresh event lost");
        }

        private static void Analytics_NoRecursiveRestore()
        {
            var messages = new List<AnalyticsEvent>();
            var store = new StartupStore { Ready = true, Data = Encoding.UTF8.GetBytes("run\n") };
            AnalyticsPipelineService pipe = null;
            bool entered = false;
            pipe = new AnalyticsPipelineService(new[] { new RecordingSink(messages) }, new FakeConsent { Allows = true },
                eventFilter: _ =>
                {
                    if (entered) return true;
                    entered = true;
                    Assert(!pipe.Track("nested") && pipe.FlushBuffered() == 0, "recursive load accepted");
                    return true;
                }, optionalPersistStore: store);
            using (pipe)
                Assert(pipe.FlushBuffered() == 1 && entered && messages.Count == 1 && pipe.BufferedCount == 0 &&
                    store.Reads == 1 && store.Data.Length == 0, "duplicate restore");

            store.Data = Encoding.UTF8.GetBytes("first\nsecond\n");
            bool interrupt = true;
            using var retry = new AnalyticsPipelineService(new[] { new RecordingSink(messages) }, new FakeConsent { Allows = true },
                eventFilter: name => name == "second" && interrupt ? throw new OperationCanceledException() : true, optionalPersistStore: store);
            try { retry.FlushBuffered(); }
            catch (OperationCanceledException) { interrupt = false; }
            Assert(!interrupt && retry.BufferedCount == 0 && retry.FlushBuffered() == 2 && messages.Count == 3 &&
                messages[1].Name == "first" && messages[2].Name == "second", "interrupted restore lost or duplicated events");
        }

        private static void Consent_NestedWithdrawal()
        {
            foreach (var outcome in new[] { BucketWriteOutcome.Failed, BucketWriteOutcome.CapacityExceeded,
                BucketWriteOutcome.Indeterminate, BucketWriteOutcome.Succeeded })
            {
                var store = new InMemoryBucketStore();
                var prefs = new ConsentPrefsModel();
                var bus = new StructEventBus();
                using var owner = SignIn("nested");
                var save = new ShardedSaveService(store, owner, new ISaveableModel[] { prefs }, bus: bus);
                save.LoadForCurrentSession();
                var consent = new LocalConsentService(prefs, save);
                var first = true;
                using var hook = bus.Subscribe<SaveBucketCommittedEvent>(_ =>
                {
                    if (!first) return;
                    first = false;
                    store.NextWriteOutcome = outcome;
                    consent.ApplyDecision(ConsentState.Denied);
                });
                consent.ApplyDecision(ConsentState.GrantedPersonalized);
                Assert(!first && consent.CurrentState == ConsentState.Denied &&
                    consent.HasUnsavedDecision == (outcome != BucketWriteOutcome.Succeeded), "nested withdrawal: " + outcome);
                store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                consent.ApplyDecision(ConsentState.Denied);
                Assert(!consent.HasUnsavedDecision && !save.RecoveryRequired && !consent.AllowsThirdPartySdks, "retry: " + outcome);
            }
        }

        private static void Consent_ObserverFailure()
        {
            var consent = new LocalConsentService(new ConsentPrefsModel());
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            int reported = 0, ran = 0;
            void Throw() => throw new InvalidOperationException();
            HcgfLog.SetSink((level, category, message, error) => { reported++; throw new Exception(); });
            try
            {
                consent.ConsentChanged += Throw;
                consent.ConsentChanged += () => ran++;
                consent.ConsentChanged += Throw;
                using var presentation = new AdPresentationCoordinator(new StickyBanner(), consent);
                using var banner = new BannerAdService(presentation);
                Assert(banner.TryShow("A"), "show");
                consent.ConsentChanged += Throw;
                consent.ApplyDecision(ConsentState.Denied);
                Assert(!banner.IsVisible && reported == 3 && ran == 1, "failed observer blocked cleanup");
            }
            finally { HcgfLog.SetSink(null); }
        }

        private sealed class StickyBanner : FakeAdProvider, IBannerAdProvider
        {
            public string Visible;
            public bool ShowBanner(string placement)
            {
                if (placement == "B") return false;
                Visible = placement;
                return true;
            }
            public void HideBanner() => Visible = null;
        }

        private static void Banner_RetireOldPlacement()
        {
            using var owner = SignIn("banner");
            var ledger = new EntitlementLedgerModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), owner, new ISaveableModel[] { ledger });
            save.LoadForCurrentSession();
            var rights = new EntitlementService(save, ledger);
            var provider = new StickyBanner();
            var consent = new LocalConsentService(new ConsentPrefsModel());
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            using var presentation = new AdPresentationCoordinator(provider, consent);
            using var banner = new BannerAdService(presentation, ledger);
            Assert(banner.TryShow("A") && !banner.TryShow("B") && provider.Visible == null && !banner.IsVisible, "missing B");
            Assert(banner.TryShow("A") && banner.TryShow("C") && provider.Visible == "C", "replace A");
            consent.ApplyDecision(ConsentState.Denied);
            Assert(provider.Visible == null, "withdrawal");
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            Assert(banner.TryShow("A") && rights.Grant("no_ads").Succeeded && provider.Visible == null, "no_ads");
            using var other = new BannerAdService(presentation);
            Assert(other.TryShow("A"), "show before teardown");
            other.Dispose();
            Assert(provider.Visible == null, "dispose");
        }
    }
}
