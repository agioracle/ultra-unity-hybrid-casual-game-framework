#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.UI;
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

    /// <summary>
    /// Concrete uGUI Bezier flying-reward overlay pooling RectTransform icons and animating bursts
    /// along FlyingRewardService.EvaluateQuadraticBezier.
    /// </summary>
    public sealed class FlyingRewardOverlayView : MonoBehaviour
    {
        private readonly Stack<RectTransform> _iconPool = new Stack<RectTransform>(16);
        private FlyingRewardService _service;
        private CancellationTokenSource _cts;

        public int PooledIconCount => _iconPool.Count;

        public void Bind(FlyingRewardService service)
        {
            Unbind();
            _service = service;
            if (_service != null)
            {
                _cts = new CancellationTokenSource();
                _service.BurstRequested += OnBurstRequested;
            }
        }

        private void OnBurstRequested(FlyingRewardSpec spec)
        {
            if (_cts == null) return;
            AnimateBurstAsync(spec, _cts.Token).Forget();
        }

        private async UniTaskVoid AnimateBurstAsync(FlyingRewardSpec spec, CancellationToken ct)
        {
            if (spec.Count <= 0) return;
            var count = Math.Min(spec.Count, 24);
            var tasks = new List<UniTask>(count);
            for (var i = 0; i < count; i++)
            {
                var offset = (i - count * 0.5f) * 28f;
                var ctrl = new Vec2((spec.FromPos.X + spec.ToPos.X) * 0.5f + offset,
                    Math.Max(spec.FromPos.Y, spec.ToPos.Y) + 90f);
                tasks.Add(AnimateSingleIconAsync(spec.FromPos, ctrl, spec.ToPos, spec.Tint, i * 0.03f, spec.OnEachArrived, ct));
            }
            try
            {
                await UniTask.WhenAll(tasks);
                spec.OnAllArrived?.Invoke();
            }
            catch (OperationCanceledException) { }
        }

        private async UniTask AnimateSingleIconAsync(Vec2 p0, Vec2 ctrl, Vec2 p2, ColorRgba32 tint, float delaySec, Action onArrived, CancellationToken ct)
        {
            if (delaySec > 0f)
                await UniTask.Delay(TimeSpan.FromSeconds(delaySec), ignoreTimeScale: true, cancellationToken: ct);

            var icon = RentIcon(tint);
            try
            {
                const float dur = 0.35f;
                var elapsed = 0f;
                while (elapsed < dur)
                {
                    ct.ThrowIfCancellationRequested();
                    elapsed += Time.unscaledDeltaTime;
                    var pos = FlyingRewardService.EvaluateQuadraticBezier(p0, ctrl, p2, elapsed / dur);
                    icon.anchoredPosition = new Vector2(pos.X, pos.Y);
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                }
                icon.anchoredPosition = new Vector2(p2.X, p2.Y);
                onArrived?.Invoke();
            }
            finally
            {
                ReturnIcon(icon);
            }
        }

        private RectTransform RentIcon(ColorRgba32 tint)
        {
            RectTransform rt;
            if (_iconPool.Count > 0)
            {
                rt = _iconPool.Pop();
            }
            else
            {
                var go = new GameObject("FlyIcon", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(28f, 28f);
            }
            var img = rt.GetComponent<Image>();
            if (img != null)
            {
                var rgba = tint.Value;
                img.color = new Color32((byte)((rgba >> 24) & 0xFF), (byte)((rgba >> 16) & 0xFF), (byte)((rgba >> 8) & 0xFF), (byte)(rgba & 0xFF));
            }
            rt.gameObject.SetActive(true);
            return rt;
        }

        private void ReturnIcon(RectTransform rt)
        {
            if (rt == null) return;
            rt.gameObject.SetActive(false);
            _iconPool.Push(rt);
        }

        private void Unbind()
        {
            if (_service != null) _service.BurstRequested -= OnBurstRequested;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private void OnDestroy() => Unbind();
    }
}
#endif
