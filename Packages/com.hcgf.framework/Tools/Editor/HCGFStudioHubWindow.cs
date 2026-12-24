#if UNITY_EDITOR
using System.IO;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;
using HCGF.Tooling.Core.Upgrade;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// Unified HCGF Studio Hub integrating Dashboard, Project Doctor (10 dimensions),
    /// Platform Profiles & Sync, Simulation Center, Diagnostics, and Framework Upgrade.
    /// Shares 100% identical HCGF.Tooling.Core source with HCGF.Cli.
    /// </summary>
    public sealed class HCGFStudioHubWindow : EditorWindow
    {
        private static readonly string[] Tabs = { "Dashboard", "Project Doctor", "Platforms", "Simulation & Diagnostics", "Upgrade" };
        private int _tab;
        private Vector2 _scroll;
        private ProjectDoctorReport _doctorReport;
        private string _upgradeTarget = "1.1.0";
        private string _status = string.Empty;

        [MenuItem("HCGF/Studio/Open HCGF Studio")]
        public static void Open()
        {
            var win = GetWindow<HCGFStudioHubWindow>("HCGF Studio");
            win.minSize = new Vector2(760, 500);
        }

        private string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private void OnGUI()
        {
            _tab = GUILayout.Toolbar(_tab, Tabs);
            EditorGUILayout.Space(6);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            switch (_tab)
            {
                case 0: DrawDashboard(); break;
                case 1: DrawDoctor(); break;
                case 2: DrawPlatforms(); break;
                case 3: DrawSimulationAndDiagnostics(); break;
                case 4: DrawUpgrade(); break;
            }

            if (!string.IsNullOrEmpty(_status))
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.HelpBox(_status, MessageType.Info);
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawDashboard()
        {
            EditorGUILayout.LabelField("HCGF Ultra Unified Workbench", EditorStyles.boldLabel);
            var cat = ModuleCatalogDiscovery.Discover(ProjectRoot);
            EditorGUILayout.HelpBox($"Discovered {cat.Modules.Count} module(s) & {cat.Providers.Count} provider(s) directly from C# attributes.", MessageType.Info);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Manage Modules")) ManageModulesWindow.Open();
            if (GUILayout.Button("Create Game Wizard")) CreateGameWizardWindow.Open();
            if (GUILayout.Button("Export Configs")) CreateGameWizardWindow.ExportConfigsMenu();
            if (GUILayout.Button("Setup Boot Scene")) BootSceneBuilderMenu.CreateOrOpenBootScene();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawDoctor()
        {
            if (GUILayout.Button("Run 10-Dimension Project Doctor", GUILayout.Height(26)))
                _doctorReport = ProjectDoctorEngine.RunAll(ProjectRoot);

            if (_doctorReport == null) return;
            EditorGUILayout.HelpBox(
                $"Result: {(_doctorReport.Passed ? "PASSED" : "FAILED")} | Errors={_doctorReport.ErrorCount} | Warnings={_doctorReport.WarningCount}",
                _doctorReport.Passed ? MessageType.Info : MessageType.Error);

            foreach (var f in _doctorReport.Findings)
            {
                var msgType = f.Severity == DoctorSeverity.Error ? MessageType.Error :
                              f.Severity == DoctorSeverity.Warning ? MessageType.Warning : MessageType.None;
                EditorGUILayout.HelpBox($"[{f.Dimension}] {f.Location}\n{f.Cause}" +
                    (string.IsNullOrEmpty(f.FixHint) ? "" : $"\nFix: {f.FixHint}"), msgType);
            }
        }

        private void DrawPlatforms()
        {
            var profiles = TargetPlatformSyncEngine.LoadAllProfiles(ProjectRoot);
            EditorGUILayout.LabelField($"Platform Profiles ({profiles.Count})", EditorStyles.boldLabel);
            foreach (var p in profiles)
            {
                EditorGUILayout.BeginHorizontal("box");
                EditorGUILayout.LabelField(p.Platform, EditorStyles.boldLabel, GUILayout.Width(130));
                EditorGUILayout.LabelField($"{p.ThreadingModel} | Storage<={p.StorageLimitMb}MB | Mem<={p.MemoryBudgetMb}MB | {p.IapProtocolFamily}");
                if (GUILayout.Button("Sync Target", GUILayout.Width(95)))
                {
                    var rep = TargetPlatformSyncEngine.SyncToTargetPlatform(ProjectRoot, "HcgfGame", p.Platform);
                    _status = rep.Succeeded
                        ? $"Synced {rep.CopiedFiles} files to {rep.TargetDirectory} (preserved {rep.PreservedProtectedFiles.Count} protected items)."
                        : string.Join("; ", rep.Errors);
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawSimulationAndDiagnostics()
        {
            EditorGUILayout.LabelField("Simulation Center & Runtime Diagnostics", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Enter PlayMode with HCGF.Debug installed to inject live runtime faults (identity / network / ads / iap / storage / clock / remote_config), " +
                "replay SimulationScenarioRunner fault scripts, inspect OperationTracer timelines by OperationId, and inspect DualLedgerInventoryModel economic trails.",
                MessageType.Info);
        }

        private void DrawUpgrade()
        {
            EditorGUILayout.LabelField("Cross-Version Framework Upgrade", EditorStyles.boldLabel);
            _upgradeTarget = EditorGUILayout.TextField("Target Version", _upgradeTarget);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Preview Upgrade Plan"))
            {
                var plan = FrameworkUpgradeEngine.PlanUpgrade(ProjectRoot, _upgradeTarget);
                _status = $"Plan {plan.FromVersion} -> {plan.TargetVersion} | CanApply={plan.CanApply} | Conflicts={plan.BusinessConflicts.Count}";
            }
            if (GUILayout.Button("Execute Shadow-Staged Upgrade"))
            {
                var rep = FrameworkUpgradeEngine.ExecuteUpgrade(ProjectRoot, _upgradeTarget);
                _status = rep.Summary;
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
#endif
