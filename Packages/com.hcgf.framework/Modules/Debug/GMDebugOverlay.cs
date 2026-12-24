#if UNITY_5_3_OR_NEWER && (UNITY_EDITOR || DEVELOPMENT_BUILD)
using HCGF.Contracts.Lifecycle;
using UnityEngine;

namespace HCGF.Debug
{
    /// <summary>
    /// Lightweight in-game GM debug overlay (FPS/MB telemetry, registered GM commands, low-memory trigger).
    /// Compiled strictly out of Release builds.
    /// </summary>
    public sealed class GMDebugOverlay : MonoBehaviour
    {
        private DebugCommandRegistry _registry;
        private IMemoryPressureService _memory;
        private bool _expanded;
        private float _fpsSmooth = 60f;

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
        }

        private void OnGUI()
        {
            var mb = System.GC.GetTotalMemory(false) / (1024f * 1024f);
            if (GUI.Button(new Rect(12, 12, 170, 32), $"GM | {_fpsSmooth:F0} FPS | {mb:F1} MB"))
                _expanded = !_expanded;

            if (!_expanded) return;

            GUILayout.BeginArea(new Rect(12, 50, 260, 360), GUI.skin.box);
            if (_memory != null && GUILayout.Button("Trigger Low Memory Trim"))
                _memory.TrimMemoryAsync(2);

            if (_registry != null)
            {
                for (var i = 0; i < _registry.Commands.Count; i++)
                {
                    var cmd = _registry.Commands[i];
                    if (GUILayout.Button($"[{cmd.Group}] {cmd.Label}"))
                        cmd.Callback?.Invoke();
                }
            }
            GUILayout.EndArea();
        }
    }
}
#endif
