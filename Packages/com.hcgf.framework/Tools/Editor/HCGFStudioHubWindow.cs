#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using HCGF.Contracts.Debug;
using HCGF.Tooling.Core;
using HCGF.Tooling.Core.ConfigPipeline;
using HCGF.Tooling.Core.Doctor;
using HCGF.Tooling.Core.Modules;
using HCGF.Tooling.Core.Platforms;
using HCGF.Tooling.Core.Scaffolding;
using HCGF.Tooling.Core.Upgrade;
using UnityEditor;
using UnityEngine;

namespace HCGF.Studio.Editor
{
    /// <summary>
    /// Unified HCGF Studio Hub integrating all 12 Ch 17.1 workbench capabilities:
    /// Dashboard, Create Game, Manage Modules, Create Feature, Config Center, Resource Center,
    /// Platform Manager, 7-Domain Simulation Center, Diagnostics (Tracer / AdDecisionTrace / DualLedger),
    /// 10-Dimension Project Doctor (with Safe Auto-Fix), Build & Release Preflight, and Framework Upgrade.
    /// Shares 100% identical HCGF.Tooling.Core source with HCGF.Cli.
    /// </summary>
    public sealed class HCGFStudioHubWindow : EditorWindow
    {
        private static readonly string[] Tabs =
        {
            "Dashboard", "Config & Resources", "Platforms & Release", "7-Domain Simulation", "Diagnostics", "Save Inspector", "Doctor", "Upgrade"
        };
        private int _tab;
        private Vector2 _scroll;
        private ProjectDoctorReport _doctorReport;
        private bool _doctorReleaseMode;
        private string _upgradeTarget = "1.1.0";
        private string _newFeatureName = "DailyBonus";
        private bool _newFeatureWithUi = true;
        private bool _newFeatureWithSave = true;
        private StageUpgradePlan _pendingStagePlan;
        private string _status = string.Empty;

        // Cached workspace metadata (refreshed on OnEnable / explicit user action — ZERO disk scans in OnGUI!)
        private GameProfileManifest _cachedProfile;
        private ModuleCatalogSnapshot _cachedCatalog;
        private System.Collections.Generic.List<PlatformProfileInfo> _cachedPlatformProfiles;
        private ConfigSourceKind _cachedConfigSource;

        // 7-Domain Simulation Center state (Ch 18)
        private SimulatedIdentityMode _simIdentity = SimulatedIdentityMode.Normal;
        private bool _simOffline;
        private int _simLatencyMs;
        private bool _simNetworkTimeout;
        private bool _simBff503;
        private bool _simCloud409;
        private SimulatedAdOutcome _simAdOutcome = SimulatedAdOutcome.Success;
        private SimulatedAdCallbackMode _simAdCallback = SimulatedAdCallbackMode.Normal;
        private SimulatedPurchaseOutcome _simPurchaseOutcome = SimulatedPurchaseOutcome.Success;
        private SimulatedConfirmOutcome _simConfirmOutcome = SimulatedConfirmOutcome.Success;
        private bool _simWxIosDisabled;
        private SimulatedStorageCapacity _simStorageCap = SimulatedStorageCapacity.Normal;
        private SimulatedStorageCommitMode _simStorageCommit = SimulatedStorageCommitMode.Normal;
        private long _simClockOffsetSec;
        private SimulatedRemoteConfigMode _simRcMode = SimulatedRemoteConfigMode.Default;
        private string _simForcedVariant = string.Empty;
        private string _traceFilterOpId = string.Empty;

        // Save Inspector state
        private string _saveInspectDir = string.Empty;
        private System.Collections.Generic.List<InspectedSaveFrame> _inspectedFrames = new System.Collections.Generic.List<InspectedSaveFrame>();
        private int _selectedFrameIndex = -1;
        private int _selectedRecordIndex = -1;
        private int _editSchemaVersion = 1;
        private string _editPayloadBase64 = string.Empty;

        [MenuItem("HCGF/Studio/Open HCGF Studio")]
        public static void Open()
        {
            var win = GetWindow<HCGFStudioHubWindow>("HCGF Studio");
            win.minSize = new Vector2(840, 560);
        }

