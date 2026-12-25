#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Contracts.Modules;
using UnityEngine;

namespace HCGF.Runtime.Settings
{
    [Serializable]
    public struct PlatformSettingsOverrideEntry
    {
        public HcgfPlatforms platforms;
        public int priority;
        public HcgfModuleSettingsAsset settings;
    }

    /// <summary>
    /// Composable runtime profile ScriptableObject referenced by GameLifetimeScope.
    /// Aggregates base per-module settings assets plus optional per-platform overrides
    /// without creating any compile-time dependency on optional modules.
    /// </summary>
    [CreateAssetMenu(menuName = "HCGF/Runtime Profile", fileName = "HcgfRuntimeProfile")]
    public sealed class HcgfRuntimeProfileAsset : ScriptableObject
    {
        [SerializeField] private HcgfModuleSettingsAsset[] _baseSettings = Array.Empty<HcgfModuleSettingsAsset>();
        [SerializeField] private PlatformSettingsOverrideEntry[] _platformOverrides = Array.Empty<PlatformSettingsOverrideEntry>();

        public void Configure(
            HcgfModuleSettingsAsset[] baseSettings,
            PlatformSettingsOverrideEntry[] platformOverrides = null)
        {
            _baseSettings = baseSettings ?? Array.Empty<HcgfModuleSettingsAsset>();
            _platformOverrides = platformOverrides ?? Array.Empty<PlatformSettingsOverrideEntry>();
        }

        public RuntimeSettingsRegistry BuildRegistry()
        {
            var registry = new RuntimeSettingsRegistry();

            if (_baseSettings != null)
            {
                for (var i = 0; i < _baseSettings.Length; i++)
                {
                    var asset = _baseSettings[i];
                    if (asset == null) continue;
                    var built = asset.BuildSettings();
                    if (built != null)
                        registry.RegisterBase(asset.SettingsType, built);
                }
            }

            if (_platformOverrides != null)
            {
                for (var i = 0; i < _platformOverrides.Length; i++)
                {
                    var entry = _platformOverrides[i];
                    if (entry.settings == null || entry.platforms == HcgfPlatforms.None) continue;
                    var built = entry.settings.BuildSettings();
                    if (built != null)
                        registry.RegisterOverride(entry.platforms, entry.settings.SettingsType, built, entry.priority);
                }
            }

            return registry;
        }
    }
}
#endif
