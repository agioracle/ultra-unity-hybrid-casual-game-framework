using System;
using System.Collections.Generic;
using HCGF.Contracts.Modules;

namespace HCGF.Runtime.Settings
{
    /// <summary>
    /// Pure-C#, decentralized runtime settings registry with deterministic platform-override resolution.
    /// Each optional module registers/consumes only its own POCO settings type via IModuleInstallContext,
    /// avoiding monolithic God-object ScriptableObjects while still supporting per-platform overrides.
    /// </summary>
    public sealed class RuntimeSettingsRegistry
    {
        private const HcgfPlatforms TargetPlatformMask =
            HcgfPlatforms.Editor |
            HcgfPlatforms.Android |
            HcgfPlatforms.Ios |
            HcgfPlatforms.WeChatMiniGame |
            HcgfPlatforms.DouyinMiniGame;

        private readonly struct OverrideEntry
        {
            public readonly HcgfPlatforms Platforms;
            public readonly int Priority;
            public readonly int Sequence;
            public readonly object Settings;

            public OverrideEntry(HcgfPlatforms platforms, int priority, int sequence, object settings)
            {
                Platforms = platforms;
                Priority = priority;
                Sequence = sequence;
                Settings = settings;
            }
        }

        private readonly Dictionary<Type, object> _baseSettings = new Dictionary<Type, object>();
        private readonly Dictionary<Type, List<OverrideEntry>> _overrides = new Dictionary<Type, List<OverrideEntry>>();
        private int _nextSequence;

        public int BaseCount => _baseSettings.Count;

        public RuntimeSettingsRegistry RegisterBase<TSettings>(TSettings settings) where TSettings : class
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            _baseSettings[typeof(TSettings)] = settings;
            return this;
        }

        public RuntimeSettingsRegistry RegisterBase(Type settingsType, object settings)
        {
            ValidateTypeAndValue(settingsType, settings);
            _baseSettings[settingsType] = settings;
            return this;
        }

