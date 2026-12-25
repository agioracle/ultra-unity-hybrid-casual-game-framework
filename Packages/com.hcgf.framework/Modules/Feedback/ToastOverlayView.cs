#if UNITY_5_3_OR_NEWER
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.Feedback
{
    /// <summary>
    /// Concrete uGUI toast overlay consuming ToastService queue with smooth CanvasGroup fade.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class ToastOverlayView : MonoBehaviour
    {
        [SerializeField] private Text _label;
        private CanvasGroup _group;
        private ToastService _service;
        private CancellationTokenSource _cts;
        private bool _draining;

        public void Bind(ToastService service, Text label = null)
        {
            Unbind();
            _service = service;
            if (label != null) _label = label;
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_group != null) _group.alpha = 0f;
            if (_service != null)
            {
                _cts = new CancellationTokenSource();
                _service.ToastShown += OnToastEnqueued;
                if (_service.QueuedCount > 0 && !_draining)
                    DrainQueueAsync(_cts.Token).Forget();
            }
        }

        private void OnToastEnqueued(ToastItem _)
        {
            if (!_draining && _cts != null)
                DrainQueueAsync(_cts.Token).Forget();
        }

        private async UniTaskVoid DrainQueueAsync(CancellationToken ct)
        {
            _draining = true;
            try
            {
                while (_service != null && _service.TryDequeue(out var item))
                {
                    if (_label != null) _label.text = item.Message;
                    await FadeAlphaAsync(0f, 1f, 0.12f, ct);
                    await UniTask.Delay(TimeSpan.FromSeconds(item.DurationSeconds), ignoreTimeScale: true, cancellationToken: ct);
                    await FadeAlphaAsync(1f, 0f, 0.15f, ct);
                }
            }
            catch (OperationCanceledException) { }
            finally { _draining = false; }
        }

        private async UniTask FadeAlphaAsync(float from, float to, float duration, CancellationToken ct)
        {
            if (_group == null) return;
            if (duration <= 0f || !Application.isPlaying) { _group.alpha = to; return; }
            var elapsed = 0f;
            while (elapsed < duration)
            {
                ct.ThrowIfCancellationRequested();
                elapsed += Time.unscaledDeltaTime;
                _group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            _group.alpha = to;
        }

        private void Unbind()
        {
            if (_service != null) _service.ToastShown -= OnToastEnqueued;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private void OnDestroy() => Unbind();
    }
}
#endif
