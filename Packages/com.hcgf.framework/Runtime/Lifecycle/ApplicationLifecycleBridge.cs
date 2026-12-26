#if UNITY_5_3_OR_NEWER
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Time;
using UnityEngine;

namespace HCGF.Runtime.Lifecycle
{
    /// <summary>
    /// Unity MonoBehaviour bridge translating OnApplicationPause, OnApplicationFocus, OnApplicationQuit,
    /// and Update ticks into HCGF EventBus events, IShutdownCoordinator, and ITimerService.
    /// </summary>
    public sealed class ApplicationLifecycleBridge : MonoBehaviour
    {
        [SerializeField] private bool _treatFocusLossAsPause;
        private IEventBus _eventBus;
        private IShutdownCoordinator _shutdownCoordinator;
        private ITimerService _timerService;
        private System.IDisposable _visibility;
        private bool _platformHidden;
        private bool _unityPaused;
        private bool _focusLost;
        private bool _isPaused;
        private bool _quitDispatched;

        public bool IsPaused => _isPaused;
        public bool QuitDispatched => _quitDispatched;

        public bool TreatFocusLossAsPause
        {
            get => _treatFocusLossAsPause;
            set
            {
                _treatFocusLossAsPause = value;
                RefreshPause();
            }
        }

        public void Bind(
            IEventBus eventBus,
            IShutdownCoordinator shutdownCoordinator = null,
            ITimerService timerService = null)
        {
            if (!ReferenceEquals(_eventBus, eventBus))
            {
                _visibility?.Dispose();
                _eventBus = eventBus;
                _platformHidden = false;
                _visibility = eventBus?.Subscribe<PlatformVisibilityEvent>(OnVisibility);
                _isPaused = false;
                RefreshPause();
            }
            _shutdownCoordinator = shutdownCoordinator;
            _timerService = timerService;
        }

        private void OnDestroy() => _visibility?.Dispose();

        private void OnVisibility(PlatformVisibilityEvent evt)
        {
            _platformHidden = evt.Hidden;
            RefreshPause();
        }

        private void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            _treatFocusLossAsPause = true;
#endif
        }

        private void Update()
        {
            _timerService?.Tick(UnityEngine.Time.deltaTime, UnityEngine.Time.unscaledDeltaTime);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            TriggerPause(pauseStatus);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _focusLost = !hasFocus;
            RefreshPause();
        }

        private void OnApplicationQuit()
        {
            TriggerQuit();
        }

        public void TriggerPause(bool isPaused)
        {
            _unityPaused = isPaused;
            RefreshPause();
        }

        private void RefreshPause()
        {
            bool isPaused = _unityPaused || _platformHidden || (_treatFocusLossAsPause && _focusLost);
            if (_isPaused == isPaused) return;
            _isPaused = isPaused;
            var evt = new AppPauseEvent(isPaused);
            _eventBus?.Publish(in evt);
        }

        public void TriggerQuit()
        {
            if (_quitDispatched) return;
            _quitDispatched = true;
            var evt = new AppQuitEvent();
            _eventBus?.Publish(in evt);
            if (_shutdownCoordinator != null && !_shutdownCoordinator.IsShuttingDown)
                _shutdownCoordinator.ShutdownAsync().Forget();
        }
    }
}
#endif
