using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HCGF.Config;
using HCGF.UI;

namespace HCGF.Engine.Tests
{
    internal static partial class Program
    {
        private static void UI_CancelDuringScopeReset()
        {
            using var ui = new UIService();
            var view = new FakeView();
            var popup = new DelayedPopup();
            popup.AttachView(view);
            ui.RegisterFactory(() => popup);
            ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult();
            var token = popup.LastToken;
            using var hook = token.Register(() => ui.Close<DelayedPopup>());
            bool canceled = false;
            try { ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled && token.IsCancellationRequested && ui.OpenCount == 0 && !view.Visible && popup.Ends == 1,
                "Synchronous close during refresh left a ghost window");
            Assert(ui.OpenAsync<DelayedPopup>().GetAwaiter().GetResult() == popup && view.Visible &&
                !popup.LastToken.IsCancellationRequested && view.Destroyed == 0, "refresh cancellation broke the cached view");
        }

        private static void Config_EmergencyStopInvalidatesFetch()
        {
            var gate = new UniTaskCompletionSource();
            int calls = 0;
            var config = new FiveLayerRemoteConfigService(remoteFetcher: async _ =>
            {
                if (++calls == 1) await gate.Task;
                return ("v" + calls, new Dictionary<string, string>(), new Dictionary<string, bool> { ["ads"] = false });
            });
            var pending = config.FetchAsync();
            config.SetEmergencySwitch("ads", true);
            gate.TrySetResult();
            Assert(!pending.GetAwaiter().GetResult() && config.IsEmergencyStopped("ads"), "old response lifted stop");
            Assert(config.FetchAsync().GetAwaiter().GetResult() && !config.IsEmergencyStopped("ads"), "fresh payload blocked");
        }
    }
}
