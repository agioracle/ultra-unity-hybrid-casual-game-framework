#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace HCGF.Runtime.Settings
{
    /// <summary>
    /// Base ScriptableObject for decentralized per-module runtime settings.
    /// Each optional module or platform adapter owns its own independent ScriptableObject asset
    /// without coupling to any other module.
    /// </summary>
    public abstract class HcgfModuleSettingsAsset : ScriptableObject
    {
        public abstract Type SettingsType { get; }
        public abstract object BuildSettings();
    }
}
#endif
