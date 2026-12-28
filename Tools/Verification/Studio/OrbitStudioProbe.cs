using System;
using System.IO;
using HCGF.Studio.Editor;
using HCGF.Tooling.Core.Modules;
using UnityEditor;
using UnityEngine;

// Copy into Assets/Editor of an isolated OrbitMergeFlagship only.
public static class OrbitStudioProbe
{
    static void Open<T>(string menu, string title) where T : EditorWindow
    {
        if (!EditorApplication.ExecuteMenuItem("HCGF/Studio/" + menu))
            throw new InvalidOperationException("Menu missing: " + menu);
        var windows = Resources.FindObjectsOfTypeAll<T>();
        if (windows.Length != 1 || windows[0].titleContent.text != title)
            throw new InvalidOperationException("Unexpected window: " + menu);
        Debug.Log("[OrbitStudio] opened " + title);
        windows[0].Close();
    }

    public static void Verify()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        Open<HCGFStudioHubWindow>("Open HCGF Studio", "HCGF Studio");
        Open<CreateGameWizardWindow>("Create Game Wizard", "HCGF Create Game");
        Open<ManageModulesWindow>("Manage Modules", "HCGF Manage Modules");
        var catalog = ModuleCatalogDiscovery.Discover(root);
        Debug.Log($"[OrbitStudio] modules={catalog.Modules.Count} providers={catalog.Providers.Count}");
        if (catalog.Modules.Count != 13 || catalog.Providers.Count != 30)
            throw new InvalidOperationException("Unexpected Orbit catalog");

        var dev = HcgfBuildPreprocessor.ValidateBuild(root, BuildTarget.WebGL, false);
        var release = HcgfBuildPreprocessor.ValidateBuild(root, BuildTarget.WebGL, true);
        Debug.Log($"[OrbitStudio] development errors={dev.Errors.Count} release errors={release.Errors.Count}");
        foreach (var id in new[] { "hcgf.monetization.ads.sim", "hcgf.monetization.iap.channel.sim" })
        {
            if (!dev.Passed || !dev.Warnings.Exists(w => w.Contains(id)) ||
                release.Passed || !release.Errors.Exists(e => e.Contains(id)))
                throw new InvalidOperationException("Expected development warning and release rejection: " + id);
            Debug.Log("[OrbitStudio] warned in development and blocked in release: " + id);
        }
    }
}
