#if UNITY_EDITOR
using System.IO;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Scaffolding;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    public sealed class CreateGameWizardWindow : EditorWindow
    {
        private readonly CreateGameRequest _req = new CreateGameRequest();
        private CreateGamePreview _preview;
        private string _status = string.Empty;

        [MenuItem("HCGF/Studio/Create Game Wizard")]
        public static void Open() => GetWindow<CreateGameWizardWindow>("HCGF Create Game");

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

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Step 1-4: Configure Game Profile", EditorStyles.boldLabel);
            _req.GameId = EditorGUILayout.TextField("Game Id", _req.GameId);
            _req.DisplayName = EditorGUILayout.TextField("Display Name", _req.DisplayName);
            _req.Preset = (GamePresetKind)EditorGUILayout.EnumPopup("Preset", _req.Preset);
            _req.ConfigSource = (ConfigSourceKind)EditorGUILayout.EnumPopup("Config Source", _req.ConfigSource);

            if (GUILayout.Button("Step 5: Preview Plan"))
                _preview = GameScaffoldingEngine.PreviewCreateGame(ProjectRoot, _req);

            if (_preview != null)
            {
                EditorGUILayout.HelpBox("Modules: " + string.Join(", ", _preview.SelectedModules), MessageType.Info);
                foreach (var w in _preview.Warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
                foreach (var e in _preview.Errors) EditorGUILayout.HelpBox(e, MessageType.Error);

                using (new EditorGUI.DisabledScope(!_preview.CanApply))
                {
                    if (GUILayout.Button("Apply Create Game"))
                    {
                        var res = GameScaffoldingEngine.ApplyCreateGame(ProjectRoot, _req);
                        _status = res.Succeeded ? $"Created {res.CreatedFiles.Count} files." : string.Join("; ", res.Errors);
                        AssetDatabase.Refresh();
                    }
                }
            }

            if (!string.IsNullOrEmpty(_status))
                EditorGUILayout.HelpBox(_status, MessageType.None);
        }
    }
}
#endif
