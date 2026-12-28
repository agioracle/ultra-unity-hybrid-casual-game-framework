#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Runtime.Settings;
using UnityEngine;

namespace HCGF.UI
{
    [CreateAssetMenu(menuName = "HCGF/Settings/UI Settings", fileName = "UISettings")]
    public sealed class UISettingsAsset : HcgfModuleSettingsAsset
    {
        public Vector2 referenceResolution = new Vector2(1080f, 1920f);

        [Tooltip("Keep the full reference resolution visible at any aspect ratio. Overrides match ratio.")]
        public bool expandToFit;

        [Range(0f, 1f)]
        [Tooltip("0 = match width (portrait), 1 = match height (landscape).")]
        public float matchWidthOrHeight = 0f;

        public override Type SettingsType => typeof(UIRuntimeSettings);

        public override object BuildSettings() => new UIRuntimeSettings
        {
            ReferenceWidth = referenceResolution.x > 0f ? referenceResolution.x : 1080f,
            ReferenceHeight = referenceResolution.y > 0f ? referenceResolution.y : 1920f,
            ExpandToFit = expandToFit,
            MatchWidthOrHeight = Mathf.Clamp01(matchWidthOrHeight)
        };
    }
}
#endif
