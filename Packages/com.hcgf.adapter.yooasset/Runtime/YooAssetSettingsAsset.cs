#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Runtime.Settings;
using UnityEngine;

namespace HCGF.Adapter.YooAsset
{
    [CreateAssetMenu(menuName = "HCGF/Settings/YooAsset Settings", fileName = "YooAssetSettings")]
    public sealed class YooAssetSettingsAsset : HcgfModuleSettingsAsset
    {
        public string packageName = "DefaultPackage";
        public bool useRemoteCdn;
        public string remoteBaseUrl = string.Empty;
        public string fallbackBaseUrl = string.Empty;
        public string[] bootPreloadTags = Array.Empty<string>();
        [Range(1, 16)] public int maxConcurrentDownloads = 4;
        [Range(0, 5)] public int downloadRetryCount = 2;

        public override Type SettingsType => typeof(YooAssetRuntimeSettings);

        public override object BuildSettings() => new YooAssetRuntimeSettings
        {
            PackageName = string.IsNullOrWhiteSpace(packageName) ? "DefaultPackage" : packageName.Trim(),
            UseRemoteCdn = useRemoteCdn,
            RemoteBaseUrl = remoteBaseUrl?.Trim() ?? string.Empty,
            FallbackBaseUrl = fallbackBaseUrl?.Trim() ?? string.Empty,
            BootPreloadTags = bootPreloadTags != null ? (string[])bootPreloadTags.Clone() : Array.Empty<string>(),
            MaxConcurrentDownloads = Math.Max(1, maxConcurrentDownloads),
            DownloadRetryCount = Math.Max(0, downloadRetryCount)
        };
    }
}
#endif
