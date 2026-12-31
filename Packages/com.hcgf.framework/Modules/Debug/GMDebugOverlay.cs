#if UNITY_5_3_OR_NEWER && (UNITY_EDITOR || DEVELOPMENT_BUILD)
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Lifecycle;
using UnityEngine;

namespace HCGF.Debug
{
    /// <summary>
    /// SafeArea + High-DPI adaptive in-game GM debug overlay:
    /// - FPS / managed MB toggle pill positioned inside Screen.safeArea
    /// - 4 live tabs: GM Commands (with parameterized input), Save &amp; Economy, Ads &amp; Traces, Asset Leases
    /// - Compiled strictly out of Release builds.
    /// </summary>
    public sealed class GMDebugOverlay : MonoBehaviour
    {
        private static readonly string[] TabNames = { "GM", "Save/Eco", "Ads/Trace", "Assets" };

        private DebugCommandRegistry _registry;
        private IMemoryPressureService _memory;
        private readonly Dictionary<string, string> _argInputs = new Dictionary<string, string>(StringComparer.Ordinal);
        private bool _expanded;
        private int _tab;
        private float _fpsSmooth = 60f;
        private float _nextHudRefresh;
        private string _hudText = "GM | 60 FPS | 0.0 MB";
        private Vector2 _scroll;

        public void Bind(DebugCommandRegistry registry, IMemoryPressureService memory = null)
        {
            _registry = registry;
            _memory = memory;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (dt > 0.0001f)
                _fpsSmooth = Mathf.Lerp(_fpsSmooth, 1f / dt, 0.1f);
            if (Time.unscaledTime >= _nextHudRefresh)
            {
                _nextHudRefresh = Time.unscaledTime + 0.25f;
                var mb = System.GC.GetTotalMemory(false) / (1024f * 1024f);
                _hudText = $"GM | {_fpsSmooth:F0} FPS | {mb:F1} MB";
            }
        }

        private void OnGUI()
        {
            var prevMatrix = GUI.matrix;
            var scale = ComputeUiScale();
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            try
            {
                var safe = Screen.safeArea;
                var screenH = Mathf.Max(1f, Screen.height);
                var safeLeft = safe.x / scale;
                var safeTop = (screenH - (safe.y + safe.height)) / scale;
                var safeWidth = Mathf.Max(220f, safe.width / scale);
                var safeHeight = Mathf.Max(240f, safe.height / scale);

                var x = safeLeft + 8f;
                var y = safeTop + 8f;
                var pillW = Mathf.Min(210f, safeWidth - 16f);

                if (GUI.Button(new Rect(x, y, pillW, 34f), _hudText))
                    _expanded = !_expanded;

                if (!_expanded) return;

                var panelW = Mathf.Min(360f, safeWidth - 16f);
                var panelH = Mathf.Min(460f, safeHeight - 54f);
                GUILayout.BeginArea(new Rect(x, y + 40f, panelW, panelH), GUI.skin.box);
                _tab = GUILayout.Toolbar(_tab, TabNames);
                _scroll = GUILayout.BeginScrollView(_scroll);

                switch (_tab)
                {
                    case 0: DrawCommandsTab(); break;
                    case 1: DrawSaveAndEconomyTab(); break;
                    case 2: DrawAdsAndTracesTab(); break;
                    case 3: DrawAssetsTab(); break;
                }

                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally
            {
                GUI.matrix = prevMatrix;
            }
        }

        private void DrawCommandsTab()
        {
            if (_memory != null && GUILayout.Button("Trigger Low Memory Trim", GUILayout.Height(28f)))
                _memory.TrimMemoryAsync(2).Forget();

            if (_registry == null || _registry.Commands.Count == 0)
            {
                GUILayout.Label("(No GM commands registered)");
                return;
            }

            for (var i = 0; i < _registry.Commands.Count; i++)
            {
                var cmd = _registry.Commands[i];
                if (cmd.HasArgument)
                {
                    var key = cmd.Group + ":" + cmd.Label;
                    if (!_argInputs.TryGetValue(key, out var val))
                        val = cmd.DefaultArgument ?? string.Empty;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"[{cmd.Group}] {cmd.Label}", GUILayout.Width(135f));
                    val = GUILayout.TextField(val);
                    _argInputs[key] = val;
                    if (GUILayout.Button("Run", GUILayout.Width(48f)))
                        cmd.ParameterizedCallback?.Invoke(val);
                    GUILayout.EndHorizontal();
                }
                else if (GUILayout.Button($"[{cmd.Group}] {cmd.Label}", GUILayout.Height(26f)))
                {
                    cmd.Callback?.Invoke();
                }
            }
        }

        private static void DrawSaveAndEconomyTab()
        {
            GUILayout.Label("-- Save Buckets --");
            DrawLines(HcgfLiveDiagnosticsBridge.QuerySaveBuckets?.Invoke(), "(No live save state)");
            GUILayout.Space(6f);
            GUILayout.Label("-- Dual-Ledger Economy (Recent) --");
            DrawTailLines(HcgfLiveDiagnosticsBridge.QueryEconomyLedger?.Invoke(), 15, "(No economy entries)");
        }

        private static void DrawAdsAndTracesTab()
        {
            GUILayout.Label("-- Last AdDecisionTrace --");
            DrawLines(HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace?.Invoke(), "(No ad decision evaluated)");
            GUILayout.Space(6f);
            GUILayout.Label("-- OperationTracer (Recent) --");
            DrawTailLines(HcgfLiveDiagnosticsBridge.QueryOperationTraces?.Invoke(string.Empty), 15, "(No traces)");
        }

        private static void DrawAssetsTab()
        {
            GUILayout.Label("-- Active Asset Leases --");
            DrawLines(HcgfLiveDiagnosticsBridge.QueryAssetLeases?.Invoke(), "(0 active leases)");
        }

        private static void DrawLines(IReadOnlyList<string> lines, string emptyLabel)
        {
            if (lines == null || lines.Count == 0) { GUILayout.Label(emptyLabel); return; }
            for (var i = 0; i < lines.Count; i++)
                GUILayout.Label(lines[i]);
        }

        private static void DrawTailLines(IReadOnlyList<string> lines, int maxCount, string emptyLabel)
        {
            if (lines == null || lines.Count == 0) { GUILayout.Label(emptyLabel); return; }
            var start = Math.Max(0, lines.Count - maxCount);
            for (var i = start; i < lines.Count; i++)
                GUILayout.Label(lines[i]);
        }

        private static float ComputeUiScale()
        {
            var shortSide = Mathf.Min(Screen.width, Screen.height);
            var scale = shortSide / 420f;
            if (Screen.dpi > 0f)
                scale = Mathf.Max(scale, Screen.dpi / 160f);
            return Mathf.Clamp(scale, 1f, 3f);
        }
    }
}
#endif
