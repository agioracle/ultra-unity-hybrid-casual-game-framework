using System.Threading;
using HCGF.Runtime.Privacy;
using HCGF.Contracts.Privacy;
using HCGF.Kernel.Results;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.WeChat;
using HCGF.Kernel.Identity;
using TTSDK;
using WeChatWASM;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static LocalConsentService Granted()
        {
            var consent = new LocalConsentService(new ConsentPrefsModel());
            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            return consent;
        }

        private static void WithdrawalDuringAdLoad()
        {
            var consent = Granted();
            var wx = new WeChatSdkBridge(new WeChatAdapterConfig { RewardedAdUnitId = "r", InterstitialAdUnitId = "i" })
                .CreateAdProvider(consent);
            var tt = new DouyinSdkBridge(new DouyinAdapterConfig { RewardedAdUnitId = "r", InterstitialAdUnitId = "i" })
                .CreateAdProvider(consent);
            var id = OperationId.Parse("ad_revocation");
            var pending = tt.ShowInterstitialAsync("i");
            var interstitial = TT.Interstitial;
            consent.ApplyDecision(ConsentState.Denied);
            consent.ApplyDecision(ConsentState.GrantedPersonalized);
            interstitial.Loaded();
            interstitial.Close();
            Assert(interstitial.Shows == 0 && pending.GetAwaiter().GetResult().Reason == ErrorCode.ConsentRequired &&
                interstitial.Destroyed && !interstitial.Subscribed, "TT late load after withdrawal");

            var retry = wx.ShowRewardedAsync("r", id);
            var video = WX.Rewarded;
            video.ShowFailed(null);
            consent.ApplyDecision(ConsentState.Denied);
            video.Loaded(null);
            Assert(video.Shows == 1 && retry.GetAwaiter().GetResult().Reason == ErrorCode.ConsentRequired &&
                video.Close == null, "WX rewarded retry after withdrawal");

            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var failed = wx.ShowInterstitialAsync("i");
            var popup = WX.Interstitial;
            consent.ApplyDecision(ConsentState.Denied);
            popup.ShowFailed(null);
            Assert(popup.Loads == 0 && failed.GetAwaiter().GetResult().Reason == ErrorCode.ConsentRequired &&
                popup.Destroyed, "WX reload after withdrawal");

            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var showing = tt.ShowRewardedAsync("r", id);
            consent.ApplyDecision(ConsentState.Denied);
            TT.Rewarded.Close(true);
            Assert(showing.GetAwaiter().GetResult().Succeeded, "already displayed reward was lost");
        }

        private static void PlatformAdReadiness()
        {
            var wx = new WeChatSdkBridge(null).CreateAdProvider(Granted());
            var tt = new DouyinSdkBridge(null).CreateAdProvider(Granted());
            Assert(!wx.CheckReadiness().IsReady && !tt.CheckReadiness().IsReady, "Missing units reported ready");
            wx = new WeChatSdkBridge(new WeChatAdapterConfig { RewardedAdUnitId = "test" }).CreateAdProvider(Granted());
            tt = new DouyinSdkBridge(new DouyinAdapterConfig { InterstitialAdUnitId = "test" }).CreateAdProvider(Granted());
            Assert(wx.CheckReadiness("rewarded").IsReady && !wx.CheckReadiness("interstitial").IsReady &&
                !tt.CheckReadiness("rewarded").IsReady && tt.CheckReadiness("interstitial").IsReady &&
                !wx.CheckReadiness("banner").IsReady && !tt.CheckReadiness("banner").IsReady, "Wrong ad format");
            tt = new DouyinSdkBridge(new DouyinAdapterConfig { PlacementAdUnitOverrides = { ["bonus"] = "test" } }).CreateAdProvider(Granted());
            Assert(tt.CheckReadiness("rewarded").IsReady, "Placement override lost");
        }

        private static void WeChatRewarded()
        {
            var bridge = new WeChatSdkBridge(new WeChatAdapterConfig
            {
                PlacementAdUnitOverrides = { ["bonus"] = "test-unit" }
            }).CreateAdProvider(Granted());
            var id = OperationId.Parse("op_wx_bonus");
            WX.Rewarded = null;
            Assert(!bridge.ShowRewardedAsync("missing", id).GetAwaiter().GetResult().Succeeded &&
                WX.Rewarded == null, "Missing unit should not call WX");
            foreach (var ended in new bool?[] { null, false, true })
            {
                var result = bridge.ShowRewardedAsync("bonus", id);
                var ad = WX.Rewarded;
                Assert(WX.LastUnit == "test-unit" && ad.Shows == 1, "WX unit or show count");
                var close = ad.Close;
                close(ended.HasValue ? new WXRewardedVideoAdOnCloseResponse { isEnded = ended.Value } : null);
                close(new WXRewardedVideoAdOnCloseResponse { isEnded = true });
                Assert(result.GetAwaiter().GetResult().Succeeded == (ended == true) &&
                    ad.Close == null && ad.Error == null, "WX close result or cleanup");
            }

            using var cancel = new CancellationTokenSource();
            var pending = bridge.ShowRewardedAsync("bonus", id, cancel.Token);
            var video = WX.Rewarded;
            video.ShowFailed(null);
            cancel.Cancel();
            video.Loaded(null);
            Assert(pending.GetAwaiter().GetResult().IsCancelled && video.Shows == 1, "WX late load");
            var retry = bridge.ShowRewardedAsync("bonus", id);
            video = WX.Rewarded;
            video.ShowFailed(null);
            video.ShowFailed(null);
            video.Loaded(null);
            video.Loaded(null);
            video.Error(null);
            Assert(!retry.GetAwaiter().GetResult().Succeeded && video.Loads == 1 && video.Shows == 2,
                $"WX rewarded loads={video.Loads}, shows={video.Shows}");
        }

        private static void WeChatInterstitial()
        {
            var bridge = new WeChatSdkBridge(new WeChatAdapterConfig { InterstitialAdUnitId = "test-unit" }).CreateAdProvider(Granted());
            var result = bridge.ShowInterstitialAsync("end");
            var ad = WX.Interstitial;
            ad.ShowFailed(null);
            ad.Loaded(null);
            ad.Loaded(null);
            ad.Close();
            Assert(result.GetAwaiter().GetResult().Succeeded && ad.Destroyed && ad.Close == null &&
                ad.Error == null && ad.Shows == 2, $"WX interstitial shows={ad.Shows}");
        }

        private static void DouyinRewarded()
        {
            var bridge = new DouyinSdkBridge(new DouyinAdapterConfig { RewardedAdUnitId = "test-unit" }).CreateAdProvider(Granted());
            var id = OperationId.Parse("op_tt_bonus");
            TT.Rewarded = null;
            Assert(bridge.ShowRewardedAsync("bonus", id, new CancellationToken(true))
                .GetAwaiter().GetResult().IsCancelled && TT.Rewarded == null, "Cancelled before TT create");
            foreach (var ended in new[] { false, true })
            {
                var result = bridge.ShowRewardedAsync("bonus", id);
                var ad = TT.Rewarded;
                ad.Close(ended);
                ad.Fail();
                Assert(result.GetAwaiter().GetResult().Succeeded == ended && !ad.Subscribed &&
                    ad.Shows == 1, "TT close result or cleanup");
            }
            var failed = bridge.ShowRewardedAsync("bonus", id);
            TT.Rewarded.Fail();
            TT.Rewarded.Close(true);
            Assert(!failed.GetAwaiter().GetResult().Succeeded, "TT rewarded after error");
        }

        private static void DouyinInterstitial()
        {
            var bridge = new DouyinSdkBridge(new DouyinAdapterConfig { InterstitialAdUnitId = "test-unit" }).CreateAdProvider(Granted());
            var result = bridge.ShowInterstitialAsync("end");
            var ad = TT.Interstitial;
            ad.Loaded();
            ad.Loaded();
            ad.Close();
            Assert(result.GetAwaiter().GetResult().Succeeded && ad.Destroyed && !ad.Subscribed &&
                ad.Loads == 1 && ad.Shows == 1, $"TT interstitial shows={ad.Shows}");
        }

        private static void Wave3_WeChatOnErrorDuringInitialRetry_And_BannerDestroy()
        {
            var consent = Granted();
            var wxBridge = new WeChatSdkBridge(new WeChatAdapterConfig
            {
                RewardedAdUnitId = "r",
                BannerAdUnitId = "b"
            });
            var wxProvider = (WeChatAdMediationProvider)wxBridge.CreateAdProvider(consent);
            var id = OperationId.Parse("op_wx_onerror_retry");

            // 1. onError firing BEFORE ShowFailed must still allow Load -> Show retry to succeed.
            var task = wxProvider.ShowRewardedAsync("r", id);
            var ad = WX.Rewarded;
            ad.Error(new WXADErrorResponse { errCode = 1004, errMsg = "initial preload error" });
            ad.ShowFailed(new GeneralCallbackResult { errMsg = "show failed" });
            Assert(ad.Loads == 1, "onError + ShowFailed should trigger exactly one Load retry");
            ad.Loaded(new GeneralCallbackResult());
            Assert(ad.Shows == 2, "Retry Show should execute after Load");
            ad.Close(new WXRewardedVideoAdOnCloseResponse { isEnded = true });
            Assert(task.GetAwaiter().GetResult().Succeeded, "Rewarded ad should succeed after onError retry");

            // 2. Banner Destroy() on consent withdrawal and provider disposal (WeChat & Douyin)
            Assert(wxProvider.ShowBanner("b") && WX.Banner != null && WX.Banner.Shows == 1, "WX banner show");
            var wxBanner = WX.Banner;
            consent.ApplyDecision(ConsentState.Denied);
            Assert(wxBanner.Hides == 1 && wxBanner.Destroys == 1, "WX banner must be Destroyed on consent withdrawal");

            consent.ApplyDecision(ConsentState.GrantedNonPersonalized);
            var ttBridge = new DouyinSdkBridge(new DouyinAdapterConfig { BannerAdUnitId = "b" });
            var ttProvider = (DouyinAdMediationProvider)ttBridge.CreateAdProvider(consent);
            Assert(ttProvider.ShowBanner("b") && TT.Banner != null && TT.Banner.Shows == 1, "TT banner show");
            var ttBanner = TT.Banner;
            ttProvider.Dispose();
            Assert(ttBanner.Hides == 1 && ttBanner.Destroys == 1, "TT banner must be Destroyed on Dispose");
            wxProvider.Dispose();
        }
    }
}
