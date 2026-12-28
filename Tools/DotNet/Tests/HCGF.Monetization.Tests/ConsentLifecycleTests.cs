using System;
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