        [MenuItem("HCGF/Studio/Open Save Inspector")]
        public static void OpenSaveInspector()
        {
            var win = GetWindow<HCGFStudioHubWindow>("HCGF Studio");
            win.minSize = new Vector2(840, 560);
            win._tab = 5;
            win.RefreshSaveInspection();
        }

        private string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private void OnEnable() => RefreshWorkspaceCache();

        private void RefreshWorkspaceCache()
        {
            _cachedProfile = ProjectLockManager.ReadProfile(ProjectRoot) ?? new GameProfileManifest();
            _cachedCatalog = ModuleCatalogDiscovery.Discover(ProjectRoot);
            _cachedPlatformProfiles = TargetPlatformSyncEngine.LoadAllProfiles(ProjectRoot);
            _cachedConfigSource = ConfigPipelineEngine.DetectConfigSource(ProjectRoot, null);
        }

        private void OnGUI()
        {
            _tab = GUILayout.Toolbar(_tab, Tabs);
            EditorGUILayout.Space(6);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            switch (_tab)
            {
                case 0: DrawDashboard(); break;
                case 1: DrawConfigAndResources(); break;
                case 2: DrawPlatformsAndRelease(); break;
                case 3: DrawSimulationCenter(); break;
                case 4: DrawDiagnostics(); break;
                case 5: DrawSaveInspector(); break;
                case 6: DrawDoctor(); break;
                case 7: DrawUpgrade(); break;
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
            if (_cachedProfile == null || _cachedCatalog == null) RefreshWorkspaceCache();
            var prof = _cachedProfile;
            var cat = _cachedCatalog;
            EditorGUILayout.LabelField($"HCGF Ultra Workbench — {prof.DisplayName} ({prof.GameId})", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                $"Preset: {prof.Preset} | ConfigSource: {prof.ConfigSource} | Active Modules: {cat.Modules.Count(m => m.State == "Registered")}/{cat.Modules.Count} | Providers: {cat.Providers.Count}",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Refresh View")) RefreshWorkspaceCache();
            if (GUILayout.Button("Create Game Wizard")) CreateGameWizardWindow.Open();
            if (GUILayout.Button("Manage Modules")) ManageModulesWindow.Open();
            if (GUILayout.Button("Setup Boot Scene")) BootSceneBuilderMenu.CreateOrOpenBootScene();
            if (GUILayout.Button("Refresh Lock"))
            {
                var m = ProjectLockManager.GenerateAndWriteAll(ProjectRoot);
                RefreshWorkspaceCache();
                _status = $"Refreshed lock ({m.ResolvedModules.Count} active modules, {m.ManagedGeneratedFiles.Count} managed files).";
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Stage Evolution (Prototype -> IAA -> Hybrid)", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Preview: Prototype")) _pendingStagePlan = StageUpgradeEngine.PlanUpgrade(ProjectRoot, GamePresetKind.Prototype);
                if (GUILayout.Button("Preview: IAA")) _pendingStagePlan = StageUpgradeEngine.PlanUpgrade(ProjectRoot, GamePresetKind.Iaa);
                if (GUILayout.Button("Preview: Hybrid")) _pendingStagePlan = StageUpgradeEngine.PlanUpgrade(ProjectRoot, GamePresetKind.Hybrid);
                EditorGUILayout.EndHorizontal();

                if (_pendingStagePlan != null)
                {
                    var msg = _pendingStagePlan.AlreadySatisfied
                        ? $"Project already satisfies {_pendingStagePlan.TargetStage} stage."
                        : $"Upgrade {_pendingStagePlan.CurrentStage} -> {_pendingStagePlan.TargetStage} | Enable: {string.Join(", ", _pendingStagePlan.ModulesToEnable)}";
                    EditorGUILayout.HelpBox(msg, _pendingStagePlan.CanApply ? MessageType.Info : MessageType.Error);
                    foreach (var w in _pendingStagePlan.Warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
                    foreach (var b in _pendingStagePlan.Blockers) EditorGUILayout.HelpBox(b, MessageType.Error);
                    using (new EditorGUI.DisabledScope(!_pendingStagePlan.CanApply || _pendingStagePlan.AlreadySatisfied))
                    {
                        if (GUILayout.Button($"Apply Upgrade to {_pendingStagePlan.TargetStage}"))
                        {
                            var res = StageUpgradeEngine.ApplyUpgrade(ProjectRoot, _pendingStagePlan, _pendingStagePlan.PreviewToken);
                            _status = res.Succeeded ? res.Summary : string.Join("; ", res.Errors);
                            _pendingStagePlan = null;
                            RefreshWorkspaceCache();
                            AssetDatabase.Refresh();
                        }
                    }
                }
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Create Feature (v2 Zero-Wiring Vertical Slice + Auto Prefab)", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                _newFeatureName = EditorGUILayout.TextField("Feature Name (PascalCase)", _newFeatureName);
                _newFeatureWithSave = EditorGUILayout.Toggle("Generate [HcgfSave] Model", _newFeatureWithSave);
                _newFeatureWithUi = EditorGUILayout.Toggle("Generate 2-File UI + Auto Prefab", _newFeatureWithUi);
                if (GUILayout.Button("Generate Feature Slice"))
                {
                    var res = GameScaffoldingEngine.CreateFeature(ProjectRoot, _newFeatureName, _newFeatureWithUi, withSaveModel: _newFeatureWithSave);
                    if (res.Succeeded && _newFeatureWithUi)
                        StudioPostCompileHook.QueueFeaturePrefab(_newFeatureName);
                    else
                        AssetDatabase.Refresh();
                    _status = res.Succeeded
                        ? $"Created v2 feature '{_newFeatureName}' ({res.CreatedFiles.Count} files). Prefab attaches automatically after script compile."
                        : string.Join("; ", res.Errors);
                    RefreshWorkspaceCache();
                }
            }
        }

        private void DrawConfigAndResources()
        {
            EditorGUILayout.LabelField("Config Center (JSON / Luban Pipeline)", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.LabelField($"Detected Config Source: {_cachedConfigSource}");
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Verify Drift (--check)"))
                {
                    var res = ConfigPipelineEngine.Export(ProjectRoot, ConfigProjectionTarget.Client, checkOnly: true);
                    _status = res.Succeeded ? $"Config check PASSED ({res.GeneratedFiles.Count} files, 0 drift)." : string.Join("; ", res.Errors);
                }
                if (GUILayout.Button("Export Client Configs"))
                {
                    var res = ConfigPipelineEngine.Export(ProjectRoot, ConfigProjectionTarget.Client, checkOnly: false);
                    _status = res.Succeeded ? $"Exported {res.GeneratedFiles.Count} client config file(s)." : string.Join("; ", res.Errors);
                    AssetDatabase.Refresh();
                }
                if (GUILayout.Button("Export Server Projection"))
                {
                    var res = ConfigPipelineEngine.Export(ProjectRoot, ConfigProjectionTarget.Server, checkOnly: false);
                    _status = res.Succeeded ? $"Exported {res.GeneratedFiles.Count} server config file(s)." : string.Join("; ", res.Errors);
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Resource Center (Active Asset Leases)", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                if (HcgfLiveDiagnosticsBridge.QueryAssetLeases != null)
                {
                    var leases = HcgfLiveDiagnosticsBridge.QueryAssetLeases();
                    if (leases == null || leases.Count == 0)
                        EditorGUILayout.LabelField("(0 active asset leases)");
                    else
                        foreach (var l in leases) EditorGUILayout.LabelField(l, EditorStyles.miniLabel);
                }
                else
                {
                    EditorGUILayout.LabelField("(Enter PlayMode to inspect live IAssets reference counts & leases)");
                }
            }
        }

        private void DrawPlatformsAndRelease()
        {
            if (_cachedProfile == null || _cachedPlatformProfiles == null) RefreshWorkspaceCache();
            var prof = _cachedProfile;
            var gameSlug = string.IsNullOrWhiteSpace(prof.DisplayName) ? "HcgfGame" : prof.DisplayName.Replace(" ", "");
            var profiles = _cachedPlatformProfiles;

            EditorGUILayout.LabelField($"Platform Manager — Target Slug: {gameSlug} ({profiles.Count} Profiles)", EditorStyles.boldLabel);
            foreach (var p in profiles)
            {
                EditorGUILayout.BeginHorizontal("box");
                EditorGUILayout.LabelField(p.Platform, EditorStyles.boldLabel, GUILayout.Width(130));
                EditorGUILayout.LabelField($"{p.ThreadingModel} | Storage<={p.StorageLimitMb}MB | Mem<={p.MemoryBudgetMb}MB | {p.IapProtocolFamily}");
                if (GUILayout.Button("Sync Target", GUILayout.Width(95)))
                {
                    var rep = TargetPlatformSyncEngine.SyncToTargetPlatform(ProjectRoot, gameSlug, p.Platform);
                    _status = rep.Succeeded
                        ? $"Synced {rep.CopiedFiles} files (pruned {rep.PrunedFiles}) to {rep.TargetDirectory} (preserved {rep.PreservedProtectedFiles.Count} protected items)."
                        : string.Join("; ", rep.Errors);
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Build & Release Preflight Gate", EditorStyles.boldLabel);
            if (GUILayout.Button("Run Release Preflight (Doctor Release Mode + Build Preprocessor + Config + Profiles)", GUILayout.Height(26)))
            {
                var doc = ProjectDoctorEngine.RunAll(ProjectRoot, releaseMode: true);
                _doctorReport = doc;
                var prepErrors = HcgfBuildPreprocessor.ValidateProjectForBuild(ProjectRoot, isDevelopmentBuild: false);
                if (doc.Passed && prepErrors.Count == 0)
                    _status = $"Release Preflight PASSED (0 errors, {doc.WarningCount} warnings).";
                else
                    _status = $"Release Preflight BLOCKED ({doc.ErrorCount + prepErrors.Count} errors). Open Doctor tab for details.";
            }
        }

        private void DrawSimulationCenter()
        {
            EditorGUILayout.LabelField("7-Domain Simulation Center (Ch 18 Live PlayMode Fault Injection)", EditorStyles.boldLabel);
            var hasFaultBridge = HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot != null;
            if (!Application.isPlaying || !hasFaultBridge)
                EditorGUILayout.HelpBox("Enter PlayMode with HCGF.Debug or Flagship active to inject live faults across all 7 domains.", MessageType.Info);

            using (new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.LabelField("1. Identity & Login", EditorStyles.miniBoldLabel);
                _simIdentity = (SimulatedIdentityMode)EditorGUILayout.EnumPopup("Identity (host opt-in)", _simIdentity);

                EditorGUILayout.LabelField("2. Network & BFF / Cloud", EditorStyles.miniBoldLabel);
                _simOffline = EditorGUILayout.Toggle("Simulate Offline", _simOffline);
                _simLatencyMs = EditorGUILayout.IntSlider("Artificial Latency (ms)", _simLatencyMs, 0, 5000);
                _simNetworkTimeout = EditorGUILayout.Toggle("Force Network Timeout", _simNetworkTimeout);
                _simBff503 = EditorGUILayout.Toggle("Force BFF 503 Unavailable", _simBff503);
                _simCloud409 = EditorGUILayout.Toggle("Force Cloud Save CAS 409", _simCloud409);

                EditorGUILayout.LabelField("3. Ads", EditorStyles.miniBoldLabel);
                _simAdOutcome = (SimulatedAdOutcome)EditorGUILayout.EnumPopup("Ad Outcome", _simAdOutcome);
                _simAdCallback = (SimulatedAdCallbackMode)EditorGUILayout.EnumPopup("Ad Callback Mode", _simAdCallback);

                EditorGUILayout.LabelField("4. Purchases / IAP", EditorStyles.miniBoldLabel);
                _simPurchaseOutcome = (SimulatedPurchaseOutcome)EditorGUILayout.EnumPopup("Purchase Outcome", _simPurchaseOutcome);
                _simConfirmOutcome = (SimulatedConfirmOutcome)EditorGUILayout.EnumPopup("BFF Verify/Confirm Outcome", _simConfirmOutcome);
                _simWxIosDisabled = EditorGUILayout.Toggle("WeChat iOS Direct IAP Disabled", _simWxIosDisabled);

                EditorGUILayout.LabelField("5. Storage / Save", EditorStyles.miniBoldLabel);
                _simStorageCap = (SimulatedStorageCapacity)EditorGUILayout.EnumPopup("Storage Capacity", _simStorageCap);
                _simStorageCommit = (SimulatedStorageCommitMode)EditorGUILayout.EnumPopup("Storage Commit Mode", _simStorageCommit);

                EditorGUILayout.LabelField("6. Trusted Clock", EditorStyles.miniBoldLabel);
                _simClockOffsetSec = EditorGUILayout.LongField("Clock Offset (seconds)", _simClockOffsetSec);

                EditorGUILayout.LabelField("7. Remote Config & A/B Experiments", EditorStyles.miniBoldLabel);
                _simRcMode = (SimulatedRemoteConfigMode)EditorGUILayout.EnumPopup("Remote Config Mode", _simRcMode);
                _simForcedVariant = EditorGUILayout.TextField("Forced Experiment Variant", _simForcedVariant);

                EditorGUILayout.BeginHorizontal();
                GUI.enabled = hasFaultBridge;
                if (GUILayout.Button("Apply 7-Domain Snapshot"))
                {
                    HcgfLiveDiagnosticsBridge.ApplyFaultSnapshot?.Invoke(new SimulationFaultSnapshot(
                        _simOffline, _simLatencyMs, _simBff503, _simCloud409, _simWxIosDisabled, _simClockOffsetSec * 1000L,
                        _simIdentity, _simNetworkTimeout, _simAdOutcome, _simAdCallback, _simPurchaseOutcome,
                        _simConfirmOutcome, _simStorageCap, _simStorageCommit, _simRcMode, _simForcedVariant));
                    _status = "Applied 7-domain SimulationFaultSnapshot to live runtime.";
                }
                if (GUILayout.Button("Clear All Faults"))
                {
                    _simIdentity = SimulatedIdentityMode.Normal; _simOffline = false; _simLatencyMs = 0; _simNetworkTimeout = false;
                    _simBff503 = false; _simCloud409 = false; _simAdOutcome = SimulatedAdOutcome.Success; _simAdCallback = SimulatedAdCallbackMode.Normal;
                    _simPurchaseOutcome = SimulatedPurchaseOutcome.Success; _simConfirmOutcome = SimulatedConfirmOutcome.Success;
                    _simWxIosDisabled = false; _simStorageCap = SimulatedStorageCapacity.Normal; _simStorageCommit = SimulatedStorageCommitMode.Normal;
                    _simClockOffsetSec = 0; _simRcMode = SimulatedRemoteConfigMode.Default; _simForcedVariant = string.Empty;
                    HcgfLiveDiagnosticsBridge.ClearFaults?.Invoke();
                    _status = "Cleared all live simulation faults.";
                }
                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawDiagnostics()
        {
            EditorGUILayout.LabelField("OperationTracer Timeline Inspector", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                _traceFilterOpId = EditorGUILayout.TextField("Filter by OperationId", _traceFilterOpId);
                var lines = HcgfLiveDiagnosticsBridge.QueryOperationTraces?.Invoke(_traceFilterOpId);
                if (lines == null || lines.Count == 0) EditorGUILayout.LabelField("(No matching trace entries)");
                else for (var i = Math.Max(0, lines.Count - 20); i < lines.Count; i++) EditorGUILayout.LabelField(lines[i], EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Last AdDecisionTrace", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                var traceLines = HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace?.Invoke();
                if (traceLines == null || traceLines.Count == 0) EditorGUILayout.LabelField("(No interstitial decision evaluated yet)");
                else for (var i = 0; i < traceLines.Count; i++) EditorGUILayout.LabelField(traceLines[i], EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Dual-Ledger Economy Audit Trail", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                var rows = HcgfLiveDiagnosticsBridge.QueryEconomyLedger?.Invoke();
                if (rows == null || rows.Count == 0) EditorGUILayout.LabelField("(No economy ledger entries)");
                else for (var i = Math.Max(0, rows.Count - 20); i < rows.Count; i++) EditorGUILayout.LabelField(rows[i], EditorStyles.miniLabel);
            }
        }

        private void RefreshSaveInspection()
        {
            if (string.IsNullOrWhiteSpace(_saveInspectDir))
                _saveInspectDir = Path.Combine(Application.persistentDataPath, "hcgf_saves");
            _inspectedFrames = SaveBucketInspector.ScanSaveDirectory(_saveInspectDir);
            if (_selectedFrameIndex >= _inspectedFrames.Count)
                _selectedFrameIndex = _inspectedFrames.Count > 0 ? 0 : -1;
            _selectedRecordIndex = -1;
        }

        private void DrawSaveInspector()
        {
            if (string.IsNullOrWhiteSpace(_saveInspectDir))
                _saveInspectDir = Path.Combine(Application.persistentDataPath, "hcgf_saves");

            EditorGUILayout.LabelField("Live PlayMode Save Buckets", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                var liveLines = HcgfLiveDiagnosticsBridge.QuerySaveBuckets?.Invoke();
                if (liveLines == null || liveLines.Count == 0)
                    EditorGUILayout.LabelField("(Enter PlayMode to view live sequences, dirty coalesced counts, and recovery state)");
                else
                    for (var i = 0; i < liveLines.Count; i++) EditorGUILayout.LabelField(liveLines[i], EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Four-Bucket Binary Save Inspector (.hcgf CRC32 Editor & Migration Tester)", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.BeginHorizontal();
                _saveInspectDir = EditorGUILayout.TextField("Saves Root", _saveInspectDir);
                if (GUILayout.Button("Scan", GUILayout.Width(64))) RefreshSaveInspection();
                if (GUILayout.Button("Backup", GUILayout.Width(64)))
                {
                    var dst = _saveInspectDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    var count = SaveBucketInspector.BackupSaveDirectory(_saveInspectDir, dst);
                    _status = $"Backed up {count} .hcgf slot file(s) to {dst}.";
                }
                EditorGUILayout.EndHorizontal();

                if (_inspectedFrames.Count == 0)
                {
                    EditorGUILayout.LabelField("(No .hcgf files scanned yet — click Scan or run the game once)");
                    return;
                }

                for (var i = 0; i < _inspectedFrames.Count; i++)
                {
                    var f = _inspectedFrames[i];
                    EditorGUILayout.BeginHorizontal();
                    var badge = f.IsValid ? $"[OK] {f.BucketName} seq={f.Sequence} rec={f.Records.Count}" : $"[CORRUPT] {f.Error}";
                    var label = $"{f.RelativePath}  |  {badge} ({f.RawLength} B)";
                    if (GUILayout.Toggle(_selectedFrameIndex == i, label, "Button"))
                    {
                        if (_selectedFrameIndex != i) { _selectedFrameIndex = i; _selectedRecordIndex = -1; }
                    }
                    EditorGUILayout.EndHorizontal();
                }

                if (_selectedFrameIndex < 0 || _selectedFrameIndex >= _inspectedFrames.Count)
                    return;

                var sel = _inspectedFrames[_selectedFrameIndex];
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField($"Selected Frame: {sel.RelativePath} | CRC32=0x{sel.StoredCrc32:X8}", EditorStyles.boldLabel);

                EditorGUILayout.BeginHorizontal();
                if (sel.IsValid && GUILayout.Button("Export JSON Snapshot"))
                {
                    var outPath = EditorUtility.SaveFilePanel("Export Save Snapshot JSON", _saveInspectDir, Path.GetFileNameWithoutExtension(sel.FilePath) + ".json", "json");
                    if (!string.IsNullOrEmpty(outPath))
                    {
                        File.WriteAllText(outPath, SaveBucketInspector.ExportJsonSnapshot(sel));
                        _status = $"Exported JSON snapshot to {outPath}.";
                    }
                }
                if (GUILayout.Button("Import JSON into This Slot"))
                {
                    var inPath = EditorUtility.OpenFilePanel("Import Save Snapshot JSON", _saveInspectDir, "json");
                    if (!string.IsNullOrEmpty(inPath) && File.Exists(inPath))
                    {
                        try
                        {
                            var imported = SaveBucketInspector.ImportJsonSnapshot(File.ReadAllText(inPath));
                            SaveBucketInspector.WriteEditedFrame(sel.FilePath, imported.Bucket, imported.Sequence, imported.Records);
                            RefreshSaveInspection();
                            _status = $"Imported snapshot into {sel.RelativePath} (seq={imported.Sequence}, records={imported.Records.Count}).";
                        }
                        catch (Exception ex) { _status = "Import failed: " + ex.Message; }
                    }
                }
                EditorGUILayout.EndHorizontal();

                if (!sel.IsValid)
                {
                    EditorGUILayout.HelpBox(sel.Error, MessageType.Error);
                    return;
                }

                for (var r = 0; r < sel.Records.Count; r++)
                {
                    var rec = sel.Records[r];
                    var hex = SaveBucketInspector.FormatHexPreview(rec.Payload, 16);
                    var recLabel = $"{rec.SaveKey} (v{rec.SchemaVersion}, {rec.Payload.Length}B)  {hex}";
                    if (GUILayout.Toggle(_selectedRecordIndex == r, recLabel, "Button"))
                    {
                        if (_selectedRecordIndex != r)
                        {
                            _selectedRecordIndex = r;
                            _editSchemaVersion = rec.SchemaVersion;
                            _editPayloadBase64 = Convert.ToBase64String(rec.Payload ?? Array.Empty<byte>());
                        }
                    }
                }

                if (_selectedRecordIndex >= 0 && _selectedRecordIndex < sel.Records.Count)
                {
                    var targetRec = sel.Records[_selectedRecordIndex];
                    EditorGUILayout.Space(4);
                    EditorGUILayout.LabelField($"Edit Record: {targetRec.SaveKey} (recomputes IEEE CRC32 & bumps Sequence)", EditorStyles.miniBoldLabel);
                    EditorGUILayout.LabelField("ASCII Preview: " + SaveBucketInspector.FormatAsciiPreview(targetRec.Payload), EditorStyles.miniLabel);
                    _editSchemaVersion = EditorGUILayout.IntField("SchemaVersion (for migration test)", _editSchemaVersion);
                    _editPayloadBase64 = EditorGUILayout.TextField("Payload (Base64)", _editPayloadBase64);
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Apply & Re-Encode Frame"))
                    {
                        try
                        {
                            targetRec.SchemaVersion = Math.Max(1, _editSchemaVersion);
                            targetRec.Payload = string.IsNullOrWhiteSpace(_editPayloadBase64)
                                ? Array.Empty<byte>()
                                : Convert.FromBase64String(_editPayloadBase64.Trim());
                            SaveBucketInspector.WriteEditedFrame(sel.FilePath, sel.Bucket, sel.Sequence + 1, sel.Records);
                            RefreshSaveInspection();
                            _status = $"Updated '{targetRec.SaveKey}' (v{targetRec.SchemaVersion}) and re-encoded {sel.RelativePath} with valid CRC32.";
                        }
                        catch (Exception ex) { _status = "Save edit failed: " + ex.Message; }
                    }
                    if (GUILayout.Button("Delete Record From Frame"))
                    {
                        sel.Records.RemoveAt(_selectedRecordIndex);
                        SaveBucketInspector.WriteEditedFrame(sel.FilePath, sel.Bucket, sel.Sequence + 1, sel.Records);
                        _selectedRecordIndex = -1;
                        RefreshSaveInspection();
                        _status = $"Removed '{targetRec.SaveKey}' and re-encoded {sel.RelativePath}.";
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }
        }

        private void DrawDoctor()
        {
            EditorGUILayout.BeginHorizontal();
            _doctorReleaseMode = EditorGUILayout.ToggleLeft("Strict Release Mode (DevSim = Error)", _doctorReleaseMode, GUILayout.Width(260));
            if (GUILayout.Button("Run 10-Dimension Doctor", GUILayout.Height(24)))
                _doctorReport = ProjectDoctorEngine.RunAll(ProjectRoot, _doctorReleaseMode);
            if (GUILayout.Button("Apply Safe Auto-Fixes", GUILayout.Height(24)))
            {
                var fixes = ProjectDoctorEngine.ApplySafeAutoFixes(ProjectRoot);
                _doctorReport = ProjectDoctorEngine.RunAll(ProjectRoot, _doctorReleaseMode);
                _status = fixes.Count == 0 ? "No mechanical issues required auto-fix." : "Auto-fixed: " + string.Join("; ", fixes);
                AssetDatabase.Refresh();
            }
            EditorGUILayout.EndHorizontal();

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

        private void DrawUpgrade()
        {
            EditorGUILayout.LabelField("Cross-Version Framework Upgrade (Shadow-Staged & Recoverable)", EditorStyles.boldLabel);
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
                AssetDatabase.Refresh();
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
#endif
