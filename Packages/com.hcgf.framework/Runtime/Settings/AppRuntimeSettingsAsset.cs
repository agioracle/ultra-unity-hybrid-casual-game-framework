#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace HCGF.Runtime.Settings
{
    /// <summary>
    /// Modular ScriptableObject asset configuring AppRuntimeSettings (GameId, FPS, screen sleep, initial scene).
    /// </summary>
    [CreateAssetMenu(menuName = "HCGF/Settings/App Runtime Settings", fileName = "AppRuntimeSettings")]
    public sealed class AppRuntimeSettingsAsset : HcgfModuleSettingsAsset
    {
        [Tooltip("Stable save namespace. Set once per game before launch.")]
        public string gameId = "com.studio.ultra";

        [Tooltip("0 keeps platform default; otherwise clamped to 30..120.")]
        [Range(0, 120)] public int targetFrameRate = 60;

        public bool keepScreenOn = true;
        public string initialScene = string.Empty;
        public string defaultLanguage = string.Empty;

        public override Type SettingsType => typeof(AppRuntimeSettings);

        public override object BuildSettings() => new AppRuntimeSettings
        {
            GameId = string.IsNullOrWhiteSpace(gameId) ? "com.studio.ultra" : gameId.Trim(),
            TargetFrameRate = targetFrameRate,
            KeepScreenOn = keepScreenOn,
            InitialScene = initialScene ?? string.Empty,
            DefaultLanguage = defaultLanguage ?? string.Empty
        };
    }
}
#endif
