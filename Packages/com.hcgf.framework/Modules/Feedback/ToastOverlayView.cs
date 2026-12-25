#if UNITY_5_3_OR_NEWER
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.Feedback
{
    /// <summary>
    /// Concrete uGUI toast overlay consuming ToastService queue with smooth CanvasGroup fade.
    /// Prefers TextMeshPro (TMP_Text) with legacy uGUI Text fallback.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class ToastOverlayView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _tmpLabel;
        [SerializeField] private Text _label;
        private CanvasGroup _group;
        private ToastService _service;
        private CancellationTokenSource _cts;
        private int _drainGeneration;
        private bool _draining;

        public void Bind(ToastService service, Text label = null)
            => BindInternal(service, null, label);

        public void Bind(ToastService service, TMP_Text tmpLabel)
            => BindInternal(service, tmpLabel, null);

        private void BindInternal(ToastService service, TMP_Text tmpLabel, Text legacyLabel)
        {
            Unbind();
            _service = service;
            if (tmpLabel != null) _tmpLabel = tmpLabel;
            if (legacyLabel != null) _label = legacyLabel;
            if (_tmpLabel == null) _tmpLabel = GetComponentInChildren<TMP_Text>(true);
            if (_label == null) _label = GetComponentInChildren<Text>(true);
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_group != null) _group.alpha = 0f;
            if (_service != null)
            {
                _cts = new CancellationTokenSource();
                _service.ToastShown += OnToastEnqueued;
                if (_service.QueuedCount > 0 && !_draining)
                    DrainQueueAsync(++_drainGeneration, _cts.Token).Forget();
            }
        }

        private void OnToastEnqueued(ToastItem _)
        {
            if (!_draining && _cts != null)
                DrainQueueAsync(++_drainGeneration, _cts.Token).Forget();
        }

        private async UniTaskVoid DrainQueueAsync(int gen, CancellationToken ct)
        {
            _draining = true;
            try
            {
                while (gen == _drainGeneration && _service != null && _service.TryDequeue(out var item))
                {
                    if (_tmpLabel != null) _tmpLabel.text = item.Message;
                    else if (_label != null) _label.text = item.Message;
                    await FadeAlphaAsync(0f, 1f, 0.12f, ct);
                    await UniTask.Delay(TimeSpan.FromSeconds(item.DurationSeconds), ignoreTimeScale: true, cancellationToken: ct);
                    await FadeAlphaAsync(1f, 0f, 0.15f, ct);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (gen == _drainGeneration)
                    _draining = false;
            }
        }

        private async UniTask FadeAlphaAsync(float from, float to, float duration, CancellationToken ct)
        {
            if (_group == null) return;
            if (duration <= 0f || !Application.isPlaying) { _group.alpha = to; return; }
            var elapsed = 0f;
            while (elapsed < duration)
            {
                ct.ThrowIfCancellationRequested();
                if (_group == null) return;
                elapsed += Time.unscaledDeltaTime;
                _group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            if (_group != null) _group.alpha = to;
        }

        private void Unbind()
        {
            _drainGeneration++;
            _draining = false;
            if (_service != null) _service.ToastShown -= OnToastEnqueued;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private void OnDestroy() => Unbind();
    }
}
#endif