        public RuntimeSettingsRegistry RegisterOverride<TSettings>(
            HcgfPlatforms platforms,
            TSettings settings,
            int priority = 0) where TSettings : class
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            return RegisterOverride(platforms, typeof(TSettings), settings, priority);
        }

        public RuntimeSettingsRegistry RegisterOverride(
            HcgfPlatforms platforms,
            Type settingsType,
            object settings,
            int priority = 0)
        {
            ValidateTypeAndValue(settingsType, settings);
            if (platforms == HcgfPlatforms.None)
                throw new ArgumentException("Override platforms mask must not be None.", nameof(platforms));

            if (!_overrides.TryGetValue(settingsType, out var list))
            {
                list = new List<OverrideEntry>(4);
                _overrides[settingsType] = list;
            }
            list.Add(new OverrideEntry(platforms, priority, _nextSequence++, settings));
            return this;
        }

        public bool TryGet<TSettings>(HcgfPlatforms activePlatform, out TSettings settings) where TSettings : class
        {
            if (TryGetObject(typeof(TSettings), activePlatform, out var obj) && obj is TSettings typed)
            {
                settings = typed;
                return true;
            }
            settings = null;
            return false;
        }

        public TSettings GetOrDefault<TSettings>(HcgfPlatforms activePlatform) where TSettings : class, new()
        {
            return TryGet<TSettings>(activePlatform, out var found) ? found : new TSettings();
        }

        public bool TryGetObject(Type settingsType, HcgfPlatforms activePlatform, out object settings)
        {
            if (settingsType == null)
            {
                settings = null;
                return false;
            }

            if (_overrides.TryGetValue(settingsType, out var candidates) && candidates.Count > 0)
            {
                var found = false;
                var best = default(OverrideEntry);
                var bestSpecificity = int.MinValue;

                for (var i = 0; i < candidates.Count; i++)
                {
                    var candidate = candidates[i];
                    if (!MatchesPlatform(candidate.Platforms, activePlatform)) continue;

                    var specificity = ComputeSpecificity(candidate.Platforms);
                    if (!found || IsBetterCandidate(candidate, specificity, best, bestSpecificity))
                    {
                        found = true;
                        best = candidate;
                        bestSpecificity = specificity;
                    }
                }

                if (found)
                {
                    settings = best.Settings;
                    return true;
                }
            }

            if (_baseSettings.TryGetValue(settingsType, out var baseObj))
            {
                settings = baseObj;
                return true;
            }

            settings = null;
            return false;
        }

        /// <summary>
        /// Evaluates whether an override mask applies to activePlatform:
        /// - Pure DevelopmentBuild override matches any dev build.
        /// - Target-specific mask requires target platform overlap; if combined with DevelopmentBuild
        ///   (and not HcgfPlatforms.All), also requires activePlatform to carry DevelopmentBuild.
        /// </summary>
        public static bool MatchesPlatform(HcgfPlatforms overrideMask, HcgfPlatforms activePlatform)
        {
            if (overrideMask == HcgfPlatforms.None || activePlatform == HcgfPlatforms.None)
                return false;

            var overrideTargets = overrideMask & TargetPlatformMask;
            var activeTargets = activePlatform & TargetPlatformMask;
            var overrideHasDev = (overrideMask & HcgfPlatforms.DevelopmentBuild) != 0;
            var activeIsDev = (activePlatform & HcgfPlatforms.DevelopmentBuild) != 0;

            if (overrideTargets == HcgfPlatforms.None)
                return overrideHasDev && activeIsDev;

            if ((overrideTargets & activeTargets) == HcgfPlatforms.None)
                return false;

            if (overrideHasDev && overrideMask != HcgfPlatforms.All && !activeIsDev)
                return false;

            return true;
        }

        private static int ComputeSpecificity(HcgfPlatforms mask)
        {
            var targets = (int)(mask & TargetPlatformMask);
            var hasDev = (mask & HcgfPlatforms.DevelopmentBuild) != 0;

            if (targets == 0)
                return hasDev ? 10 : 0;

            var targetBitCount = CountBits(targets);
            // Fewer target bits = more specific (e.g. Ios > NativeApp > All).
            var score = (16 - targetBitCount) * 10;
            if (hasDev && mask != HcgfPlatforms.All)
                score += 5;
            return score;
        }

        private static bool IsBetterCandidate(
            in OverrideEntry candidate,
            int candidateSpecificity,
            in OverrideEntry currentBest,
            int currentBestSpecificity)
        {
            if (candidate.Priority != currentBest.Priority)
                return candidate.Priority > currentBest.Priority;
            if (candidateSpecificity != currentBestSpecificity)
                return candidateSpecificity > currentBestSpecificity;
            return candidate.Sequence > currentBest.Sequence;
        }

        private static int CountBits(int value)
        {
            var count = 0;
            while (value != 0)
            {
                value &= value - 1;
                count++;
            }
            return count;
        }

        private static void ValidateTypeAndValue(Type settingsType, object settings)
        {
            if (settingsType == null) throw new ArgumentNullException(nameof(settingsType));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!settingsType.IsInstanceOfType(settings))
                throw new ArgumentException($"Settings instance of type '{settings.GetType().Name}' is not assignable to '{settingsType.Name}'.", nameof(settings));
        }
    }

    /// <summary>
    /// Standard IModuleInstallContext backed by RuntimeSettingsRegistry.
    /// </summary>
    public sealed class RuntimeModuleInstallContext : IModuleInstallContext
    {
        private readonly RuntimeSettingsRegistry _registry;

        public HcgfPlatforms ActivePlatform { get; }
        public bool IsDevelopmentBuild { get; }

        private static HcgfPlatforms ResolveActivePlatform()
        {
            HcgfPlatforms mask;
#if UNITY_EDITOR
            mask = HcgfPlatforms.Editor;
#elif WECHAT_MINIGAME
            mask = HcgfPlatforms.WeChatMiniGame;
#elif DOUYIN_MINIGAME
            mask = HcgfPlatforms.DouyinMiniGame;
#elif UNITY_IOS
            mask = HcgfPlatforms.Ios;
#else
            mask = HcgfPlatforms.Android;
#endif
#if DEVELOPMENT_BUILD
            mask |= HcgfPlatforms.DevelopmentBuild;
#endif
            return mask;
        }

        private static bool ResolveIsDevelopmentBuild()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }

        public static RuntimeModuleInstallContext ForCurrentPlayer(RuntimeSettingsRegistry settings)
            => new RuntimeModuleInstallContext(ResolveActivePlatform(), ResolveIsDevelopmentBuild(), settings);

        public RuntimeModuleInstallContext(
            HcgfPlatforms activePlatform,
            bool isDevelopmentBuild,
            RuntimeSettingsRegistry registry = null)
        {
            ActivePlatform = activePlatform;
            IsDevelopmentBuild = isDevelopmentBuild;
            _registry = registry ?? new RuntimeSettingsRegistry();
        }

        public TSettings GetSettingsOrDefault<TSettings>() where TSettings : class, new()
            => _registry.GetOrDefault<TSettings>(ActivePlatform);
    }
}
