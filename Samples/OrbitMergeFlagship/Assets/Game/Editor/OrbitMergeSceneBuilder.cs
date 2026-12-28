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

        // Only the isolated development exporter runs this method. No test IDs in source scenes.
        private static ScriptableObject DevelopmentAds(string platform, string mode)
        {
            if (platform != "WeChat" && platform != "Douyin") throw new InvalidDataException("Invalid ORBIT_MINIGAME.");
            if (string.IsNullOrEmpty(mode) || mode == "sim") return null;
            if (mode != "platform" && mode != "probe")
                throw new InvalidDataException("ORBIT_AD_MODE must be sim, probe or platform.");

            string Unit(string format)
            {
                if (mode == "probe") return string.Empty;
                var key = "ORBIT_" + platform.ToUpperInvariant() + "_" + format + "_UNIT";
                var value = System.Environment.GetEnvironmentVariable(key)?.Trim();
                if (string.IsNullOrEmpty(value)) throw new InvalidDataException("Missing test unit: " + key);
                return value;
            }
            var rewarded = Unit("REWARDED");
            var interstitial = Unit("INTERSTITIAL");
            ScriptableObject asset;
            if (platform == "WeChat")
            {
                var settings = ScriptableObject.CreateInstance<HCGF.Adapter.WeChat.WeChatAdapterSettingsAsset>();
                settings.rewardedAdUnitId = rewarded;
                settings.interstitialAdUnitId = interstitial;
                settings.midasEnv = 1;
                asset = settings;
            }
            else
            {
                var settings = ScriptableObject.CreateInstance<HCGF.Adapter.Douyin.DouyinAdapterSettingsAsset>();
                settings.rewardedAdUnitId = rewarded;
                settings.interstitialAdUnitId = interstitial;
                settings.payEnv = 1;
                asset = settings;
            }
            AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath("Assets/OrbitDevelopmentAds.asset"));
            if (!AssetDatabase.Contains(asset)) throw new IOException("Could not persist development ad settings.");
            Debug.Log("[OrbitMerge] " + platform + " ad mode: " + mode);
            return asset;
        }

        public static void ConfigureDevelopmentPlayer()
        {
            var platform = System.Environment.GetEnvironmentVariable("ORBIT_MINIGAME");
            var raw = System.Environment.GetEnvironmentVariable("ORBIT_BFF_PORT");
            ushort port = 0;
            if (!string.IsNullOrEmpty(raw) && (!ushort.TryParse(raw, out port) || port == 0))
                throw new InvalidDataException("ORBIT_BFF_PORT must be between 1 and 65535.");
            var https = DevelopmentBff.UseHttps(System.Environment.GetEnvironmentVariable("ORBIT_BFF_HTTPS"));
            if (https && port == 0) throw new InvalidDataException("ORBIT_BFF_HTTPS requires ORBIT_BFF_PORT.");
            var mode = System.Environment.GetEnvironmentVariable("ORBIT_AD_MODE");
            bool platformAds = mode == "probe" || mode == "platform";
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var ads = DevelopmentAds(platform, mode);
            if (platformAds && ads == null) throw new InvalidDataException("Missing platform ad settings.");
            var scope = new SerializedObject(Object.FindObjectOfType<OrbitMergeLifetimeScope>());
            scope.FindProperty("_developmentAds").objectReferenceValue = ads;
            scope.FindProperty("_developmentBffPort").intValue = port;
            scope.FindProperty("_developmentBffHttps").boolValue = https;
            scope.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException(ScenePath);
            if (port != 0) PlayerSettings.insecureHttpOption = https ? InsecureHttpOption.NotAllowed : InsecureHttpOption.DevelopmentOnly;
            HCGF.Tooling.Core.Modules.TransactionalPlanExecutor.ConfigureMiniGameDevelopmentPlayer(
                Directory.GetCurrentDirectory(), platform, useLocalCloud: port != 0, usePlatformAds: platformAds);
            var expected = platformAds ? "hcgf.ads." + platform.ToLowerInvariant() : "hcgf.monetization.ads.sim";
            if (!File.ReadAllText("Assets/Game/Bootstrap/Generated/MiniGameDevelopment.g.cs").Contains("\"" + expected + "\""))
                throw new InvalidDataException("Missing development ad provider " + expected);
            Debug.Log("[OrbitMerge] Selected ad provider: " + expected);
            var target = BuildTargetGroup.WebGL;
            var symbols = new System.Collections.Generic.HashSet<string>(
                PlayerSettings.GetScriptingDefineSymbolsForGroup(target).Split(';'));
            symbols.Remove("WECHAT_MINIGAME");
            symbols.Remove("DOUYIN_MINIGAME");
            symbols.Add(platform.ToUpperInvariant() + "_MINIGAME");
            PlayerSettings.SetScriptingDefineSymbolsForGroup(target, string.Join(";", symbols));
        }

        public const string TrailPath = "Assets/Game/Scenes/OrbitTrail.unity";

        public static void CreateTrailMarker()
        {
            const string path = "Assets/Game/Resources/OrbitTrailMarker.prefab";
            if (File.Exists(path)) throw new IOException("Trail marker already exists");
            var marker = new GameObject("OrbitTrailMarker", typeof(RectTransform), typeof(Image));
            try
            {
                var rect = (RectTransform)marker.transform;
                rect.sizeDelta = new Vector2(38, 38);
                var image = marker.GetComponent<Image>();
                image.color = new Color32(59, 226, 207, 255);
                image.raycastTarget = false;
                var core = new GameObject("Inset", typeof(RectTransform), typeof(Image));
                core.transform.SetParent(rect, false);
                ((RectTransform)core.transform).sizeDelta = new Vector2(21, 21);
                core.GetComponent<Image>().color = new Color32(25, 79, 110, 255);
                core.GetComponent<Image>().raycastTarget = false;
                if (!PrefabUtility.SaveAsPrefabAsset(marker, path)) throw new IOException(path);
            }
            finally { Object.DestroyImmediate(marker); }
        }

        public static void CreateTrailScene()
        {
            if (File.Exists(TrailPath)) throw new IOException("Trail scene already exists");
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Run in an isolated batch project.");
            EditorSceneManager.OpenScene(ScenePath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var obj = new GameObject("Trail map");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj, scene);
                var map = obj.AddComponent<TrailMap>();
                map.StartCell = 0;
                map.ExitCell = 11;
                map.Walls = new[] { 4, 5 };
                if (!EditorSceneManager.SaveScene(scene, TrailPath)) throw new IOException(TrailPath);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
            IncludeTrailScene();
        }

        private static void IncludeTrailScene()
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == TrailPath)) scenes.Add(new EditorBuildSettingsScene(TrailPath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        public static void RefreshSceneBindings()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var scope = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            BindConfig(new SerializedObject(scope));
            BindDuel(Object.FindObjectOfType<OrbitMergeHudViewBehaviour>());
            var scaler = Object.FindObjectOfType<CanvasScaler>();
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            EditorUtility.SetDirty(scaler);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException(ScenePath);
        }

        // Build the localized label atlas once in the editor, without runtime font rasterization.
        private static void BindLocalizedFont(OrbitMergeHudViewBehaviour view)
        {
            const string path = "Assets/Game/OrbitSubset.asset";
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (!font)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/OrbitSubset.ttf");
                font = TMP_FontAsset.CreateFontAsset(source, 40, 5,
                    UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
                font.name = "OrbitSubset";
                var glyphs = "中文金币钻石体力开始游戏";
                for (var ch = 32; ch <= 126; ch++) glyphs += (char)ch;
                if (!font.TryAddCharacters(glyphs, out string missing))
                    throw new InvalidDataException("Missing Orbit glyphs: " + missing);
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                AssetDatabase.CreateAsset(font, path);
                AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
                AssetDatabase.AddObjectToAsset(font.material, font);
                AssetDatabase.SaveAssets();
            }
            view.transform.Find("HeaderLabel").GetComponent<TMP_Text>().font = font;
            view.ToggleLangButton.GetComponentInChildren<TMP_Text>().font = font;
        }

        private static void BindDuel(OrbitMergeHudViewBehaviour view)
        {
            var so = new SerializedObject(view);
            BindLocalizedFont(view);
            void ModeButton(string field, string name, string title, float x, float y = 565)
            {
                var property = so.FindProperty(field);
                var button = property.objectReferenceValue as Button;
                if (!button) button = CreateButton(view.transform, name, title, new Vector2(x, y));
                property.objectReferenceValue = button;
                button.targetGraphic = button.GetComponent<Image>();
                var rect = button.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(230, 88);
                var text = button.GetComponentInChildren<TMP_Text>();
                text.rectTransform.sizeDelta = new Vector2(228, 84);
                text.text = title;
            }
            ModeButton("_modeButton", "BtnMode", "Line Duel", -366);
            ModeButton("_memoryButton", "BtnMemory", "Memory", -122);
            ModeButton("_lightsButton", "BtnLights", "Lights Out", 122);
            ModeButton("_cargoButton", "BtnCargo", "Cargo", 366);
            ModeButton("_liveButton", "BtnLive", "Live Ops", 366, 862);
            ModeButton("_meteorButton", "BtnMeteor", "Meteor", -366, 862);
            ModeButton("_queueButton", "BtnQueueEvent", "Queue", -122, 862);
            ModeButton("_flushButton", "BtnFlushEvents", "Flush", 122, 862);
            ModeButton("_vibrationButton", "BtnVibration", "Haptics", -366, -862);
            ModeButton("_strengthButton", "BtnStrength", "Strength", -122, -862);
            ModeButton("_inboxButton", "BtnInbox", "Inbox", 122, -862);
            ModeButton("_newsButton", "BtnNews", "News", 366, -862);
            var redo = so.FindProperty("_redoButton");
            if (!redo.objectReferenceValue)
                redo.objectReferenceValue = CreateButton(view.transform, "BtnRedo", "Redo", new Vector2(260, -400));
            var buttons = so.FindProperty("_cellButtons");
            buttons.arraySize = 16;
            for (var i = 0; i < buttons.arraySize; i++)
            {
                var cell = view.transform.Find("Cell_" + i);
                var label = cell.GetComponent<TMP_Text>();
                label.raycastTarget = true;
                label.fontSize = 50;
                var tile = view.transform.Find("Tile_" + i);
                if (!tile)
                {
                    tile = new GameObject("Tile_" + i, typeof(RectTransform), typeof(Image)).transform;
                    tile.SetParent(view.transform, false);
                    var rt = (RectTransform)tile;
                    rt.anchoredPosition = label.rectTransform.anchoredPosition;
                    rt.sizeDelta = new Vector2(158, 158);
                    tile.GetComponent<Image>().color = new Color(.10f, .18f, .29f, .68f);
                    tile.GetComponent<Image>().raycastTarget = false;
                    tile.SetAsFirstSibling();
                }
                if (!cell.TryGetComponent<Button>(out var button)) button = cell.gameObject.AddComponent<Button>();
                button.targetGraphic = label;
                button.transition = Selectable.Transition.None;
                buttons.GetArrayElementAtIndex(i).objectReferenceValue = button;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindConfig(SerializedObject so)
        {
            TextAsset Load(string path)
            {
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Configs/" + path + ".json");
                if (!asset) throw new FileNotFoundException(path);
                return asset;
            }
            so.FindProperty("_items").objectReferenceValue = Load("Tables/ItemConfig");
            so.FindProperty("_levels").objectReferenceValue = Load("Tables/LevelConfig");
            so.FindProperty("_products").objectReferenceValue = Load("Tables/ProductConfig");
            var languages = so.FindProperty("_languages");
            languages.arraySize = 2;
            languages.GetArrayElementAtIndex(0).objectReferenceValue = Load("Localization/en");
            languages.GetArrayElementAtIndex(1).objectReferenceValue = Load("Localization/zh-CN");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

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
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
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

            BindDuel(hudView);

            // Composition Root
            var bootGo = new GameObject("OrbitMergeBootstrap");
            var scope = bootGo.AddComponent<OrbitMergeLifetimeScope>();
            var so = new SerializedObject(scope);
            so.FindProperty("_hudView").objectReferenceValue = hudView;
            so.FindProperty("_uiRoot").objectReferenceValue = uiRoot;
            BindConfig(so);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            if (File.Exists(TrailPath)) IncludeTrailScene();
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
