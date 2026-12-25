#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.UI
{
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
}
#endif
