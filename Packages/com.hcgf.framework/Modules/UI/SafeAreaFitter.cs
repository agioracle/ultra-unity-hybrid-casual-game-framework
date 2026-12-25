#if UNITY_5_3_OR_NEWER
using HCGF.Contracts.Platform;
using UnityEngine;

namespace HCGF.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rect;
        private IPlatformService _platform;
        private Rect _lastSafeArea;
        private int _lastScreenW;
        private int _lastScreenH;

        public void Bind(IPlatformService platform)
        {
            _platform = platform;
            _lastScreenW = -1;
            Apply();
        }

        private void Awake() => _rect = GetComponent<RectTransform>();
        private void OnEnable() => Apply();
        private void OnRectTransformDimensionsChange() => Apply();

        public void Apply()
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            if (_rect == null || Screen.width <= 0 || Screen.height <= 0) return;

            Rect safe;
            if (_platform != null)
            {
                var sa = _platform.GetSafeArea();
                safe = sa.Width > 0f && sa.Height > 0f
                    ? new Rect(sa.X, sa.Y, sa.Width, sa.Height)
                    : Screen.safeArea;
            }
            else
            {
                safe = Screen.safeArea;
            }

            if (safe == _lastSafeArea && Screen.width == _lastScreenW && Screen.height == _lastScreenH) return;
            _lastSafeArea = safe;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;

            var min = safe.position;
            var max = safe.position + safe.size;
            min.x = Mathf.Clamp01(min.x / Screen.width);
            min.y = Mathf.Clamp01(min.y / Screen.height);
            max.x = Mathf.Clamp01(max.x / Screen.width);
            max.y = Mathf.Clamp01(max.y / Screen.height);
            _rect.anchorMin = min;
            _rect.anchorMax = max;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
#endif
