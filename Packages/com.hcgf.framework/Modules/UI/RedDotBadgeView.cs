#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Contracts.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HCGF.UI
{
    /// <summary>
    /// Declarative UI badge component bound to an IRedDotService path.
    /// Automatically toggles visibility, formats capped count labels (e.g. "99+"),
    /// and disposes its subscription on OnDestroy.
    /// </summary>
    public sealed class RedDotBadgeView : MonoBehaviour
    {
        [SerializeField] private string _path;
        [SerializeField] private GameObject _badgeRoot;
        [SerializeField] private TMP_Text _countTmp;
        [SerializeField] private Text _countText;
        [SerializeField] private int _maxDisplayCount = 99;
        [SerializeField] private bool _showCountText = true;

        private IDisposable _subscription;

        public string Path => _path;
        public int CurrentCount { get; private set; }

        public void Configure(
            GameObject badgeRoot,
            Text countText = null,
            TMP_Text countTmp = null,
            int maxDisplayCount = 99,
            bool showCountText = true)
        {
            _badgeRoot = badgeRoot;
            _countText = countText;
            _countTmp = countTmp;
            _maxDisplayCount = maxDisplayCount > 0 ? maxDisplayCount : 99;
            _showCountText = showCountText;
        }

        public void Bind(IRedDotService service, string path = null)
        {
            Unbind();
            if (!string.IsNullOrWhiteSpace(path))
                _path = path.Trim();

            if (service == null || string.IsNullOrWhiteSpace(_path))
            {
                ApplyCount(0);
                return;
            }

            _subscription = service.Subscribe(_path, ApplyCount);
        }

        public void Unbind()
        {
            _subscription?.Dispose();
            _subscription = null;
        }

        private void ApplyCount(int count)
        {
            CurrentCount = count < 0 ? 0 : count;
            var visible = CurrentCount > 0;
            var target = _badgeRoot != null ? _badgeRoot : gameObject;
            if (target != null && target.activeSelf != visible)
                target.SetActive(visible);

            if (!_showCountText) return;
            var formatted = !visible
                ? string.Empty
                : (CurrentCount > _maxDisplayCount ? $"{_maxDisplayCount}+" : CurrentCount.ToString());

            if (_countTmp != null) _countTmp.text = formatted;
            if (_countText != null) _countText.text = formatted;
        }

        private void OnDestroy() => Unbind();
    }
}
#endif
