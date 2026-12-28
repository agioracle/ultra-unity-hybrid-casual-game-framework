#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using HCGF.Tooling.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// Zero-hardcoding Manage Modules Studio window sharing 100% identical HCGF.Tooling.Core.Modules
    /// discovery, planning (Install / Switch Provider / Deactivate / Remove with Confirm Data Impact / Upgrade),
    /// preview-token verification, backup, and recovery with HCGF.Cli.
    /// </summary>
    public sealed class ManageModulesWindow : EditorWindow
    {
        private ModuleCatalogSnapshot _catalog;
        private ModuleMutationPlan _pendingPlan;
        private bool _confirmDataImpact;
        private string _upgradeVersion = "1.1.0";
        private string _externalSearchRoot = string.Empty;
        private string _statusMessage = string.Empty;
        private Vector2 _scroll;

        [MenuItem("HCGF/Studio/Manage Modules")]
        public static void Open()
        {
            var win = GetWindow<ManageModulesWindow>("HCGF Manage Modules");
            win.minSize = new Vector2(780, 520);
            win.RefreshCatalog();
        }

        private string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private string[] ActiveExtraRoots => string.IsNullOrWhiteSpace(_externalSearchRoot)
            ? Array.Empty<string>()
            : new[] { _externalSearchRoot.Trim() };

        private void OnEnable() => RefreshCatalog();

        private void RefreshCatalog()
        {
            _catalog = ModuleCatalogDiscovery.Discover(ProjectRoot, ActiveExtraRoots);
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
            EditorGUILayout.LabelField("Upgrade Ver:", GUILayout.Width(76));
            _upgradeVersion = EditorGUILayout.TextField(_upgradeVersion, GUILayout.Width(68));
            _confirmDataImpact = GUILayout.Toggle(_confirmDataImpact, "Confirm Data Impact (Remove)", EditorStyles.toolbarButton);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal("box");
            EditorGUILayout.LabelField("External UPM Root:", GUILayout.Width(120));
            _externalSearchRoot = EditorGUILayout.TextField(_externalSearchRoot);
            if (GUILayout.Button("Browse...", GUILayout.Width(72)))
            {
                var picked = EditorUtility.OpenFolderPanel("Select External UPM Packages Folder", ProjectRoot, string.Empty);
                if (!string.IsNullOrEmpty(picked)) { _externalSearchRoot = picked; RefreshCatalog(); }
            }
            if (GUILayout.Button("Scan", GUILayout.Width(52))) RefreshCatalog();
            EditorGUILayout.EndHorizontal();

            if (_catalog == null) return;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField($"Discovered Modules ({_catalog.Modules.Count})", EditorStyles.boldLabel);
            foreach (var mod in _catalog.Modules)
            {
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"[{mod.State}]", GUILayout.Width(95));
                EditorGUILayout.LabelField($"{mod.DisplayName} ({mod.Id})", EditorStyles.boldLabel, GUILayout.Width(280));
                EditorGUILayout.LabelField(mod.AssemblyName, GUILayout.Width(140));

                if (mod.State == "Installed" || mod.State == "Available" || mod.State == "Deactivated")
                {
                    if (GUILayout.Button(mod.State == "Deactivated" ? "Plan Reactivate" : "Plan Install", GUILayout.Width(105)))
                        _pendingPlan = ModulePlanEngine.PlanInstall(ProjectRoot, new[] { mod.Id }, ActiveExtraRoots);
                }
                else if (mod.State == "Registered" && !string.Equals(mod.Id, "hcgf.runtime.core", StringComparison.Ordinal))
                {
                    if (GUILayout.Button("Deactivate", GUILayout.Width(80)))
                        _pendingPlan = ModulePlanEngine.PlanDeactivate(ProjectRoot, mod.Id, ActiveExtraRoots);
                    if (GUILayout.Button("Remove", GUILayout.Width(65)))
                        _pendingPlan = ModulePlanEngine.PlanRemove(ProjectRoot, mod.Id, _confirmDataImpact, ActiveExtraRoots);
                    if (GUILayout.Button("Upgrade", GUILayout.Width(68)))
                        _pendingPlan = ModulePlanEngine.PlanUpgradeModule(ProjectRoot, mod.Id, _upgradeVersion, ActiveExtraRoots);
                }
                EditorGUILayout.EndHorizontal();
                var reqStr = mod.Requires.Count > 0 ? "Requires: " + string.Join(", ", mod.Requires) : "Requires: none";
                var provStr = mod.Provides.Count > 0 ? "Provides: " + string.Join(", ", mod.Provides) : "Provides: none";
                EditorGUILayout.LabelField($"  {reqStr}  |  {provStr}", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField($"Capability Providers ({_catalog.Providers.Count}) — Switch Provider", EditorStyles.boldLabel);
            foreach (var group in _catalog.Providers.GroupBy(p => p.ContractName, StringComparer.Ordinal))
            {
                var rules = _catalog.Selections.Where(s => s.Contract == group.Key).ToList();
                foreach (var rule in rules)
                    EditorGUILayout.LabelField($"{rule.Guard} {rule.Id} (priority {rule.Priority})", EditorStyles.miniLabel);
                EditorGUILayout.BeginHorizontal("box");
                EditorGUILayout.LabelField(rules.Count == 0 ? group.Key + " (auto)" : group.Key, EditorStyles.boldLabel, GUILayout.Width(260));
                foreach (var p in group)
                {
                    if (GUILayout.Button($"{p.ProviderId} [{p.Kind}]"))
                        _pendingPlan = ModulePlanEngine.PlanSwitchProvider(ProjectRoot, p.ContractName, p.ProviderId, ActiveExtraRoots);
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
