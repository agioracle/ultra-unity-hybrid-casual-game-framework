using System;
using System.IO;
using TTSDK.Tool;
using UnityEditor;
using UnityEngine.Rendering;

public static class OrbitTT
{
    public static void Configure()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORBIT_TT_EDITOR_JSON_DLL")))
        {
            var plugin = AssetImporter.GetAtPath("Assets/Editor/Newtonsoft.Json.dll") as PluginImporter;
            if (plugin == null || !plugin.GetCompatibleWithEditor() || plugin.GetCompatibleWithPlatform(BuildTarget.WebGL))
                throw new InvalidOperationException("TTSDK Editor dependency must be available only to the editor.");
            UnityEngine.Debug.Log("[OrbitTT] Newtonsoft.Json verified for Editor, excluded from WebGL.");
        }
        var target = BuildTargetGroup.WebGL;
        var defs = PlayerSettings.GetScriptingDefineSymbolsForGroup(target);
        if (!defs.Contains("HCGF_HAS_DOUYIN_SDK"))
            PlayerSettings.SetScriptingDefineSymbolsForGroup(target, defs + ";HCGF_HAS_DOUYIN_SDK");
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
    }

    public static void Export()
    {
        var config = StarkBuilderSettings.LoadSettings();
        config.OutputDir = Path.GetFullPath("BuildTT");
        config.appId = Environment.GetEnvironmentVariable("DOUYIN_APP_ID") ?? "";
        config.isDevBuild = true;
        config.isOldBuildFormat = false;
        config.buildOptions = BuildOptions.Development;
        config.framework = Framework.Wasm;
        config.wasmSubFramework = WasmSubFramework.WebGL;
        config.isWebGL2 = true;
        config.wasmMemorySize = 256;
        config.dataLoadType = DataLoadType.Package;
        config.needCompress = false;
        config.Save();
        var status = DouyinBuilder.BuildWebGL(config);
        // TTSDK may return normally even when Unity refused to compile the player.
        if (!status.Success || status.Cancelled)
            throw new InvalidOperationException("TTSDK WebGL export failed: " + status.ErrorMessage, status.Exception);
        UnityEngine.Debug.Log("Orbit TT WebGL export succeeded.");
    }
}
