using System;

namespace HCGF.Runtime.Settings
{
    /// <summary>
    /// Core application runtime settings (save namespace GameId, frame rate, screen sleep policy,
    /// initial scene, and default language). Pure C# POCO usable in headless tests and Unity runtime alike.
    /// </summary>
    [Serializable]
    public sealed class AppRuntimeSettings
    {
        public string GameId { get; set; } = "com.studio.ultra";

        /// <summary>Target FPS (30..120). Set 0 to preserve platform default.</summary>
        public int TargetFrameRate { get; set; } = 60;

        public bool KeepScreenOn { get; set; } = true;
        public string InitialScene { get; set; } = string.Empty;
        public string DefaultLanguage { get; set; } = string.Empty;

        public int ClampTargetFrameRate()
        {
            if (TargetFrameRate <= 0) return 0;
            if (TargetFrameRate < 30) return 30;
            if (TargetFrameRate > 120) return 120;
            return TargetFrameRate;
        }
    }
}
