#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    public static class BootSceneBuilderMenu
    {
        private const string BootScenePath = "Assets/Game/Scenes/Boot.unity";

        [MenuItem("HCGF/Setup Boot Scene")]
        public static void CreateOrOpenBootScene()
        {
            if (File.Exists(BootScenePath))
            {
                var overwrite = EditorUtility.DisplayDialog(
                    "Boot.unity Already Exists",
                    $"'{BootScenePath}' already exists. Open existing scene instead, or overwrite with a clean Boot scene?",
                    "Open Existing",
                    "Overwrite Clean");
                if (overwrite)
                {
                    EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Single);
                    return;
                }
            }
            BuildBootSceneInternal();
            Debug.Log($"[HCGF Studio] Clean Boot scene generated at {BootScenePath}.");
        }

        public static void BuildBootSceneBatchmode()
        {
            BuildBootSceneInternal();
        }

        private static void BuildBootSceneInternal()
        {
            var dir = Path.GetDirectoryName(BootScenePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var bootGo = new GameObject("GameBootstrap");
            var scopeType = Type.GetType("Game.Bootstrap.GameLifetimeScope, Game.Bootstrap");
            if (scopeType != null)
                bootGo.AddComponent(scopeType);

            EditorSceneManager.SaveScene(scene, BootScenePath);

            var scenes = EditorBuildSettings.scenes
                .Where(s => !string.Equals(s.path, BootScenePath, StringComparison.Ordinal))
                .ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(BootScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("HCGF/Lock Manifests/Regenerate Lock")]
        public static void RegenerateProjectLock()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var manifest = ProjectLockManager.GenerateAndWriteAll(root);
            AssetDatabase.Refresh();
            Debug.Log($"[HCGF Studio] Regenerated ProjectSettings/HCGF/hcgf-lock.json ({manifest.ResolvedModules.Count} module(s), {manifest.ManagedGeneratedFiles.Count} managed file(s)).");
        }
    }
}
#endif
