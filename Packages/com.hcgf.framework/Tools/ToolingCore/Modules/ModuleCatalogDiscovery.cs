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
    }

    public sealed class ModuleCatalogSnapshot
    {
        public List<CatalogModuleEntry> Modules { get; } = new List<CatalogModuleEntry>();
        public List<CatalogProviderEntry> Providers { get; } = new List<CatalogProviderEntry>();
        public HashSet<string> BootstrapAssemblyRefs { get; } = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> DeactivatedModuleIds { get; } = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, string> SelectedProvidersByContract { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, List<string>> LockedSaveKeysByModule { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Zero-hardcoding module & provider catalog discovery directly from C# attributes + .asmdef + package.json.
    /// Treats official packages and third-party external UPM packages 100% identically (Scenario D).
    /// </summary>
    public static class ModuleCatalogDiscovery
    {
        private static readonly Regex AsmdefNameRegex = new Regex(@"""name""\s*:\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex PkgNameRegex = new Regex(@"""name""\s*:\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex PkgVerRegex = new Regex(@"""version""\s*:\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex DeactivateAttrRegex = new Regex(@"\[assembly:\s*HcgfDeactivateModule\(\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex SelectProviderAttrRegex = new Regex(@"\[assembly:\s*HcgfSelectProvider\(\s*typeof\(\s*([^\)]+?)\s*\)\s*,\s*""([^""]+)""", RegexOptions.Compiled);

        public static ModuleCatalogSnapshot Discover(string projectRoot, IEnumerable<string> extraSearchRoots = null)
        {
            var snap = new ModuleCatalogSnapshot();
            ReadBootstrapState(projectRoot, snap);
            ReadLockedSaveSchemas(projectRoot, snap);

            var searchDirs = new List<(string Dir, bool IsExternal)>();
            var packagesDir = Path.Combine(projectRoot, "Packages");
            var assetsDir = Path.Combine(projectRoot, "Assets");
            if (Directory.Exists(packagesDir)) searchDirs.Add((packagesDir, false));
            if (Directory.Exists(assetsDir)) searchDirs.Add((assetsDir, false));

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

                    var state = ComputeModuleState(m.Id, asmName, isExternal, snap);
                    snap.Modules.Add(new CatalogModuleEntry
                    {
                        Id = m.Id,
                        DisplayName = m.DisplayName,
                        AssemblyName = asmName ?? string.Empty,
                        AsmdefPath = asmPath != null ? FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, asmPath)) : string.Empty,
                        PackageName = pkgName ?? string.Empty,
                        PackageRoot = pkgRoot ?? string.Empty,
                        PackageVersion = pkgVer ?? "0.0.0",
                        IsExternalPackage = isExternal,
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
                    var (asmName, _) = FindNearestAsmdef(fullSource, rootDir);
                    var (pkgName, _, pkgRoot) = FindNearestPackage(fullSource, rootDir);
                    var relPath = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, fullSource));

                    snap.Providers.Add(new CatalogProviderEntry
                    {
                        ContractName = ShortTypeName(p.ContractName),
                        ContractFullName = p.ContractFullName,
                        ProviderId = p.ProviderId,
                        Kind = p.Kind,
                        AssemblyName = asmName ?? string.Empty,
                        PackageName = pkgName ?? string.Empty,
                        PackageRoot = pkgRoot ?? string.Empty,
                        IsExternalPackage = isExternal,
                        Platforms = p.Platforms,
                        SourcePath = relPath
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
                var text = File.ReadAllText(compPath);
                foreach (Match m in DeactivateAttrRegex.Matches(text))
                    snap.DeactivatedModuleIds.Add(m.Groups[1].Value.Trim());
                foreach (Match m in SelectProviderAttrRegex.Matches(text))
                    snap.SelectedProvidersByContract[ShortTypeName(m.Groups[1].Value.Trim())] = m.Groups[2].Value.Trim();
            }
        }

        private static void ReadLockedSaveSchemas(string projectRoot, ModuleCatalogSnapshot snap)
        {
            var lockPath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (!File.Exists(lockPath)) return;
            var text = File.ReadAllText(lockPath);
            var rx = new Regex(@"\{\s*""moduleId""\s*:\s*""([^""]+)""\s*,\s*""saveKey""\s*:\s*""([^""]+)""", RegexOptions.Compiled);
            foreach (Match m in rx.Matches(text))
            {
                var modId = m.Groups[1].Value;
                var key = m.Groups[2].Value;
                if (!snap.LockedSaveKeysByModule.TryGetValue(modId, out var list))
                {
                    list = new List<string>();
                    snap.LockedSaveKeysByModule[modId] = list;
                }
                if (!list.Contains(key)) list.Add(key);
            }
        }

        internal static List<string> ParseJsonStringArray(string json, string propName)
        {
            var result = new List<string>();
            var key = "\"" + propName + "\"";
            var idx = json.IndexOf(key, StringComparison.Ordinal);
            if (idx < 0) return result;
            var arrStart = json.IndexOf('[', idx + key.Length);
            var arrEnd = arrStart >= 0 ? json.IndexOf(']', arrStart) : -1;
            if (arrStart < 0 || arrEnd < 0) return result;
            var slice = json.Substring(arrStart + 1, arrEnd - arrStart - 1);
            foreach (Match m in Regex.Matches(slice, @"""([^""]+)"""))
                result.Add(m.Groups[1].Value);
            return result;
        }

        private static (string Name, string Path) FindNearestAsmdef(string filePath, string stopRoot)
        {
            var dir = Path.GetDirectoryName(filePath);
            var stopFull = Path.GetFullPath(stopRoot);
            while (!string.IsNullOrEmpty(dir))
            {
                var asmdefs = Directory.GetFiles(dir, "*.asmdef", SearchOption.TopDirectoryOnly);
                if (asmdefs.Length > 0)
                {
                    var text = File.ReadAllText(asmdefs[0]);
                    var m = AsmdefNameRegex.Match(text);
                    return (m.Success ? m.Groups[1].Value : Path.GetFileNameWithoutExtension(asmdefs[0]), asmdefs[0]);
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
                    var text = File.ReadAllText(pkg);
                    var nm = PkgNameRegex.Match(text);
                    var vm = PkgVerRegex.Match(text);
                    return (nm.Success ? nm.Groups[1].Value : Path.GetFileName(dir), vm.Success ? vm.Groups[1].Value : "0.0.0", dir);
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
