#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HCGF.Samples.OrbitMergeFlagship.Editor
{
    public static class OrbitMergeFlagshipSceneBuilder
    {
        private const string SampleScenePath = "Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity";

        [MenuItem("HCGF/Samples/Build Flagship Sample Scene")]
        public static void BuildFlagshipScene()
        {
            var dir = Path.GetDirectoryName(SampleScenePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject("OrbitMergeFlagship");
            go.AddComponent<OrbitMergeFlagshipRunner>();
            go.AddComponent<OrbitMergeFlagshipLifetimeScope>();
            EditorSceneManager.SaveScene(scene, SampleScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HCGF Samples] Built VContainer-wired playable Flagship uGUI scene at {SampleScenePath}.");
        }
    }
}
#endif
