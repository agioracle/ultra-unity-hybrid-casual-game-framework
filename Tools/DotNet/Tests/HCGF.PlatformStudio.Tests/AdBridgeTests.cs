using System.Threading;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.WeChat;
using HCGF.Kernel.Identity;
using TTSDK;
using WeChatWASM;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static void PlatformAdReadiness()
        {
            var wx = new WeChatSdkBridge(null).CreateAdProvider();
            var tt = new DouyinSdkBridge(null).CreateAdProvider();
            Assert(!wx.CheckReadiness().IsReady && !tt.CheckReadiness().IsReady, "Missing units reported ready");
            wx = new WeChatSdkBridge(new WeChatAdapterConfig { RewardedAdUnitId = "test" }).CreateAdProvider();
            tt = new DouyinSdkBridge(new DouyinAdapterConfig { InterstitialAdUnitId = "test" }).CreateAdProvider();
            Assert(wx.CheckReadiness("rewarded").IsReady && !wx.CheckReadiness("interstitial").IsReady &&
                !tt.CheckReadiness("rewarded").IsReady && tt.CheckReadiness("interstitial").IsReady &&
                !wx.CheckReadiness("banner").IsReady && !tt.CheckReadiness("banner").IsReady, "Wrong ad format");
            tt = new DouyinSdkBridge(new DouyinAdapterConfig { PlacementAdUnitOverrides = { ["bonus"] = "test" } }).CreateAdProvider();
            Assert(tt.CheckReadiness("rewarded").IsReady, "Placement override lost");
        }

        private static void WeChatRewarded()
        {
            var bridge = new WeChatSdkBridge(new WeChatAdapterConfig
            {
                PlacementAdUnitOverrides = { ["bonus"] = "test-unit" }
            });
            var id = OperationId.Parse("op_wx_bonus");
            WX.Rewarded = null;
            Assert(!bridge.ShowRewardedAdAsync("missing", id).GetAwaiter().GetResult().Succeeded &&
                WX.Rewarded == null, "Missing unit should not call WX");
            foreach (var ended in new bool?[] { null, false, true })
            {
                var result = bridge.ShowRewardedAdAsync("bonus", id);
                var ad = WX.Rewarded;
                Assert(WX.LastUnit == "test-unit" && ad.Shows == 1, "WX unit or show count");
                var close = ad.Close;
                close(ended.HasValue ? new WXRewardedVideoAdOnCloseResponse { isEnded = ended.Value } : null);
                close(new WXRewardedVideoAdOnCloseResponse { isEnded = true });
                Assert(result.GetAwaiter().GetResult().Succeeded == (ended == true) &&
                    ad.Close == null && ad.Error == null, "WX close result or cleanup");
            }

            using var cancel = new CancellationTokenSource();
            var pending = bridge.ShowRewardedAdAsync("bonus", id, cancel.Token);
            var video = WX.Rewarded;
            video.ShowFailed(null);
            cancel.Cancel();
            video.Loaded(null);
            Assert(pending.GetAwaiter().GetResult().IsCancelled && video.Shows == 1, "WX late load");
            var retry = bridge.ShowRewardedAdAsync("bonus", id);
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
            var bridge = new WeChatSdkBridge(new WeChatAdapterConfig { InterstitialAdUnitId = "test-unit" });
            var result = bridge.ShowInterstitialAdAsync("end");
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
            var bridge = new DouyinSdkBridge(new DouyinAdapterConfig { RewardedAdUnitId = "test-unit" });
            var id = OperationId.Parse("op_tt_bonus");
            TT.Rewarded = null;
            Assert(bridge.ShowRewardedAdAsync("bonus", id, new CancellationToken(true))
                .GetAwaiter().GetResult().IsCancelled && TT.Rewarded == null, "Cancelled before TT create");
            foreach (var ended in new[] { false, true })
            {
                var result = bridge.ShowRewardedAdAsync("bonus", id);
                var ad = TT.Rewarded;
                ad.Close(ended);
                ad.Fail();
                Assert(result.GetAwaiter().GetResult().Succeeded == ended && !ad.Subscribed &&
                    ad.Shows == 1, "TT close result or cleanup");
            }
            var failed = bridge.ShowRewardedAdAsync("bonus", id);
            TT.Rewarded.Fail();
            TT.Rewarded.Close(true);
            Assert(!failed.GetAwaiter().GetResult().Succeeded, "TT rewarded after error");
        }

        private static void DouyinInterstitial()
        {
            var bridge = new DouyinSdkBridge(new DouyinAdapterConfig { InterstitialAdUnitId = "test-unit" });
            var result = bridge.ShowInterstitialAdAsync("end");
            var ad = TT.Interstitial;
            ad.Loaded();
            ad.Loaded();
            ad.Close();
            Assert(result.GetAwaiter().GetResult().Succeeded && ad.Destroyed && !ad.Subscribed &&
                ad.Loads == 1 && ad.Shows == 1, $"TT interstitial shows={ad.Shows}");
        }
    }
}
