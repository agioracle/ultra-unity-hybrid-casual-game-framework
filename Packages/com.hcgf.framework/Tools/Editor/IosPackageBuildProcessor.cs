#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HCGF.Tooling.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// iOS Xcode export postprocessor that idempotently injects App Tracking Transparency
    /// (NSUserTrackingUsageDescription) and SKAdNetworkItems into Info.plist using pure XML
    /// manipulation (zero dependency on optional UnityEditor.iOS.Xcode assembly so builds on
    /// non-iOS Editor installations compile cleanly).
    /// </summary>
    public sealed class IosPackageBuildProcessor : IPostprocessBuildWithReport
    {
        public const string DefaultAttUsageDescription =
            "This identifier will be used to deliver personalized ads and measure campaign performance.";

        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS) return;

            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var plistPath = Path.Combine(report.summary.outputPath, "Info.plist");
            if (!File.Exists(plistPath))
            {
                Debug.LogWarning($"[HCGF iOS Postprocess] Info.plist not found at '{plistPath}'.");
                return;
            }

            var (attDesc, skAdIds) = LoadIosProfileConfig(projectRoot);
            var changed = ApplyInfoPlistPatch(plistPath, attDesc, skAdIds);
            if (changed)
                Debug.Log($"[HCGF iOS Postprocess] Patched Info.plist (ATT + {skAdIds.Count} SKAdNetwork IDs).");

            var privacyManifest = Path.Combine(projectRoot, "Assets", "Plugins", "iOS", "PrivacyInfo.xcprivacy");
            if (!File.Exists(privacyManifest))
            {
                var isRelease = (report.summary.options & BuildOptions.Development) == 0;
                const string msg = "[HCGF iOS Postprocess] Assets/Plugins/iOS/PrivacyInfo.xcprivacy not found. Bundle an Apple Privacy Manifest before App Store Release submission.";
                if (isRelease)
                    throw new BuildFailedException(msg);
                Debug.LogWarning(msg);
            }
        }

        public static (string AttDescription, List<string> SkAdNetworkIds) LoadIosProfileConfig(string projectRoot)
        {
            var att = DefaultAttUsageDescription;
            var skIds = new List<string>();
            var profilePath = Path.Combine(projectRoot, "Assets", "Settings", "Platforms", "iOS.profile.json");
            if (!File.Exists(profilePath)) return (att, skIds);

            var obj = ToolingJson.ParseObject(File.ReadAllText(profilePath));
            var configuredAtt = ToolingJson.GetString(obj, "attUsageDescription", string.Empty);
            if (!string.IsNullOrWhiteSpace(configuredAtt))
                att = configuredAtt;

            foreach (var id in ToolingJson.GetStringArray(obj, "skAdNetworkIds"))
            {
                if (!string.IsNullOrWhiteSpace(id))
                    skIds.Add(id.Trim());
            }
            return (att, skIds);
        }

        /// <summary>
        /// Idempotently merges NSUserTrackingUsageDescription and SKAdNetworkItems into an Apple XML Info.plist.
        /// Returns true if any entry was added or updated.
        /// </summary>
        public static bool ApplyInfoPlistPatch(
            string plistPath,
            string attUsageDescription,
            IReadOnlyList<string> skAdNetworkIds)
        {
            if (string.IsNullOrWhiteSpace(plistPath) || !File.Exists(plistPath))
                throw new FileNotFoundException("Info.plist not found.", plistPath);

            var doc = XDocument.Load(plistPath, LoadOptions.PreserveWhitespace);
            var rootDict = doc.Root?.Element("dict");
            if (rootDict == null)
                throw new InvalidDataException("Invalid Info.plist structure: missing root <dict>.");

            var changed = false;

            if (!string.IsNullOrWhiteSpace(attUsageDescription))
            {
                var existingAtt = FindDictValue(rootDict, "NSUserTrackingUsageDescription");
                if (existingAtt == null)
                {
                    rootDict.Add(new XElement("key", "NSUserTrackingUsageDescription"));
                    rootDict.Add(new XElement("string", attUsageDescription));
                    changed = true;
                }
                else if (string.IsNullOrWhiteSpace(existingAtt.Value))
                {
                    existingAtt.Value = attUsageDescription;
                    changed = true;
                }
            }

            if (skAdNetworkIds != null && skAdNetworkIds.Count > 0)
            {
                var arrayElem = FindDictValue(rootDict, "SKAdNetworkItems");
                if (arrayElem == null || arrayElem.Name.LocalName != "array")
                {
                    arrayElem = new XElement("array");
                    rootDict.Add(new XElement("key", "SKAdNetworkItems"));
                    rootDict.Add(arrayElem);
                    changed = true;
                }

                var existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var dict in arrayElem.Elements("dict"))
                {
                    var idElem = FindDictValue(dict, "SKAdNetworkIdentifier");
                    if (idElem != null && !string.IsNullOrWhiteSpace(idElem.Value))
                        existingIds.Add(idElem.Value.Trim());
                }

                for (var i = 0; i < skAdNetworkIds.Count; i++)
                {
                    var id = skAdNetworkIds[i]?.Trim();
                    if (string.IsNullOrEmpty(id) || !existingIds.Add(id)) continue;

                    arrayElem.Add(new XElement("dict",
                        new XElement("key", "SKAdNetworkIdentifier"),
                        new XElement("string", id)));
                    changed = true;
                }
            }

            if (changed)
                doc.Save(plistPath);

            return changed;
        }

        private static XElement FindDictValue(XElement dict, string keyName)
        {
            var elements = dict.Elements().ToList();
            for (var i = 0; i < elements.Count - 1; i++)
            {
                if (elements[i].Name.LocalName == "key" &&
                    string.Equals(elements[i].Value, keyName, StringComparison.Ordinal))
                {
                    return elements[i + 1];
                }
            }
            return null;
        }
    }
}
#endif
