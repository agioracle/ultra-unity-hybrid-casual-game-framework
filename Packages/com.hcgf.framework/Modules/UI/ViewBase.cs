#if UNITY_5_3_OR_NEWER
using HCGF.Contracts.UI;
using UnityEngine;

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
}
#endif
