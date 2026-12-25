using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.UI
{
    /// <summary>
    /// Pluggable UI window transition abstraction (Ch 23):
    /// defaults to zero-dependency FadeScaleViewTransition, and upgrades automatically
    /// to zero-alloc PrimeTweenViewTransition when PrimeTween (HCGF_HAS_PRIMETWEEN) is installed.
    /// </summary>
    public interface IViewTransition
    {
#if UNITY_5_3_OR_NEWER
        UniTask ShowAsync(UnityEngine.GameObject windowObject, CancellationToken ct = default);
        UniTask HideAsync(UnityEngine.GameObject windowObject, CancellationToken ct = default);
#endif
    }

    public sealed class FadeScaleViewTransition : IViewTransition
    {
        private readonly float _showDurationSeconds;
        private readonly float _hideDurationSeconds;

        public FadeScaleViewTransition(float showDurationSeconds = 0.14f, float hideDurationSeconds = 0.10f)
        {
            _showDurationSeconds = showDurationSeconds;
            _hideDurationSeconds = hideDurationSeconds;
        }

#if UNITY_5_3_OR_NEWER
        public UniTask ShowAsync(UnityEngine.GameObject windowObject, CancellationToken ct = default)
        {
            if (windowObject == null || !UnityEngine.Application.isPlaying)
                return UniTask.CompletedTask;
            if (!windowObject.TryGetComponent<UnityEngine.CanvasGroup>(out var cg))
                return UniTask.CompletedTask;
            return FadeScaleTransition.PlayAsync(cg, windowObject.transform, show: true, durationSeconds: _showDurationSeconds, ct: ct);
        }

        public UniTask HideAsync(UnityEngine.GameObject windowObject, CancellationToken ct = default)
        {
            if (windowObject == null || !UnityEngine.Application.isPlaying)
                return UniTask.CompletedTask;
            if (!windowObject.TryGetComponent<UnityEngine.CanvasGroup>(out var cg))
                return UniTask.CompletedTask;
            return FadeScaleTransition.PlayAsync(cg, windowObject.transform, show: false, durationSeconds: _hideDurationSeconds, ct: ct);
        }
#endif
    }
}
