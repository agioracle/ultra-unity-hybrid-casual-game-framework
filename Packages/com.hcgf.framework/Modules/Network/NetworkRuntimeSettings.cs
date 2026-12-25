using System;

namespace HCGF.Network
{
    /// <summary>
    /// Pure-C# runtime settings for HCGF.Network (UnityHttpService).
    /// Supplied via IModuleInstallContext.GetSettingsOrDefault&lt;NetworkRuntimeSettings&gt;().
    /// </summary>
    [Serializable]
    public sealed class NetworkRuntimeSettings
    {
        public string BaseOriginUrl { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 15;
        public int MaxGetRetries { get; set; } = 2;
    }
}
