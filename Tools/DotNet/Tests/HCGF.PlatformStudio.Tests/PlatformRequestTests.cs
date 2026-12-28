using System;
using System.Threading;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.WeChat;
using TTSDK;
using WeChatWASM;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static void PlatformRequests_PreCancelled()
        {
            var wx = new WeChatSdkBridge(null);
            var tt = new DouyinSdkBridge(null);
            var cancelled = new CancellationToken(true);
            WX.LastLogin = null;
            TT.LoginSuccess = null;
            TT.LastShare = null;
            WX.LastShare = null;
            int wxInit = WX.InitCalls, ttInit = TT.InitCalls;
            try { wx.InitializeAsync(cancelled).GetAwaiter().GetResult(); throw new Exception("WX init accepted"); }
            catch (OperationCanceledException) { }
            try { tt.InitializeAsync(cancelled).GetAwaiter().GetResult(); throw new Exception("TT init accepted"); }
            catch (OperationCanceledException) { }
            Assert(wx.LoginAsync(cancelled).GetAwaiter().GetResult().IsCancelled &&
                   tt.LoginAsync(cancelled).GetAwaiter().GetResult().IsCancelled, "login status");
            Assert(wx.ShareAsync("demo", null, cancelled).GetAwaiter().GetResult().IsCancelled &&
                   tt.ShareAsync("demo", null, cancelled).GetAwaiter().GetResult().IsCancelled, "share status");
            bool ttShare = TT.LastShare != null;
            TT.LastShare = null;
            Assert(tt.ShareRecordingAsync("clip.mp4", cancelled).GetAwaiter().GetResult().IsCancelled, "video status");
            Assert(wxInit == WX.InitCalls && ttInit == TT.InitCalls && WX.LastLogin == null && TT.LoginSuccess == null &&
                   WX.LastShare == null && !ttShare && TT.LastShare == null,
                $"pre-cancel dispatch WX/TT init={WX.InitCalls-wxInit}/{TT.InitCalls-ttInit} login={WX.LastLogin != null}/{TT.LoginSuccess != null} share={WX.LastShare != null}/{ttShare} video={TT.LastShare != null}");
            wx.InitializeAsync().GetAwaiter().GetResult();
            tt.InitializeAsync().GetAwaiter().GetResult();
            Assert(WX.InitCalls == wxInit + 1 && TT.InitCalls == ttInit + 1, "init retry");
        }

        private static void PlatformRequests_Recovery()
        {
            var wx = new WeChatSdkBridge(null);
            var tt = new DouyinSdkBridge(null);
            var wxService = new WeChatPlatformService(wx.LoginAsync, wx.ShareAsync);
            var ttService = new DouyinPlatformService(tt.LoginAsync, tt.ShareAsync);
            Assert(!new DouyinPlatformService().LoginAsync().GetAwaiter().GetResult().Succeeded &&
                   !new DouyinPlatformService().ShareAsync("demo").GetAwaiter().GetResult().Succeeded &&
                   !new WeChatPlatformService().ShareAsync("demo").GetAwaiter().GetResult().Succeeded, "missing bridge");
            using var scope = new CancellationTokenSource();
            var oldWx = wxService.LoginAsync(scope.Token);
            var oldTt = ttService.LoginAsync(scope.Token);
            var lateWx = WX.LastLogin.success;
            var lateTt = TT.LoginSuccess;
            scope.Cancel();
            var nextWx = wxService.LoginAsync();
            var nextTt = ttService.LoginAsync();
            lateWx(new LoginSuccessCallbackResult { code = "stale" });
            lateTt("stale", null, true);
            WX.LastLogin.success(new LoginSuccessCallbackResult { code = "fresh" });
            TT.LoginSuccess(null, "guest", false);
            Assert(oldWx.GetAwaiter().GetResult().IsCancelled && oldTt.GetAwaiter().GetResult().IsCancelled, "late login");
            Assert(nextWx.GetAwaiter().GetResult().Value == "fresh" &&
                   nextTt.GetAwaiter().GetResult().Value == "guest", "subsequent login isolation");
            var sent = wxService.ShareAsync("demo", "image").GetAwaiter().GetResult();
            Assert(sent.Receipt == "wx_share_dispatched" && WX.LastShare.title == "demo" &&
                   WX.LastShare.imageUrl == "image", "WX dispatch only");
            var share = ttService.ShareAsync("demo", "image");
            Assert((string)TT.LastShare["title"] == "demo" && (string)TT.LastShare["imageUrl"] == "image", "TT payload");
            TT.ShareCancel();
            TT.ShareSuccess(null);
            Assert(share.GetAwaiter().GetResult().IsCancelled, "TT late share callback");
            var retried = ttService.ShareAsync("again");
            TT.ShareSuccess(null);
            Assert(retried.GetAwaiter().GetResult().Succeeded, "TT share retry");
            var video = tt.ShareRecordingAsync("clip.mp4");
            Assert((string)TT.LastShare["channel"] == "video", "video route");
            TT.ShareSuccess(null);
            Assert(video.GetAwaiter().GetResult().Succeeded, "video share recovery");
        }
    }
}
