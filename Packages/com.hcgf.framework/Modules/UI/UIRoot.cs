#if UNITY_5_3_OR_NEWER
using System.Collections.Generic;
using HCGF.Contracts.Modules;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.UI
{
    public sealed class UIRoot : MonoBehaviour
    {
        private readonly Dictionary<UILayer, RectTransform> _layers = new Dictionary<UILayer, RectTransform>();

        public void ApplySettings(UIRuntimeSettings settings)
        {
            if (settings == null) return;
            var scaler = GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(
                settings.ReferenceWidth > 0f ? settings.ReferenceWidth : 1080f,
                settings.ReferenceHeight > 0f ? settings.ReferenceHeight : 1920f);
            scaler.screenMatchMode = settings.ExpandToFit
                ? CanvasScaler.ScreenMatchMode.Expand
                : CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = Mathf.Clamp01(settings.MatchWidthOrHeight);
        }

        public RectTransform GetLayerRoot(UILayer layer)
        {
            if (_layers.TryGetValue(layer, out var rt) && rt != null) return rt;
            var go = new GameObject("Layer_" + layer, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var canvas = go.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = (int)layer * 100;
            _layers[layer] = rect;
            return rect;
        }
    }
}
#endif
