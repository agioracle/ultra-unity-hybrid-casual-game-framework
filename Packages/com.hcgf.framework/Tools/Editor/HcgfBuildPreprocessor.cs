#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HCGF.Tooling.Core.Doctor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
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

            // CLI cannot establish SDK define constraints. For the current Unity
            // project only, consult the actual Player assembly graph for this target.
            string channel = null;
            string[] references = null;
            if (releaseMode && target == EditorUserBuildSettings.activeBuildTarget &&
                Path.GetFullPath(projectRoot) == Path.GetFullPath(Path.Combine(Application.dataPath, "..")))
            {
                var bootstrap = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                    .FirstOrDefault(a => a.name == "Game.Bootstrap");
                if (bootstrap != null)
                {
                    if (target == BuildTarget.Android) channel = "Android";
                    if (target == BuildTarget.iOS) channel = "iOS";
                    if (target == BuildTarget.WebGL)
                    {
                        var wx = bootstrap.defines.Contains("WECHAT_MINIGAME");
                        var tt = bootstrap.defines.Contains("DOUYIN_MINIGAME");
                        if (wx != tt) channel = wx ? "WeChatMiniGame" : "DouyinMiniGame";
                    }
                    references = bootstrap.assemblyReferences.Select(a => a.name).ToArray();
                }
            }
            var doctor = ProjectDoctorEngine.RunAll(projectRoot, releaseMode, channel, references);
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
            var assets = new DirectoryInfo(Path.Combine(projectRoot, "Assets"));
            if (!assets.Exists) return;

            long totalBytes = 0;
            Visit(assets, false);
            if (totalBytes > MiniGameResourcesBudgetBytes)
            {
                result.Errors.Add(
                    $"[MiniGameAssets] Resources under Assets contain {totalBytes} source bytes (limit {MiniGameResourcesBudgetBytes}). Move large assets to remote YooAsset bundles.");
            }

            // Count each file once, even if a Resources folder contains another Resources folder.
            void Visit(DirectoryInfo directory, bool inResources)
            {
                foreach (var child in directory.EnumerateFileSystemInfos())
                {
                    var name = child.Name;
                    if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith("~", StringComparison.Ordinal))
                        continue;
                    if (child is DirectoryInfo folder)
                    {
                        if (!name.Equals("Editor", StringComparison.OrdinalIgnoreCase))
                            Visit(folder, inResources || name.Equals("Resources", StringComparison.OrdinalIgnoreCase));
                        continue;
                    }

                    var file = (FileInfo)child;
                    if (file.Extension.Equals(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    if (inResources) totalBytes += file.Length;
                    CheckOversizedFont(projectRoot, file.FullName, file.Length, result);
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
