#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.UI
{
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
}
#endif
