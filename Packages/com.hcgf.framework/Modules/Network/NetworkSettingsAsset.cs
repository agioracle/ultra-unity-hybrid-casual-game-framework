#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Runtime.Settings;
using UnityEngine;

namespace HCGF.Network
{
    [CreateAssetMenu(menuName = "HCGF/Settings/Network Settings", fileName = "NetworkSettings")]
    public sealed class NetworkSettingsAsset : HcgfModuleSettingsAsset
    {
        [Tooltip("Base BFF origin URL, e.g. https://api.example.com")]
        public string baseOriginUrl = string.Empty;

        [Range(1, 60)] public int timeoutSeconds = 15;
        [Range(0, 5)] public int maxGetRetries = 2;

        public override Type SettingsType => typeof(NetworkRuntimeSettings);

        public override object BuildSettings() => new NetworkRuntimeSettings
        {
            BaseOriginUrl = baseOriginUrl?.Trim() ?? string.Empty,
            TimeoutSeconds = Math.Max(1, timeoutSeconds),
            MaxGetRetries = Math.Max(0, maxGetRetries)
        };
    }
}
#endif
