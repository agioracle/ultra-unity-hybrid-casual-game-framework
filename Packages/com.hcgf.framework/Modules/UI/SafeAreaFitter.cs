#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace HCGF.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rect;
        private Rect _lastSafeArea;

        private void Awake() => _rect = GetComponent<RectTransform>();
        private void OnEnable() => Apply();
        private void OnRectTransformDimensionsChange() => Apply();

        public void Apply()
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            var safe = Screen.safeArea;
            if (safe == _lastSafeArea || Screen.width <= 0 || Screen.height <= 0) return;
            _lastSafeArea = safe;

            var min = safe.position;
            var max = safe.position + safe.size;
            min.x /= Screen.width;
            min.y /= Screen.height;
            max.x /= Screen.width;
            max.y /= Screen.height;
            _rect.anchorMin = min;
            _rect.anchorMax = max;
        }
    }
}
#endif
