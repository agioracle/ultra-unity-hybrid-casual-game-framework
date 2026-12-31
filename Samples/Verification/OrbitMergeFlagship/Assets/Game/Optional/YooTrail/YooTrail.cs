using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Player;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Bootstrap;
using HCGF.Runtime.Lifecycle;
using HCGF.Adapter.YooAsset;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;
using Collector = YooAsset.Editor.AssetBundleCollectorSettingData;

namespace Game.YooTrail
{
    [InitializeOnLoad]
    internal static class YooTrail
    {
        private const string Menu = "HCGF/Orbit Merge/Use YooAsset for Trail";
        private const string Package = "OrbitTrailDemo";
        private const string Marker = "Assets/Game/Resources/OrbitTrailMarker.prefab";
        private const string Scene = "Assets/Game/Scenes/OrbitTrail.unity";
        private const string Tag = "trail";

        private const string BuildMenu = "HCGF/Orbit Merge/Build and use offline Trail bundles";
        private const string ServerMenu = "HCGF/Orbit Merge/Connect Trail to local server";

        [MenuItem(ServerMenu, true)]
        private static bool ValidateServer() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(ServerMenu)]
        private static void Connect() => EditorWindow.GetWindow<TrailServerWindow>(true, "Trail download");

        internal static void UseServer(int port)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || port < 1 || port > ushort.MaxValue)
                throw new InvalidOperationException("Choose a loopback port outside Play mode.");
            SessionState.SetInt(ServerMenu, port);
            SessionState.SetBool(Menu, true);
            SessionState.SetBool(BuildMenu, false);
            TrailContent.Create = Create;
        }

        private static string RemoteUrl
        {
            get
            {
                var port = SessionState.GetInt(ServerMenu, 0);
                if (port == 0 && !int.TryParse(Environment.GetEnvironmentVariable("HCGF_TRAIL_PORT"), out port)) return null;
                if (port < 1 || port > ushort.MaxValue) return null;
                return "http://127.0.0.1:" + port;
            }
        }
        private static bool Offline => RemoteUrl == null && (SessionState.GetBool(BuildMenu, false) ||
            Environment.GetEnvironmentVariable("HCGF_YOOASSET_OFFLINE") == "1");
        private static string Output => Path.GetFullPath("Library/OrbitTrailBundles/" + EditorUserBuildSettings.activeBuildTarget);
        private static string OfflineRoot => Output + "/BuiltIn/" + Package;

        private static AssetBundleCollectorPackage Collect()
        {
            if (Collector.Setting.Packages.Exists(p => p.PackageName == Package))
                throw new InvalidOperationException("OrbitTrailDemo is reserved for this demonstration.");
            var package = Collector.CreatePackage(Package);
            try
            {
                var group = Collector.CreateGroup(package, "Trail");
                foreach (string path in new[] { Marker, Scene })
                {
                    Collector.CreateCollector(group, new AssetBundleCollector
                    {
                        CollectPath = path,
                        CollectorGUID = AssetDatabase.AssetPathToGUID(path),
                        PackRuleName = nameof(PackSeparately),
                        AssetTags = Tag
                    });
                }
                return package;
            }
            catch
            {
                Collector.RemovePackage(package);
                throw;
            }
        }

        // Scope DevelopmentBuild to the bundle type database. Do not change player settings.
        private sealed class CompileTrailBundles : YooAsset.Editor.IBuildTask
        {
            public void Run(YooAsset.Editor.BuildContext context)
            {
                var build = (ScriptableBuildParameters)context.GetContextObject<BuildParametersContext>().Parameters;
                var options = build.GetBundleBuildParameters();
                options.ScriptOptions |= ScriptCompilationOptions.DevelopmentBuild;
                var map = context.GetContextObject<BuildMapContext>();
                var input = new BundleBuildContent(map.GetPipelineBuilds(false));
                var result = ContentPipeline.BuildAssetBundles(options, input, out var bundles, UnityEditor.Build.Pipeline.Tasks.SBPBuildTasks.Create(null, null));
                if (result < 0) throw new InvalidOperationException("Trail SBP failed: " + result);
                context.SetContextObject(new TaskBuilding_SBP.BuildResultContext { Results = bundles });
            }
        }

        [MenuItem(BuildMenu, true)]
        private static bool ValidateBuild() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(BuildMenu)]
        public static void BuildOffline()
        {
            var package = Collect();
            try
            {
                var args = new ScriptableBuildParameters
                {
                    BuildOutputRoot = Output + "/Build",
                    BuildinFileRoot = Output + "/BuiltIn",
                    BuildPipeline = EBuildPipeline.ScriptableBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle,
                    BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                    PackageName = Package,
                    PackageVersion = Guid.NewGuid().ToString("N"),
                    EnableSharePackRule = true,
                    VerifyBuildingResult = true,
                    WriteLinkXML = false,
                    FileNameStyle = EFileNameStyle.BundleName_HashName,
                    CompressOption = ECompressOption.LZ4,
                    BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll
                };
                var tasks = new List<YooAsset.Editor.IBuildTask>
                {
                    new TaskPrepare_SBP(), new TaskGetBuildMap_SBP(), new CompileTrailBundles(),
                    new TaskVerifyBuildResult_SBP(), new TaskEncryption_SBP(), new TaskUpdateBundleInfo_SBP(),
                    new TaskCreateManifest_SBP(), new TaskCreateReport_SBP(), new TaskCreatePackage_SBP(),
                    new TaskCopyBuildinFiles_SBP(), new TaskCreateCatalog_SBP()
                };
                var result = new YooAsset.Editor.AssetBundleBuilder().Run(args, tasks, true);
                if (!result.Success) throw new InvalidOperationException(result.ErrorInfo);
                var files = Directory.GetFiles(OfflineRoot, "*.bundle");
                if (files.Length < 2) throw new InvalidOperationException("Trail requires separate scene and prefab bundles.");
                File.WriteAllLines(Output + "/trail-files.txt", Array.ConvertAll(files, path => Path.GetFileName(path)));
                SessionState.SetBool(Menu, true);
                SessionState.SetInt(ServerMenu, 0);
                SessionState.SetBool(BuildMenu, true);
                TrailContent.Create = Create;
                Debug.Log("[OrbitMerge] Offline Trail built at " + OfflineRoot);
            }
            finally { Collector.RemovePackage(package); }
        }

        static YooTrail()
        {
            if (RemoteUrl != null || SessionState.GetBool(Menu, false) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HCGF_YOOASSET_SOURCE")))
                TrailContent.Create = Create;
        }

        [MenuItem(Menu)]
        private static void Toggle()
        {
            bool enabled = TrailContent.Create == null;
            SessionState.SetInt(ServerMenu, 0);
            SessionState.SetBool(BuildMenu, false);
            SessionState.SetBool(Menu, enabled);
            TrailContent.Create = enabled ? (Func<LifecycleScopeRegistry, TrailContent>)Create : null;
        }

        [MenuItem(Menu, true)]
        private static bool Validate()
        {
            UnityEditor.Menu.SetChecked(Menu, TrailContent.Create != null);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        private static TrailContent Create(LifecycleScopeRegistry scopes)
        {
            var assets = new YooAssetService(Package);
            return new TrailContent
            {
                Assets = assets,
                Scenes = new YooSceneService(scopes, Package),
                LeaseCount = () => assets.ActiveLeaseCount,
                Marker = Marker,
                Prepare = ct => PrepareAsync(assets, ct)
            };
        }

        private static async UniTask PrepareAsync(YooAssetService assets, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Offline)
            {
                string index = Output + "/trail-files.txt";
                if (!File.Exists(index)) throw new FileNotFoundException("Build Trail bundles first.");
                foreach (string name in File.ReadAllLines(index))
                {
                    if (Path.GetFileName(name) != name || !File.Exists(Path.Combine(OfflineRoot, name)))
                        throw new FileNotFoundException("Trail bundle missing. Restore and retry.");
                }
            }
            // A cancelled boot can leave a package without an active manifest.
            // A package object by itself must not be treated as a loaded asset.
            if (!assets.ContainsAddress(Marker))
            {
                bool offline = Offline;
                var settings = new YooAssetRuntimeSettings
                {
                    PackageName = Package, SetAsDefaultPackage = false,
                    EditorOfflinePackageRoot = offline ? OfflineRoot : string.Empty,
                    EditorRemoteCacheRoot = RemoteUrl == null ? string.Empty : Output + "/Cache/" + Package,
                    UseRemoteCdn = RemoteUrl != null,
                    RemoteBaseUrl = RemoteUrl == null ? "" : RemoteUrl + "/primary",
                    FallbackBaseUrl = RemoteUrl == null ? "" : RemoteUrl + "/backup"
                };
                var boot = new YooAssetBootStep(settings);
                if (offline || RemoteUrl != null)
                {
                    await boot.ExecuteAsync(ct);
                }
                else
                {
                    var package = Collect();
                    try { await boot.ExecuteAsync(ct); }
                    finally { Collector.RemovePackage(package); }
                }
            }

            if (!assets.ContainsAddress(Marker) || !assets.ContainsAddress(Scene) ||
                YooAssets.GetPackage(Package).GetAssetInfos(Tag).Length != 2)
                throw new InvalidOperationException("Missing Trail assets in YooAsset manifest.");
            var pkg = YooAssets.GetPackage(Package);
            bool needsScene = RemoteUrl != null && pkg.IsNeedDownloadFromRemote(Scene);
            bool needsMarker = RemoteUrl != null && pkg.IsNeedDownloadFromRemote(Marker);
            try { await assets.PreloadGroupAsync(Tag, ct); }
            catch (InvalidOperationException ex) when (RemoteUrl != null)
            {
                // Keep transport details in the exception chain, away from player-facing text.
                throw new IOException("Trail download failed. Tap Load to retry.", ex);
            }
            if (RemoteUrl != null)
            {
                if (pkg.IsNeedDownloadFromRemote(Scene) || pkg.IsNeedDownloadFromRemote(Marker))
                    throw new InvalidOperationException("Trail preload incomplete.");
                string state = needsScene && needsMarker ? "two bundles cached" :
                    needsScene || needsMarker ? "one bundle restored" : "cache reused";
                Debug.Log("[OrbitMerge] Remote Trail " + state);
            }
            Debug.Log("[OrbitMerge] YooAsset Trail manifest ready: 2 tagged assets");
        }
    }
}
