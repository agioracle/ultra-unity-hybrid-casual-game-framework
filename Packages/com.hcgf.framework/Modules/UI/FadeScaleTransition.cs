#if UNITY_5_3_OR_NEWER
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace HCGF.UI
{
    public static class FadeScaleTransition
    {
        public static async UniTask PlayAsync(CanvasGroup group, Transform target, bool show, float durationSeconds = 0.16f, CancellationToken ct = default)
        {
            if (group == null || target == null || durationSeconds <= 0f)
            {
                if (group != null) group.alpha = show ? 1f : 0f;
                if (target != null) target.localScale = Vector3.one;
                return;
            }

            var elapsed = 0f;
            var startAlpha = show ? 0f : 1f;
            var endAlpha = show ? 1f : 0f;
            var startScale = show ? 0.92f : 1f;
            var endScale = show ? 1f : 0.92f;

            while (elapsed < durationSeconds)
            {
                ct.ThrowIfCancellationRequested();
                if (group == null || target == null) return;
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / durationSeconds);
                group.alpha = Mathf.Lerp(startAlpha, endAlpha, t);
                var s = Mathf.Lerp(startScale, endScale, t);
                target.localScale = new Vector3(s, s, 1f);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            if (group != null) group.alpha = endAlpha;
            if (target != null) target.localScale = new Vector3(endScale, endScale, 1f);
        }
    }
}
#endif
