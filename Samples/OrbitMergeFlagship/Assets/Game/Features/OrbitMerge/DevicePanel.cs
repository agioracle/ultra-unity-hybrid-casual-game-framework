using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Platform;

namespace Game.Features.OrbitMerge
{
    public sealed class DevicePanel
    {
        public static readonly string[] Actions = { "Area", "Sidebar", "30 FPS", "60 FPS", "Record", "Stop", "Discard", "Status" };
        private readonly IPlatformService _platform;
        private readonly IGameRecorderService _recorder;
        private readonly IRecordingControl _control;
        private readonly ISidebarService _sidebar;
        private CancellationTokenSource _query;
        private bool _ownsClip;
        private int _next = 1;
        private bool Supported => _control != null && _recorder.IsSupported;
        public string Stats => $"{_platform.Kind}   Rec {(Supported ? _control.State.ToString() : "N/A")}   Tap {(_next > 8 ? "Win" : _next.ToString())}";

        public DevicePanel(IPlatformService platform, IGameRecorderService recorder, ISidebarService sidebar)
        {
            _platform = platform;
            _recorder = recorder;
            _control = recorder as IRecordingControl;
            _sidebar = sidebar;
        }

        public int Cell(int index)
        {
            if (index >= 8)
            {
                int value = (index * 5 + 3) % 8 + 1;
                return value >= _next ? value : 0;
            }
            if (index == 4) return Supported && !_recorder.IsRecording && _control.State != RecordingState.Starting ? 1 : 0;
            if (index == 5 || index == 6) return _ownsClip ? 1 : 0;
            return 1;
        }

        private void CancelQuery()
        {
            var old = _query;
            _query = null;
            old?.Cancel();
        }

        public void Close()
        {
            CancelQuery();
            if (_ownsClip) _control.DiscardRecording();
            _ownsClip = false;
            _next = 1;
        }

        private async UniTask<string> SidebarAsync(bool navigate, CancellationToken ct)
        {
            if (!_sidebar.IsSupported) return "Sidebar unavailable.";
            using var query = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _query = query;
            using var timer = query.CancelAfterSlim(TimeSpan.FromSeconds(6));
            try
            {
                string message;
                if (navigate)
                {
                    var result = await _sidebar.NavigateToSidebarAsync(query.Token);
                    message = result.Succeeded ? "Opened. Return and tap Sidebar." : "Sidebar could not open.";
                }
                else
                {
                    bool entered = await _sidebar.CheckEnteredFromSidebarAsync(query.Token);
                    message = entered ? "Sidebar entry confirmed." : "Sidebar entry unconfirmed.";
                }
                if (query != _query || ct.IsCancellationRequested) return null;
                if (!query.IsCancellationRequested) return message;
            }
            catch (OperationCanceledException) when (query.IsCancellationRequested)
            {
                if (query != _query || ct.IsCancellationRequested) return null;
            }
            finally { if (_query == query) _query = null; }
            return "Sidebar request timed out.";
        }

        public async UniTask<string> TapAsync(int index, CancellationToken ct)
        {
            CancelQuery();
            if (index == 16) return await SidebarAsync(true, ct);
            if (Cell(index) == 0) return null;
            if (index >= 8)
            {
                if (Cell(index) != _next) { _next = 1; return "Wrong order. Start again at 1."; }
                return ++_next > 8 ? "Win! Reopen Device to replay." : "Tap the next number.";
            }
            switch (index)
            {
                case 0:
                    var r = _platform.GetSafeArea();
                    return $"Area {r.X:0},{r.Y:0}   {r.Width:0} x {r.Height:0}";
                case 1: return await SidebarAsync(false, ct);
                case 2:
                case 3:
                    int fps = index == 2 ? 30 : 60;
                    _platform.SetTargetFrameRate(fps);
                    return $"Requested {fps} FPS. Not measured.";
                case 4:
                    _ownsClip = true;
                    _control.StartSilentRecording(30);
                    break;
                case 5: _recorder.StopRecording(); break;
                case 6:
                    _control.DiscardRecording();
                    _ownsClip = false;
                    break;
            }
            if (!Supported) return "Recorder unavailable.";
            return _control.State == RecordingState.Failed ? $"Recording failed ({_control.LastError})." :
                "Status refreshes. Exit discards the clip.";
        }
    }
}
