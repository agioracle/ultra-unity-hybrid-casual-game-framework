#if UNITY_EDITOR
using System;
using System.IO;
using HCGF.Tooling.Core;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// Completes Studio feature prefab creation AFTER Unity finishes compiling newly generated C# scripts.
    /// Stores pending tasks in SessionState so newly created View components are 100% compiled and attached.
    /// Resolves UnityEngine.UI / TMPro types dynamically so HCGF.Studio.Editor stays free of uGUI asmdef deps.
    /// </summary>
    [InitializeOnLoad]
    public static class StudioPostCompileHook
    {
        private const string PendingKey = "HCGF.Studio.PendingFeaturePrefabs";

        static StudioPostCompileHook()
        {
            EditorApplication.delayCall += ProcessPendingPrefabs;
        }

        public static void QueueFeaturePrefab(string featureName)
        {
            if (string.IsNullOrWhiteSpace(featureName)) return;
            var existing = SessionState.GetString(PendingKey, string.Empty);
            var next = string.IsNullOrEmpty(existing) ? featureName : existing + ";" + featureName;
            SessionState.SetString(PendingKey, next);
            AssetDatabase.Refresh();
            if (!EditorApplication.isCompiling)
                EditorApplication.delayCall += ProcessPendingPrefabs;
        }

        private static void ProcessPendingPrefabs()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            var raw = SessionState.GetString(PendingKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
                return;

            SessionState.EraseString(PendingKey);
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var names = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            var createdAny = false;

            foreach (var featureName in names)
            {
                if (TryBuildReadyPrefab(projectRoot, featureName))
                    createdAny = true;
            }

            if (createdAny)
            {
                AssetDatabase.Refresh();
                try { ProjectLockManager.GenerateAndWriteAll(projectRoot); }
                catch (Exception ex) { Debug.LogWarning($"[HCGF Studio] Lock sync skipped: {ex.Message}"); }
            }
        }

        private static bool TryBuildReadyPrefab(string projectRoot, string featureName)
        {
            var lower = featureName.ToLowerInvariant();
            var prefabDir = "Assets/Game/Resources/ui";
            Directory.CreateDirectory(Path.Combine(projectRoot, prefabDir));
            var prefabPath = $"{prefabDir}/{lower}.prefab";
            if (File.Exists(Path.Combine(projectRoot, prefabPath)))
                return false;

            var viewType = FindType($"Game.Features.{featureName}.{featureName}View");
            var go = new GameObject(featureName + "View", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            try
            {
                Component viewComp = viewType != null ? go.AddComponent(viewType) : null;
                var safeAreaType = FindType("HCGF.UI.SafeAreaFitter");
                if (safeAreaType != null) go.AddComponent(safeAreaType);

                var tmpType = FindType("TMPro.TextMeshProUGUI");
                var uguiTextType = FindType("UnityEngine.UI.Text");
                var uguiImageType = FindType("UnityEngine.UI.Image");
                var uguiButtonType = FindType("UnityEngine.UI.Button");

                var titleComp = CreateTextChild(go.transform, "Title", tmpType, uguiTextType);
                var statusComp = CreateTextChild(go.transform, "Status", tmpType, uguiTextType);
                var actionBtn = CreateButtonChild(go.transform, "ActionButton", uguiImageType, uguiButtonType);
                var closeBtn = CreateButtonChild(go.transform, "CloseButton", uguiImageType, uguiButtonType);

                if (viewComp != null)
                {
                    var so = new SerializedObject(viewComp);
                    AssignRef(so, "_titleText", titleComp);
                    AssignRef(so, "_statusText", statusComp);
                    AssignRef(so, "_actionButton", actionBtn);
                    AssignRef(so, "_closeButton", closeBtn);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                Debug.Log($"[HCGF Studio] Generated ready-to-use UI prefab at '{prefabPath}' (component attached: {viewComp != null}).");
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static Component CreateTextChild(Transform parent, string name, Type tmpType, Type uguiTextType)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            var targetType = tmpType ?? uguiTextType;
            return targetType != null ? child.AddComponent(targetType) : null;
        }

        private static Component CreateButtonChild(Transform parent, string name, Type imageType, Type buttonType)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            if (imageType != null) child.AddComponent(imageType);
            return buttonType != null ? child.AddComponent(buttonType) : null;
        }

        private static void AssignRef(SerializedObject so, string fieldName, UnityEngine.Object target)
        {
            if (target == null) return;
            var prop = so.FindProperty(fieldName);
            if (prop != null) prop.objectReferenceValue = target;
        }

        private static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName, throwOnError: false);
                if (t != null) return t;
            }
            return null;
        }
    }
}
#endif
