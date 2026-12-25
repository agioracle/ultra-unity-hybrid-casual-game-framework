using System;

namespace HCGF.Adapter.YooAsset
{
    /// <summary>
    /// Pure-C# runtime settings for YooAsset package initialization, CDN routing, and download policy.
    /// </summary>
    [Serializable]
    public sealed class YooAssetRuntimeSettings
    {
        public string PackageName { get; set; } = "DefaultPackage";
        public bool UseRemoteCdn { get; set; }
        public string RemoteBaseUrl { get; set; } = string.Empty;
        public string FallbackBaseUrl { get; set; } = string.Empty;
        public string[] BootPreloadTags { get; set; } = Array.Empty<string>();
        public int MaxConcurrentDownloads { get; set; } = 4;
        public int DownloadRetryCount { get; set; } = 2;
    }
}
