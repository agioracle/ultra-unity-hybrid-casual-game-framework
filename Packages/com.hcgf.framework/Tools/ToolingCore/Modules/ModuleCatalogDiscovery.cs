using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HCGF.Tooling.Core.Modules
{
    public sealed class CatalogModuleEntry
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string AssemblyName { get; set; }
        public string AsmdefPath { get; set; }
        public string PackageName { get; set; }
        public string PackageRoot { get; set; }
        public string PackageVersion { get; set; }
        public bool IsExternalPackage { get; set; }
        public string Platforms { get; set; } = "All";
        public string SourcePath { get; set; }
        public List<string> Requires { get; set; } = new List<string>();
        public List<string> Provides { get; set; } = new List<string>();
        public List<(string SaveKey, int SchemaVersion)> SaveSchemas { get; set; } = new List<(string, int)>();
        public string State { get; set; } = "Available"; // Available | Installed | Registered | Deactivated
    }

    public sealed class CatalogProviderEntry
    {
        internal string AsmdefPath { get; set; }
        public string ContractName { get; set; }
        public string ContractFullName { get; set; }
        public string ProviderId { get; set; }
        public string Kind { get; set; }
        public string AssemblyName { get; set; }
        public string PackageName { get; set; }
        public string PackageRoot { get; set; }
        public bool IsExternalPackage { get; set; }
        public string Platforms { get; set; } = "All";
        public string SourcePath { get; set; }
        public List<string> Requires { get; set; } = new List<string>();
    }

    public sealed class ModuleCatalogSnapshot
    {
        public List<CatalogModuleEntry> Modules { get; } = new List<CatalogModuleEntry>();
        public List<CatalogProviderEntry> Providers { get; } = new List<CatalogProviderEntry>();
        public HashSet<string> BootstrapAssemblyRefs { get; } = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> DeactivatedModuleIds { get; } = new HashSet<string>(StringComparer.Ordinal);
        // Keep the complete declaration sequence. Roslyn, not a host-only scan, resolves the winner.
        public List<(string Contract, string Id, int Priority, string Guard)> Selections { get; }
            = new List<(string, string, int, string)>();
        public Dictionary<string, List<string>> LockedSaveKeysByModule { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Zero-hardcoding module & provider catalog discovery directly from C# attributes + .asmdef + package.json.
    /// Treats official packages and third-party external UPM packages 100% identically (Scenario D).
    /// </summary>
    public static class ModuleCatalogDiscovery
    {
        private static readonly Regex DeactivateAttrRegex = new Regex(@"\[assembly:\s*HcgfDeactivateModule\(\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex SelectProviderAttrRegex = new Regex(@"\[assembly:\s*HcgfSelectProvider\(\s*typeof\(\s*([^\)]+?)\s*\)\s*,\s*""([^""]+)""(?:\s*,\s*(-?\d+))?", RegexOptions.Compiled);

        public static ModuleCatalogSnapshot Discover(string projectRoot, IEnumerable<string> extraSearchRoots = null)
        {
            var snap = new ModuleCatalogSnapshot();
            var tracked = ProjectLockManager.ReadProfile(projectRoot)?.LocalModulePackages;
            ReadBootstrapState(projectRoot, snap);
            ReadLockedSaveSchemas(projectRoot, snap);

            var searchDirs = new List<(string Dir, bool IsExternal)>();
            foreach (var dir in SourceMetadataScanner.ProjectSourceRoots(projectRoot))
                searchDirs.Add((dir, false));

            if (extraSearchRoots != null)
            {
                foreach (var ext in extraSearchRoots)
                {
                    if (!string.IsNullOrWhiteSpace(ext) && Directory.Exists(ext))
                        searchDirs.Add((Path.GetFullPath(ext), true));
                }
            }

            var seenModules = new HashSet<string>(StringComparer.Ordinal);
            var seenProviders = new HashSet<string>(StringComparer.Ordinal);

            foreach (var (rootDir, isExternal) in searchDirs)
            {
                var modules = SourceMetadataScanner.ScanModulesInDirectory(projectRoot, rootDir);
                foreach (var m in modules)
                {
                    if (!seenModules.Add(m.Id)) continue;
                    var fullSource = Path.IsPathRooted(m.SourcePath)
                        ? m.SourcePath
                        : Path.Combine(projectRoot, m.SourcePath.Replace('/', Path.DirectorySeparatorChar));

                    var (asmName, asmPath) = FindNearestAsmdef(fullSource, rootDir);
                    var (pkgName, pkgVer, pkgRoot) = FindNearestPackage(fullSource, rootDir);
                    var relPath = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, fullSource));

                    var external = isExternal || tracked?.Contains(pkgName) == true;
                    var state = ComputeModuleState(m.Id, asmName, external, snap);
                    snap.Modules.Add(new CatalogModuleEntry
                    {
                        Id = m.Id,
                        DisplayName = m.DisplayName,
                        AssemblyName = asmName ?? string.Empty,
                        AsmdefPath = asmPath != null ? FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, asmPath)) : string.Empty,
                        PackageName = pkgName ?? string.Empty,
                        PackageRoot = pkgRoot ?? string.Empty,
                        PackageVersion = pkgVer ?? "0.0.0",
                        IsExternalPackage = external,
                        Platforms = m.Platforms,
                        SourcePath = relPath,
                        Requires = new List<string>(m.Requires),
                        Provides = new List<string>(m.Provides),
                        SaveSchemas = new List<(string, int)>(m.SaveSchemas),
                        State = state
                    });
                }

                var providers = SourceMetadataScanner.ScanProvidersInDirectory(projectRoot, rootDir);
                foreach (var p in providers)
                {
                    var key = p.ContractName + "|" + p.ProviderId;
                    if (!seenProviders.Add(key)) continue;
                    var fullSource = Path.IsPathRooted(p.SourcePath)
                        ? p.SourcePath
                        : Path.Combine(projectRoot, p.SourcePath.Replace('/', Path.DirectorySeparatorChar));
                    var (asmName, asmPath) = FindNearestAsmdef(fullSource, rootDir);
                    var (pkgName, _, pkgRoot) = FindNearestPackage(fullSource, rootDir);
                    var relPath = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, fullSource));

                    snap.Providers.Add(new CatalogProviderEntry
                    {
                        ContractName = ShortTypeName(p.ContractName),
                        AsmdefPath = asmPath,
                        ContractFullName = p.ContractFullName,
                        ProviderId = p.ProviderId,
                        Kind = p.Kind,
                        AssemblyName = asmName ?? string.Empty,
                        PackageName = pkgName ?? string.Empty,
                        PackageRoot = pkgRoot ?? string.Empty,
                        IsExternalPackage = isExternal || tracked?.Contains(pkgName) == true,
                        Platforms = p.Platforms,
                        SourcePath = relPath,
                        Requires = new List<string>(p.Requires)
                    });
                }
            }

            snap.Modules.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.Ordinal));
            snap.Providers.Sort((a, b) =>
            {
                var c = string.Compare(a.ContractName, b.ContractName, StringComparison.Ordinal);
                return c != 0 ? c : string.Compare(a.ProviderId, b.ProviderId, StringComparison.Ordinal);
            });
            return snap;
        }

        private static string ComputeModuleState(string moduleId, string asmName, bool isExternal, ModuleCatalogSnapshot snap)
        {
            if (snap.DeactivatedModuleIds.Contains(moduleId))
                return "Deactivated";
            if (!string.IsNullOrEmpty(asmName) && snap.BootstrapAssemblyRefs.Contains(asmName))
                return "Registered";
            if (!isExternal)
                return "Installed";
            return "Available";
        }

        private static void ReadBootstrapState(string projectRoot, ModuleCatalogSnapshot snap)
        {
            var asmdefPath = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef");
            if (File.Exists(asmdefPath))
            {
                var text = File.ReadAllText(asmdefPath);
                foreach (var r in ParseJsonStringArray(text, "references"))
                    snap.BootstrapAssemblyRefs.Add(r);
            }

            var compPath = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Generated", "CompositionSelection.g.cs");
            if (File.Exists(compPath))
            {
                var stripped = SourceMetadataScanner.StripComments(File.ReadAllText(compPath));
                var guards = new List<string>();
                foreach (var rawLine in stripped.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = rawLine.Trim();
                    if (line.StartsWith("#if", StringComparison.Ordinal)) { guards.Add(line); continue; }
                    if (line.StartsWith("#endif", StringComparison.Ordinal)) { if (guards.Count > 0) guards.RemoveAt(guards.Count - 1); continue; }
                    if (line.StartsWith("#elif", StringComparison.Ordinal) || line.StartsWith("#else", StringComparison.Ordinal))
                    {
                        if (guards.Count > 0) guards[guards.Count - 1] += " " + line;
                        continue;
                    }
                    var dm = DeactivateAttrRegex.Match(line);
                    if (dm.Success && guards.Count == 0)
                        snap.DeactivatedModuleIds.Add(dm.Groups[1].Value.Trim());

                    var sm = SelectProviderAttrRegex.Match(line);
                    if (sm.Success)
                    {
                        var key = ShortTypeName(sm.Groups[1].Value.Trim());
                        snap.Selections.Add((key, sm.Groups[2].Value.Trim(),
                            int.TryParse(sm.Groups[3].Value, out var priority) ? priority : 0, string.Join(" ", guards)));
                    }
                }
            }
        }

        private static void ReadLockedSaveSchemas(string projectRoot, ModuleCatalogSnapshot snap)
        {
            var lockPath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (!File.Exists(lockPath)) return;
            var obj = ToolingJson.ParseObject(File.ReadAllText(lockPath));
            foreach (var entry in ToolingJson.GetObjectArray(obj, "saveSchemas"))
            {
                var modId = ToolingJson.GetString(entry, "moduleId", string.Empty);
                var key = ToolingJson.GetString(entry, "saveKey", string.Empty);
                if (string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(key)) continue;
                if (!snap.LockedSaveKeysByModule.TryGetValue(modId, out var list))
                {
                    list = new List<string>();
                    snap.LockedSaveKeysByModule[modId] = list;
                }
                if (!list.Contains(key)) list.Add(key);
            }
        }

        internal static List<string> ParseJsonStringArray(string json, string propName)
            => ToolingJson.GetStringArray(ToolingJson.ParseObject(json), propName);

        private static (string Name, string Path) FindNearestAsmdef(string filePath, string stopRoot)
        {
            var dir = Path.GetDirectoryName(filePath);
            var stopFull = Path.GetFullPath(stopRoot);
            while (!string.IsNullOrEmpty(dir))
            {
                var asmdefs = Directory.GetFiles(dir, "*.asmdef", SearchOption.TopDirectoryOnly);
                if (asmdefs.Length > 0)
                {
                    var obj = ToolingJson.ParseObject(File.ReadAllText(asmdefs[0]));
                    var name = ToolingJson.GetString(obj, "name", Path.GetFileNameWithoutExtension(asmdefs[0]));
                    return (name, asmdefs[0]);
                }
                if (string.Equals(Path.GetFullPath(dir), stopFull, StringComparison.OrdinalIgnoreCase))
                    break;
                dir = Path.GetDirectoryName(dir);
            }
            return (null, null);
        }

        private static (string Name, string Version, string Root) FindNearestPackage(string filePath, string stopRoot)
        {
            var dir = Path.GetDirectoryName(filePath);
            var stopFull = Path.GetFullPath(stopRoot);
            while (!string.IsNullOrEmpty(dir))
            {
                var pkg = Path.Combine(dir, "package.json");
                if (File.Exists(pkg))
                {
                    var obj = ToolingJson.ParseObject(File.ReadAllText(pkg));
                    var name = ToolingJson.GetString(obj, "name", Path.GetFileName(dir));
                    var ver = ToolingJson.GetString(obj, "version", "0.0.0");
                    return (name, ver, dir);
                }
                if (string.Equals(Path.GetFullPath(dir), stopFull, StringComparison.OrdinalIgnoreCase))
                    break;
                dir = Path.GetDirectoryName(dir);
            }
            return (null, null, null);
        }

        internal static string ShortTypeName(string typeExpr)
        {
            if (string.IsNullOrWhiteSpace(typeExpr)) return string.Empty;
            var trimmed = typeExpr.Trim();
            var dot = trimmed.LastIndexOf('.');
            return dot >= 0 ? trimmed.Substring(dot + 1) : trimmed;
        }
    }
}
