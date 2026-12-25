#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.UI
{
    /// <summary>
    /// Passive uGUI view toggling Canvas + CanvasGroup visibility instead of SetActive(false)
    /// to avoid expensive uGUI layout and graphic rebuild spikes on mobile/MiniGame.
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
    public abstract class ViewBase : MonoBehaviour, IWindowView
    {
        private Canvas _canvas;
        private CanvasGroup _group;

        protected virtual void Awake()
        {
            _canvas = GetComponent<Canvas>();
            _group = GetComponent<CanvasGroup>();
        }

        public virtual void SetVisible(bool visible)
        {
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_canvas != null) _canvas.enabled = visible;
            if (_group != null)
            {
                _group.alpha = visible ? 1f : 0f;
                _group.interactable = visible;
                _group.blocksRaycasts = visible;
            }
        }

        public virtual void DestroyView()
        {
            if (this != null && gameObject != null)
                Destroy(gameObject);
        }
    }

    public sealed class UIRoot : MonoBehaviour
    {
        private readonly Dictionary<UILayer, RectTransform> _layers = new Dictionary<UILayer, RectTransform>();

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

    [RequireComponent(typeof(CanvasGroup))]
    public sealed class InputBlocker : MonoBehaviour
    {
        private CanvasGroup _group;
        private int _refCount;

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            // CanvasGroup.blocksRaycasts only intercepts pointer hits when a Graphic exists on the blocker
            if (GetComponent<Graphic>() == null)
            {
                var img = gameObject.AddComponent<Image>();
                img.color = Color.clear;
                img.raycastTarget = true;
            }
            Sync();
        }

        public void Acquire() { _refCount++; Sync(); }
        public void Release() { if (_refCount > 0) _refCount--; Sync(); }

        private void Sync()
        {
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_group == null) return;
            _group.blocksRaycasts = _refCount > 0;
            _group.interactable = _refCount > 0;
        }
    }

    public sealed class LocalizedTextView : MonoBehaviour
    {
        [SerializeField] private string _localizationKey;
        private TMP_Text _tmpText;
        private Text _uiText;
        private ILocalizationService _loc;
        private IDisposable _sub;

        public void Bind(ILocalizationService loc, IEventBus bus, string key = null)
        {
            _loc = loc;
            if (!string.IsNullOrEmpty(key)) _localizationKey = key;
            if (_tmpText == null) _tmpText = GetComponent<TMP_Text>();
            if (_uiText == null) _uiText = GetComponent<Text>();
            _sub?.Dispose();
            _sub = bus?.Subscribe<LanguageChangedEvent>(_ => Refresh());
            Refresh();
        }

        public void Refresh()
        {
            if (_loc == null || string.IsNullOrEmpty(_localizationKey)) return;
            var value = _loc.Get(_localizationKey);
            if (_tmpText != null) _tmpText.text = value;
            if (_uiText != null) _uiText.text = value;
        }

        private void OnDestroy() => _sub?.Dispose();
    }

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
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / durationSeconds);
                group.alpha = Mathf.Lerp(startAlpha, endAlpha, t);
                var s = Mathf.Lerp(startScale, endScale, t);
                target.localScale = new Vector3(s, s, 1f);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            group.alpha = endAlpha;
            target.localScale = new Vector3(endScale, endScale, 1f);
        }
    }
}
#endif
