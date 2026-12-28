using UnityEditor;
using WeChatWASM;
using System.IO;
public static class OrbitWX
{
    public static void Configure()
    {
        var target = BuildTargetGroup.WebGL;
        var defs = PlayerSettings.GetScriptingDefineSymbolsForGroup(target);
        if (!defs.Contains("HCGF_HAS_WECHAT_SDK"))
            PlayerSettings.SetScriptingDefineSymbolsForGroup(target, defs + ";HCGF_HAS_WECHAT_SDK");
    }

    public static void Export()
    {
        // Only the isolated copy gets the SDK's WebGL input override. Persist it before
        // building so Unity's incremental scene cache cannot reuse the unpatched scene.
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Game/Scenes/OrbitMergeFlagship.unity");
        var input = UnityEngine.Object.FindObjectOfType<UnityEngine.EventSystems.StandaloneInputModule>();
        if (!input) throw new InvalidDataException("OrbitMergeFlagship has no StandaloneInputModule.");
        if (!input.TryGetComponent<WXTouchInputOverride>(out _))
        {
            input.gameObject.AddComponent<WXTouchInputOverride>();
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
                throw new IOException("Failed to bind WeChat input");
        }
        UnityEngine.Debug.Log("[OrbitMerge] WeChat input bound to " + input.name);
        var settings = WXConvertCore.config;
        settings.ProjectConf.DST = Path.GetFullPath("BuildWX");
        settings.ProjectConf.relativeDST = "BuildWX";
        settings.ProjectConf.Appid = System.Environment.GetEnvironmentVariable("WECHAT_APP_ID") ?? "touristappid";
        settings.ProjectConf.CDN = "http://127.0.0.1:18765";
        settings.CompileOptions.DevelopBuild = true;
        // Keep performance monitoring. Its modal can intercept simulator input after dismissal.
        settings.CompileOptions.showMonitorSuggestModal =
            System.Environment.GetEnvironmentVariable("ORBIT_WX_SUGGEST_MODAL") == "1";
        settings.CompileOptions.Webgl2 = true;
        settings.CompileOptions.brotliMT = false;
        settings.ProjectConf.compressDataPackage = false;
        settings.ProjectConf.assetLoadType = 1;
        // SDK cache cap in MiB, extra cleanup target in bytes. Leave headroom for saves.
        settings.ProjectConf.maxStorage = 8;
        settings.ProjectConf.defaultReleaseSize = 1024 * 1024;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        var result = WXConvertCore.DoExport();
        if ((int)result != 0) throw new System.Exception(result.ToString());
    }
}
