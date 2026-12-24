#if UNITY_EDITOR
using System;
using System.IO;
using HCGF.Tooling.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// Zero-hardcoding Manage Modules Studio window sharing 100% identical HCGF.Tooling.Core.Modules
    /// discovery, planning, preview-token verification, backup, and recovery with HCGF.Cli.
    /// </summary>
    public sealed class ManageModulesWindow : EditorWindow
    {
        private ModuleCatalogSnapshot _catalog;
        private ModuleMutationPlan _pendingPlan;
        private string _statusMessage = string.Empty;
        private Vector2 _scroll;

        [MenuItem("HCGF/Studio/Manage Modules")]
        public static void Open()
        {
            var win = GetWindow<ManageModulesWindow>("HCGF Manage Modules");
            win.minSize = new Vector2(680, 440);
            win.RefreshCatalog();
        }

        private string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private void OnEnable() => RefreshCatalog();

        private void RefreshCatalog()
        {
            _catalog = ModuleCatalogDiscovery.Discover(ProjectRoot);
            _pendingPlan = null;
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("Refresh Catalog", EditorStyles.toolbarButton, GUILayout.Width(120)))
                RefreshCatalog();
            if (GUILayout.Button("Recover Latest Backup", EditorStyles.toolbarButton, GUILayout.Width(160)))
            {
                var rec = TransactionalPlanExecutor.RecoverLatest(ProjectRoot);
                _statusMessage = rec.Succeeded ? $"Recovered transaction {rec.TransactionId}." : rec.Error;
                RefreshCatalog();
                AssetDatabase.Refresh();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (_catalog == null) return;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField($"Discovered Modules ({_catalog.Modules.Count})", EditorStyles.boldLabel);
            foreach (var mod in _catalog.Modules)
            {
                EditorGUILayout.BeginHorizontal("box");
                EditorGUILayout.LabelField($"[{mod.State}]", GUILayout.Width(95));
                EditorGUILayout.LabelField($"{mod.DisplayName} ({mod.Id})", EditorStyles.boldLabel, GUILayout.Width(280));
                EditorGUILayout.LabelField(mod.AssemblyName, GUILayout.Width(150));

                if (mod.State == "Installed" || mod.State == "Available" || mod.State == "Deactivated")
                {
                    if (GUILayout.Button(mod.State == "Deactivated" ? "Plan Reactivate" : "Plan Install", GUILayout.Width(110)))
                        _pendingPlan = ModulePlanEngine.PlanInstall(ProjectRoot, new[] { mod.Id });
                }
                else if (mod.State == "Registered" && !string.Equals(mod.Id, "hcgf.runtime.core", StringComparison.Ordinal))
                {
                    if (GUILayout.Button("Plan Deactivate", GUILayout.Width(110)))
                        _pendingPlan = ModulePlanEngine.PlanDeactivate(ProjectRoot, mod.Id);
                    if (GUILayout.Button("Plan Remove", GUILayout.Width(95)))
                        _pendingPlan = ModulePlanEngine.PlanRemove(ProjectRoot, mod.Id, confirmDataImpact: false);
                }
                EditorGUILayout.EndHorizontal();
            }

            if (_pendingPlan != null)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField($"Pending Plan ({_pendingPlan.Operation}) - Token: {_pendingPlan.PreviewToken}", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(_pendingPlan.ComputeCanonicalSummary(), MessageType.Info);

                foreach (var w in _pendingPlan.Warnings)
                    EditorGUILayout.HelpBox(w, MessageType.Warning);
                foreach (var b in _pendingPlan.Blockers)
                    EditorGUILayout.HelpBox(b, MessageType.Error);

                using (new EditorGUI.DisabledScope(!_pendingPlan.CanApply))
                {
                    if (GUILayout.Button($"Apply Plan ({_pendingPlan.PreviewToken})", GUILayout.Height(28)))
                    {
                        var exec = TransactionalPlanExecutor.Apply(ProjectRoot, _pendingPlan, _pendingPlan.PreviewToken);
                        _statusMessage = exec.Succeeded
                            ? $"Applied {exec.TransactionId} ({exec.ModifiedFiles.Count} files)."
                            : exec.Error;
                        RefreshCatalog();
                        AssetDatabase.Refresh();
                    }
                }
            }

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.HelpBox(_statusMessage, MessageType.None);
            }

            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
