#if UNITY_EDITOR
using System.IO;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Editor
{
    public static class OrbitMergeSceneBuilder
    {
        public const string ScenePath = "Assets/Game/Scenes/OrbitMergeFlagship.unity";

        [MenuItem("HCGF/Sample/Build OrbitMergeFlagship Scene")]
        public static void BuildScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // EventSystem
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            // Canvas + UIRoot + SafeAreaFitter
            var canvasGo = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UIRoot));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            var uiRoot = canvasGo.GetComponent<UIRoot>();

            var safeGo = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(canvasGo.transform, false);
            var safeRt = safeGo.GetComponent<RectTransform>();
            safeRt.anchorMin = Vector2.zero;
            safeRt.anchorMax = Vector2.one;
            safeRt.offsetMin = Vector2.zero;
            safeRt.offsetMax = Vector2.zero;

            // HUD View (uGUI + TextMeshPro)
            var hudGo = new GameObject("OrbitMergeHudView", typeof(RectTransform), typeof(CanvasGroup), typeof(OrbitMergeHudViewBehaviour));
            hudGo.transform.SetParent(safeGo.transform, false);
            var hudRt = hudGo.GetComponent<RectTransform>();
            hudRt.anchorMin = Vector2.zero;
            hudRt.anchorMax = Vector2.one;
            hudRt.offsetMin = Vector2.zero;
            hudRt.offsetMax = Vector2.zero;
            var hudView = hudGo.GetComponent<OrbitMergeHudViewBehaviour>();

            var header = CreateTmp(hudGo.transform, "HeaderLabel", "Orbit Merge", new Vector2(0, 760), new Vector2(960, 80), 42);
            var stats = CreateTmp(hudGo.transform, "StatsLabel", "Loading...", new Vector2(0, 660), new Vector2(960, 80), 28);
            var status = CreateTmp(hudGo.transform, "StatusLabel", "Ready", new Vector2(0, -760), new Vector2(960, 80), 28);

            var cells = new TMP_Text[16];
            for (var i = 0; i < 16; i++)
            {
                var x = (i % 4 - 1.5f) * 180f;
                var y = (1.5f - i / 4) * 180f + 160f;
                cells[i] = CreateTmp(hudGo.transform, "Cell_" + i, ".", new Vector2(x, y), new Vector2(160, 160), 36);
            }

            var mergeBtn = CreateButton(hudGo.transform, "BtnMerge", "Merge Pair", new Vector2(-260, -280));
            var undoBtn = CreateButton(hudGo.transform, "BtnUndo", "Undo (Rewind)", new Vector2(260, -280));
            var consentBtn = CreateButton(hudGo.transform, "BtnConsent", "Grant Consent", new Vector2(-260, -400));
            var rvBtn = CreateButton(hudGo.transform, "BtnRewardedAd", "Watch Rewarded Ad", new Vector2(260, -400));
            var interBtn = CreateButton(hudGo.transform, "BtnInterstitial", "Show Interstitial", new Vector2(-260, -520));
            var buyBtn = CreateButton(hudGo.transform, "BtnBuyNoAds", "Buy No-Ads Pack", new Vector2(260, -520));
            var cloudBtn = CreateButton(hudGo.transform, "BtnCloudSync", "Cloud Sync CAS", new Vector2(-260, -640));
            var langBtn = CreateButton(hudGo.transform, "BtnToggleLang", "EN / 中文", new Vector2(260, -640));

            hudView.WireReferences(header, stats, status, cells, mergeBtn, undoBtn, consentBtn, rvBtn, interBtn, buyBtn, cloudBtn, langBtn);

            // Composition Root
            var bootGo = new GameObject("OrbitMergeBootstrap");
            var scope = bootGo.AddComponent<OrbitMergeLifetimeScope>();
            var so = new SerializedObject(scope);
            so.FindProperty("_hudView").objectReferenceValue = hudView;
            so.FindProperty("_uiRoot").objectReferenceValue = uiRoot;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[OrbitMergeFlagship] Built standalone scene at " + ScenePath);
        }

        private static TMP_Text CreateTmp(Transform parent, string name, string text, Vector2 pos, Vector2 size, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            return tmp;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(420, 90);
            go.GetComponent<Image>().color = new Color(0.18f, 0.25f, 0.36f, 1f);
            CreateTmp(go.transform, "Label", label, Vector2.zero, new Vector2(400, 80), 28);
            return go.GetComponent<Button>();
        }
    }
}
#endif
