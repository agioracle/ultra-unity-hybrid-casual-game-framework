#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Scaffolding;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// True 5-Step Create Game Wizard:
    ///   Step 1: Project Identity (GameId / DisplayName)
    ///   Step 2: Preset (Minimal / Casual / IAA / Hybrid / Custom)
    ///   Step 3: Optional & Custom Modules + Single Config Source (None / JSON / Luban)
    ///   Step 4: Target Platforms (Android / iOS / WeChatMiniGame / DouyinMiniGame)
    ///   Step 5: Dependency / DevSim / File Preview & Apply
    /// </summary>
    public sealed class CreateGameWizardWindow : EditorWindow
    {
        private readonly CreateGameRequest _req = new CreateGameRequest();
        private readonly HashSet<string> _selectedPlatforms = new HashSet<string> { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" };
        private readonly HashSet<string> _customMods = new HashSet<string> { "hcgf.runtime.core" };
        private ModuleCatalogSnapshot _cachedCatalog;
        private int _step;
        private CreateGamePreview _preview;
        private Vector2 _scroll;
        private string _status = string.Empty;

        [MenuItem("HCGF/Studio/Create Game Wizard")]
        public static void Open()
        {
            var win = GetWindow<CreateGameWizardWindow>("HCGF Create Game");
            win.minSize = new Vector2(560, 440);
        }

        [MenuItem("HCGF/Studio/Export Configs")]
        public static void ExportConfigsMenu()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var res = ConfigPipelineEngine.Export(root, ConfigProjectionTarget.Client, checkOnly: false);
            if (res.Succeeded)
            {
                AssetDatabase.Refresh();
                Debug.Log($"[HCGF] Config export succeeded ({res.SourceKind}, files={res.GeneratedFiles.Count}).");
            }
            else
            {
                Debug.LogError("[HCGF] Config export failed:\n" + string.Join("\n", res.Errors));
            }
        }

        private string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private void OnEnable() => _cachedCatalog = ModuleCatalogDiscovery.Discover(ProjectRoot);

        private void OnGUI()
        {
            var stepNames = new[] { "1. Info", "2. Preset", "3. Modules & Config", "4. Platforms", "5. Preview & Apply" };
            _step = GUILayout.Toolbar(_step, stepNames);
            EditorGUILayout.Space(8);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            switch (_step)
            {
                case 0:
                    EditorGUILayout.LabelField("Step 1: Project Identity", EditorStyles.boldLabel);
                    _req.GameId = EditorGUILayout.TextField("Game Id", _req.GameId);
                    _req.DisplayName = EditorGUILayout.TextField("Display Name", _req.DisplayName);
                    break;

                case 1:
                    EditorGUILayout.LabelField("Step 2: Choose Architecture Preset", EditorStyles.boldLabel);
                    _req.Preset = (GamePresetKind)EditorGUILayout.EnumPopup("Preset", _req.Preset);
                    EditorGUILayout.HelpBox("Preset Modules: " + string.Join(", ", GameScaffoldingEngine.ResolvePresetModules(_req.Preset, _customMods)), MessageType.Info);
                    break;

                case 2:
                    EditorGUILayout.LabelField("Step 3: Config Source & Custom Modules", EditorStyles.boldLabel);
                    _req.ConfigSource = (ConfigSourceKind)EditorGUILayout.EnumPopup("Config Source (Single-Source)", _req.ConfigSource);
                    if (_req.Preset == GamePresetKind.Custom)
                    {
                        if (_cachedCatalog == null) _cachedCatalog = ModuleCatalogDiscovery.Discover(ProjectRoot);
                        EditorGUILayout.LabelField("Select Custom Modules:", EditorStyles.miniBoldLabel);
                        foreach (var m in _cachedCatalog.Modules)
                        {
                            var on = _customMods.Contains(m.Id);
                            var next = EditorGUILayout.ToggleLeft($"{m.DisplayName} ({m.Id})", on);
                            if (next) _customMods.Add(m.Id);
                            else if (m.Id != "hcgf.runtime.core") _customMods.Remove(m.Id);
                        }
                    }
                    break;

                case 3:
                    EditorGUILayout.LabelField("Step 4: Target Platforms", EditorStyles.boldLabel);
                    foreach (var p in new[] { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" })
                    {
                        var on = _selectedPlatforms.Contains(p);
                        var next = EditorGUILayout.ToggleLeft(p, on);
                        if (next) _selectedPlatforms.Add(p); else _selectedPlatforms.Remove(p);
                    }
                    break;

                case 4:
                    EditorGUILayout.LabelField("Step 5: Dependency, DevSim & File Preview", EditorStyles.boldLabel);
                    _req.CustomModules = _customMods.ToList();
                    _req.TargetPlatforms = _selectedPlatforms.ToList();
                    if (GUILayout.Button("Refresh Preview"))
                        _preview = GameScaffoldingEngine.PreviewCreateGame(ProjectRoot, _req);
                    if (_preview == null) _preview = GameScaffoldingEngine.PreviewCreateGame(ProjectRoot, _req);

                    EditorGUILayout.HelpBox(
                        $"Game: {_req.DisplayName} ({_req.GameId})\nPreset: {_req.Preset} | Config: {_req.ConfigSource}\nPlatforms: {string.Join(", ", _req.TargetPlatforms)}\nModules: {string.Join(", ", _preview.SelectedModules)}",
                        MessageType.Info);
                    foreach (var w in _preview.Warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
                    foreach (var e in _preview.Errors) EditorGUILayout.HelpBox(e, MessageType.Error);

                    using (new EditorGUI.DisabledScope(!_preview.CanApply))
                    {
                        if (GUILayout.Button("Apply Create Game", GUILayout.Height(28)))
                        {
                            var res = GameScaffoldingEngine.ApplyCreateGame(ProjectRoot, _req);
                            _status = res.Succeeded ? $"Created/updated {res.CreatedFiles.Count} files." : string.Join("; ", res.Errors);
                            AssetDatabase.Refresh();
                        }
                    }
                    break;
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(_step == 0))
                if (GUILayout.Button("< Back")) _step--;
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(_step == 4))
                if (GUILayout.Button("Next >")) { _step++; if (_step == 4) _preview = null; }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_status))
                EditorGUILayout.HelpBox(_status, MessageType.None);
            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
