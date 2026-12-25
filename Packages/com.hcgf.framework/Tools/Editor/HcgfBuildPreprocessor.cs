#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HCGF.Tooling.Core.Doctor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    public sealed class BuildPreflightResult
    {
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public bool Passed => Errors.Count == 0;
    }

    /// <summary>
    /// Unity Build Pipeline preprocessor enforcing 10-Dimension Project Doctor checks
    /// and MiniGame/WebGL asset budgets (4 MB Resources main-package cap and CJK font size checks).
    /// Blocks Release builds on errors via BuildFailedException; logs diagnostics in Development builds.
    /// </summary>
    public sealed class HcgfBuildPreprocessor : IPreprocessBuildWithReport
    {
        private const long MiniGameResourcesBudgetBytes = 4L * 1024L * 1024L;
        private const long FontWarningBytes = 2L * 1024L * 1024L;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var isDevelopment = (report.summary.options & BuildOptions.Development) != 0;
            var releaseMode = !isDevelopment;

            var result = ValidateBuild(projectRoot, report.summary.platform, releaseMode);

            for (var i = 0; i < result.Warnings.Count; i++)
                Debug.LogWarning($"[HCGF BuildPreflight] {result.Warnings[i]}");

            if (!result.Passed)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"[HCGF BuildPreflight] Found {result.Errors.Count} blocking issue(s) for {report.summary.platform} (release={releaseMode}):");
                for (var i = 0; i < result.Errors.Count; i++)
                    sb.AppendLine($"  - {result.Errors[i]}");

                if (releaseMode)
                    throw new BuildFailedException(sb.ToString());

                Debug.LogWarning(sb.ToString());
            }
        }

        public static List<string> ValidateProjectForBuild(string projectRoot, bool isDevelopmentBuild)
        {
            var res = ValidateBuild(projectRoot, EditorUserBuildSettings.activeBuildTarget, releaseMode: !isDevelopmentBuild);
            return res.Errors;
        }

        public static BuildPreflightResult ValidateBuild(string projectRoot, BuildTarget target, bool releaseMode)
        {
            var result = new BuildPreflightResult();
            if (string.IsNullOrWhiteSpace(projectRoot) || !Directory.Exists(projectRoot))
            {
                result.Errors.Add($"Invalid project root: '{projectRoot}'.");
                return result;
            }

            var doctor = ProjectDoctorEngine.RunAll(projectRoot, releaseMode);
            for (var i = 0; i < doctor.Findings.Count; i++)
            {
                var f = doctor.Findings[i];
                var msg = $"[{f.Dimension}] {f.Location}: {f.Cause} (Fix: {f.FixHint})";
                if (f.Severity == DoctorSeverity.Error)
                    result.Errors.Add(msg);
                else if (f.Severity == DoctorSeverity.Warning)
                    result.Warnings.Add(msg);
            }

            if (target == BuildTarget.WebGL)
                ValidateMiniGameAssets(projectRoot, result);

            return result;
        }

        private static void ValidateMiniGameAssets(string projectRoot, BuildPreflightResult result)
        {
            var resourcesDir = Path.Combine(projectRoot, "Assets", "Resources");
            if (Directory.Exists(resourcesDir))
            {
                long totalBytes = 0;
                foreach (var file in Directory.GetFiles(resourcesDir, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    var len = new FileInfo(file).Length;
                    totalBytes += len;
                    CheckOversizedFont(projectRoot, file, len, result);
                }

                if (totalBytes > MiniGameResourcesBudgetBytes)
                {
                    var mb = totalBytes / (1024.0 * 1024.0);
                    result.Errors.Add(
                        $"[MiniGameAssets] Assets/Resources total size ({mb:F2} MB) exceeds 4.00 MB MiniGame main-package budget. Move large assets to remote YooAsset bundles.");
                }
            }

            var assetsDir = Path.Combine(projectRoot, "Assets");
            if (Directory.Exists(assetsDir))
            {
                foreach (var ext in new[] { "*.ttf", "*.otf" })
                {
                    foreach (var fontFile in Directory.GetFiles(assetsDir, ext, SearchOption.AllDirectories))
                    {
                        if (fontFile.IndexOf(Path.DirectorySeparatorChar + "Resources" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                            continue;
                        var len = new FileInfo(fontFile).Length;
                        CheckOversizedFont(projectRoot, fontFile, len, result);
                    }
                }
            }
        }

        private static void CheckOversizedFont(string projectRoot, string filePath, long byteLength, BuildPreflightResult result)
        {
            var ext = Path.GetExtension(filePath);
            if (!string.Equals(ext, ".ttf", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".otf", StringComparison.OrdinalIgnoreCase))
                return;

            if (byteLength > FontWarningBytes)
            {
                var rel = filePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase)
                    ? filePath.Substring(projectRoot.Length).TrimStart(Path.DirectorySeparatorChar, '/')
                    : filePath;
                var mb = byteLength / (1024.0 * 1024.0);
                result.Warnings.Add(
                    $"[MiniGameAssets] Font '{rel}' is {mb:F2} MB (> 2 MB). Subset CJK glyphs or stream via remote CDN for WebGL/MiniGame targets.");
            }
        }
    }
}
#endif
