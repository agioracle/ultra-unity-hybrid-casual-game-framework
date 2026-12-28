using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

// Copy to Assets/Editor in an isolated Orbit export project with its SDK installed.
public static class OrbitPlayerPreflight
{
    public static void Run()
    {
        var platform = Environment.GetEnvironmentVariable("ORBIT_MINIGAME");
        if (platform != "WeChat" && platform != "Douyin")
            throw new ArgumentException("ORBIT_MINIGAME must be WeChat or Douyin");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            throw new InvalidOperationException("Expected -buildTarget WebGL");

        var symbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL).Split(';');
        var expected = platform.ToUpperInvariant() + "_MINIGAME";
        var other = platform == "WeChat" ? "Douyin" : "WeChat";
        if (!symbols.Contains(expected) || symbols.Contains(other.ToUpperInvariant() + "_MINIGAME") ||
            symbols.Contains("DEVELOPMENT_BUILD") || symbols.Contains("UNITY_EDITOR"))
            throw new InvalidOperationException("Check WebGL scripting symbols for " + platform);

        var output = "Temp/OrbitPlayer-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(output);
        var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
        {
            group = BuildTargetGroup.WebGL,
            target = BuildTarget.WebGL,
            options = ScriptCompilationOptions.None
        }, output);
        if (result.assemblies == null || result.assemblies.Count == 0)
            throw new InvalidOperationException("Player compilation returned no assemblies");

        var files = Directory.GetFiles(output, "*.dll", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension).ToArray();
        foreach (var name in new[] { "Game.Core", "Game.Features", "Game.Bootstrap",
                     "HCGF.Adapter." + platform + ".Bridge" })
            if (!files.Contains(name))
                throw new InvalidOperationException("Missing Player assembly " + name);
        foreach (var name in new[] { "HCGF.Online.Simulation", "HCGF.Monetization.Simulation",
                     "HCGF.Adapter." + other + ".Bridge" })
            if (files.Contains(name))
                throw new InvalidOperationException("Unexpected Player assembly " + name);

        Debug.Log("[OrbitPlayer] " + platform + " WebGL non-development scripts passed: " +
            string.Join(", ", files.Where(n => n.StartsWith("Game.") || n.StartsWith("HCGF.")).OrderBy(n => n)));
    }
}
