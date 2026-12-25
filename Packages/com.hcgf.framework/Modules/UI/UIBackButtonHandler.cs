#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Contracts.UI;
using UnityEngine;

namespace HCGF.UI
{
    /// <summary>
    /// Captures Android hardware Back / Desktop Escape input and routes it through IUIService.HandleBackPressed(),
    /// invoking an optional fallback handler when no close-on-back window is currently open.
    /// </summary>
    public sealed class UIBackButtonHandler : MonoBehaviour
    {
        private IUIService _uiService;
        private Action _onUnhandledBack;

        public void Bind(IUIService uiService, Action onUnhandledBack = null)
        {
            _uiService = uiService;
            _onUnhandledBack = onUnhandledBack;
        }

        public bool DispatchBack()
        {
            if (_uiService != null && _uiService.HandleBackPressed())
                return true;

            _onUnhandledBack?.Invoke();
            return false;
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                DispatchBack();
                return;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            if (Input.GetKeyDown(KeyCode.Escape))
                DispatchBack();
#endif
        }
    }
}
#endif
