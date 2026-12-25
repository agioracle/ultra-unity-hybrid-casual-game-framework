#if UNITY_5_3_OR_NEWER && HCGF_HAS_PRIMETWEEN
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace HCGF.UI
{
    /// <summary>
    /// Optional zero-allocation PrimeTween implementation of IViewTransition (Ch 23).
    /// Activated automatically when com.kyrylokuzyk.primetween (HCGF_HAS_PRIMETWEEN) is installed.
    /// </summary>
    public sealed class PrimeTweenViewTransition : IViewTransition
    {
        private readonly float _showDurationSeconds;
        private readonly float _hideDurationSeconds;

        public PrimeTweenViewTransition(float showDurationSeconds = 0.16f, float hideDurationSeconds = 0.11f)
        {
            _showDurationSeconds = showDurationSeconds;
            _hideDurationSeconds = hideDurationSeconds;
        }

        public UniTask ShowAsync(GameObject windowObject, CancellationToken ct = default)
            => PlayInternalAsync(windowObject, show: true, _showDurationSeconds, ct);

        public UniTask HideAsync(GameObject windowObject, CancellationToken ct = default)
            => PlayInternalAsync(windowObject, show: false, _hideDurationSeconds, ct);

        private static async UniTask PlayInternalAsync(GameObject windowObject, bool show, float duration, CancellationToken ct)
        {
            if (windowObject == null || !Application.isPlaying)
                return;
            if (!windowObject.TryGetComponent<CanvasGroup>(out var cg))
                return;

            var tf = windowObject.transform;
            if (duration <= 0f)
            {
                cg.alpha = show ? 1f : 0f;
                tf.localScale = show ? Vector3.one : new Vector3(0.92f, 0.92f, 1f);
                return;
            }

            cg.alpha = show ? 0f : 1f;
            tf.localScale = show ? new Vector3(0.92f, 0.92f, 1f) : Vector3.one;

            var alphaTween = Tween.Alpha(cg, show ? 1f : 0f, duration, show ? Ease.OutQuad : Ease.InQuad, useUnscaledTime: true);
            var scaleTween = Tween.Scale(tf, show ? Vector3.one : new Vector3(0.92f, 0.92f, 1f), duration, show ? Ease.OutBack : Ease.InQuad, useUnscaledTime: true);
            using (ct.Register(() =>
            {
                if (alphaTween.isAlive) alphaTween.Stop();
                if (scaleTween.isAlive) scaleTween.Stop();
            }))
            {
                while ((alphaTween.isAlive || scaleTween.isAlive) && !ct.IsCancellationRequested)
                {
                    if (cg == null || tf == null)
                    {
                        if (alphaTween.isAlive) alphaTween.Stop();
                        if (scaleTween.isAlive) scaleTween.Stop();
                        return;
                    }
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                }
            }
            ct.ThrowIfCancellationRequested();
        }
    }
}
#endif
