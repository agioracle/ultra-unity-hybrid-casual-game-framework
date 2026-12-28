using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HCGF.Tooling.Core
{
    public sealed class ScannedModuleInfo
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string SourcePath { get; }
        public string Platforms { get; set; } = "All";
        public List<string> Requires { get; } = new List<string>();
        public List<string> Provides { get; } = new List<string>();
        public List<(string SaveKey, int SchemaVersion)> SaveSchemas { get; } = new List<(string, int)>();

        public ScannedModuleInfo(string id, string displayName, string sourcePath)
        {
            Id = id;
            DisplayName = displayName ?? id;
            SourcePath = sourcePath;
        }
    }

    public sealed class ScannedProviderInfo
    {
        public string ContractName { get; }
        public string ContractFullName { get; }
        public string ProviderId { get; }
        public string Kind { get; }
        public string Platforms { get; }
        public string SourcePath { get; }
        public List<string> Requires { get; } = new List<string>();

        public ScannedProviderInfo(string contractName, string providerId, string kind, string sourcePath, string contractFullName = null, string platforms = "All")
        {
            ContractName = contractName;
            ContractFullName = string.IsNullOrWhiteSpace(contractFullName) ? contractName : contractFullName;
            ProviderId = providerId;
            Kind = kind;
            Platforms = string.IsNullOrWhiteSpace(platforms) ? "All" : platforms;
            SourcePath = sourcePath;
        }
    }

    /// <summary>
    /// Scans C# source directly for [HcgfModule] and [HcgfProvider] metadata (zero JSON descriptor duplication).
    /// Resolves namespaces and using directives so emitted typeof(global::...) expressions always compile cleanly.
    /// </summary>
    public static class SourceMetadataScanner
    {
        private static readonly Regex ReqRegex = new Regex(@"\[HcgfRequiresCapability\(\s*typeof\(\s*([^\)]+?)\s*\)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex ProvRegex = new Regex(@"\[HcgfProvidesCapability\(\s*typeof\(\s*([^\)]+?)\s*\)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex SaveRegex = new Regex(@"\[HcgfModuleSave\(\s*([^,\)]+?)\s*,\s*(\d+)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex TypeHeaderRegex = new Regex(@"\b(?:class|struct|interface)\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
        private static readonly Regex ConstStringRegex = new Regex(@"\bconst\s+string\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*""([^""]+)""\s*;", RegexOptions.Compiled);
        private static readonly Regex NamespaceRegex = new Regex(@"^\s*namespace\s+([A-Za-z_][A-Za-z0-9_\.]*)", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex UsingRegex = new Regex(@"^\s*using\s+([A-Za-z_][A-Za-z0-9_\.]*)\s*;", RegexOptions.Compiled | RegexOptions.Multiline);

        public static List<ScannedModuleInfo> ScanModules(string projectRoot)
        {
            return ScanModulesFromFiles(projectRoot, EnumerateCandidateFiles(projectRoot).ToList());
        }

        public static List<ScannedModuleInfo> ScanModulesInDirectory(string projectRoot, string rootDir)
        {
            return ScanModulesFromFiles(projectRoot, EnumerateCandidateFilesInDirectory(rootDir).ToList());
        }

        private static List<ScannedModuleInfo> ScanModulesFromFiles(string projectRoot, List<string> files)
        {
            var results = new List<ScannedModuleInfo>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var constStrings = BuildConstStringTable(files);

            foreach (var cs in files)
            {
                var rawText = File.ReadAllText(cs);
                if (rawText.IndexOf("[HcgfModule(", StringComparison.Ordinal) < 0) continue;
                var text = StripComments(rawText);
                if (text.IndexOf("[HcgfModule(", StringComparison.Ordinal) < 0) continue;

                var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, cs));
                foreach (var hit in ExtractAttributeCalls(text, "[HcgfModule("))
                {
                    var id = ExtractQuotedProp(hit.Args, "Id");
                    if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                    var display = ExtractQuotedProp(hit.Args, "DisplayName") ?? id;
                    var plats = ExtractPlatformsProp(hit.Args) ?? "All";
                    var info = new ScannedModuleInfo(id, display, rel) { Platforms = plats };

                    var blockStart = Math.Max(text.LastIndexOf('{', hit.Index), text.LastIndexOf('}', hit.Index));
                    blockStart = blockStart >= 0 ? blockStart + 1 : 0;
                    var classIdx = text.IndexOf(" class ", hit.EndIndex, StringComparison.Ordinal);
                    var blockEnd = classIdx > hit.EndIndex ? classIdx : Math.Min(text.Length, hit.EndIndex + 1200);
                    var slice = text.Substring(blockStart, blockEnd - blockStart);

                    foreach (Match r in ReqRegex.Matches(slice)) info.Requires.Add(r.Groups[1].Value.Trim());
                    foreach (Match p in ProvRegex.Matches(slice)) info.Provides.Add(p.Groups[1].Value.Trim());
                    foreach (Match s in SaveRegex.Matches(slice))
                    {
                        var rawKey = s.Groups[1].Value.Trim();
                        var key = ResolveStringExpr(rawKey, constStrings);
                        if (int.TryParse(s.Groups[2].Value, out var ver))
                            info.SaveSchemas.Add((key, ver));
                    }

                    results.Add(info);
                }
            }

            return results.OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        }

        public static List<ScannedProviderInfo> ScanProviders(string projectRoot)
        {
            var allFiles = EnumerateCandidateFiles(projectRoot).ToList();
            return ScanProvidersFromFiles(projectRoot, allFiles, BuildTypeNamespaceIndex(allFiles));
        }

        public static List<ScannedProviderInfo> ScanProvidersInDirectory(string projectRoot, string rootDir)
        {
            var dirFiles = EnumerateCandidateFilesInDirectory(rootDir).ToList();
            var projectFiles = EnumerateCandidateFiles(projectRoot).ToList();
            var typeIndex = BuildTypeNamespaceIndex(projectFiles.Concat(dirFiles));
            return ScanProvidersFromFiles(projectRoot, dirFiles, typeIndex);
        }

        private static List<ScannedProviderInfo> ScanProvidersFromFiles(
            string projectRoot,
            IEnumerable<string> files,
            Dictionary<string, List<string>> typeIndex)
        {
            var results = new List<ScannedProviderInfo>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cs in files)
            {
                var rawText = File.ReadAllText(cs);
                if (rawText.IndexOf("[HcgfProvider(", StringComparison.Ordinal) < 0) continue;
                var text = StripComments(rawText);
                if (text.IndexOf("[HcgfProvider(", StringComparison.Ordinal) < 0) continue;

                var fileUsings = ExtractUsings(text);
                var fileNamespaces = ExtractNamespaces(text);
                var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, cs));
                foreach (var hit in ExtractAttributeCalls(text, "[HcgfProvider("))
                {
                    var id = ExtractQuotedProp(hit.Args, "Id");
                    var contract = ExtractTypeofProp(hit.Args, "Contract");
                    var kind = ExtractEnumProp(hit.Args, "Kind") ?? "Production";
                    var plats = ExtractPlatformsProp(hit.Args) ?? "All";
                    if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(contract) && seen.Add(contract + "|" + id))
                    {
                        var full = ResolveFullTypeName(contract, fileUsings, fileNamespaces, typeIndex);
                        var info = new ScannedProviderInfo(contract, id, kind, rel, full, plats);

                        var blockStart = Math.Max(text.LastIndexOf('{', hit.Index), text.LastIndexOf('}', hit.Index));
                        blockStart = blockStart >= 0 ? blockStart + 1 : 0;
                        var classIdx = text.IndexOf(" class ", hit.EndIndex, StringComparison.Ordinal);
                        var blockEnd = classIdx > hit.EndIndex ? classIdx : Math.Min(text.Length, hit.EndIndex + 1200);
                        var slice = text.Substring(blockStart, blockEnd - blockStart);
                        foreach (Match r in ReqRegex.Matches(slice)) info.Requires.Add(r.Groups[1].Value.Trim());

                        results.Add(info);
                    }
                }
            }

            return results.OrderBy(r => r.ContractName, StringComparer.Ordinal).ThenBy(r => r.ProviderId, StringComparer.Ordinal).ToList();
        }

        private static Dictionary<string, List<string>> BuildTypeNamespaceIndex(IEnumerable<string> files)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cs in files)
            {
                if (!visited.Add(cs) || !File.Exists(cs)) continue;
                var text = File.ReadAllText(cs);
                var nsMatches = NamespaceRegex.Matches(text);
                if (nsMatches.Count == 0) continue;

                foreach (Match tm in TypeHeaderRegex.Matches(text))
                {
                    string ns = null;
                    for (var i = nsMatches.Count - 1; i >= 0; i--)
                    {
                        if (nsMatches[i].Index < tm.Index)
                        {
                            ns = nsMatches[i].Groups[1].Value;
                            break;
                        }
                    }
                    if (string.IsNullOrEmpty(ns)) continue;
                    var typeName = tm.Groups[1].Value;
                    var full = "global::" + ns + "." + typeName;
                    if (!map.TryGetValue(typeName, out var list))
                    {
                        list = new List<string>();
                        map[typeName] = list;
                    }
                    if (!list.Contains(full)) list.Add(full);
                }
            }
            return map;
        }

        private static string ResolveFullTypeName(
            string rawType,
            List<string> usings,
            List<string> fileNamespaces,
            Dictionary<string, List<string>> typeIndex)
        {
            var t = (rawType ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(t)) return t;
            if (t.StartsWith("global::", StringComparison.Ordinal)) return t;
            if (t.IndexOf('.') >= 0) return "global::" + t;

            if (typeIndex.TryGetValue(t, out var candidates))
            {
                if (candidates.Count == 1) return candidates[0];
                foreach (var ns in fileNamespaces)
                {
                    var probe = "global::" + ns + "." + t;
                    if (candidates.Contains(probe)) return probe;
                }
                foreach (var u in usings)
                {
                    var probe = "global::" + u + "." + t;
                    if (candidates.Contains(probe)) return probe;
                }
                return candidates[0];
            }

            if (fileNamespaces.Count > 0)
                return "global::" + fileNamespaces[0] + "." + t;
            return t;
        }

        private static List<string> ExtractUsings(string text)
        {
            var list = new List<string>();
            foreach (Match m in UsingRegex.Matches(text)) list.Add(m.Groups[1].Value.Trim());
            return list;
        }

        private static List<string> ExtractNamespaces(string text)
        {
            var list = new List<string>();
            foreach (Match m in NamespaceRegex.Matches(text)) list.Add(m.Groups[1].Value.Trim());
            return list;
        }

        internal static string StripComments(string src)
        {
            if (string.IsNullOrEmpty(src)) return string.Empty;
            var sb = new System.Text.StringBuilder(src.Length);
            var i = 0;
            var inString = false;
            var inVerbatim = false;
            var inChar = false;
            while (i < src.Length)
            {
                var c = src[i];
                if (inString)
                {
                    sb.Append(c);
                    if (inVerbatim)
                    {
                        if (c == '"')
                        {
                            if (i + 1 < src.Length && src[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                            inString = false; inVerbatim = false;
                        }
                    }
                    else if (c == '\\' && i + 1 < src.Length) { sb.Append(src[i + 1]); i += 2; continue; }
                    else if (c == '"') inString = false;
                    i++;
                    continue;
                }
                if (inChar)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < src.Length) { sb.Append(src[i + 1]); i += 2; continue; }
                    else if (c == '\'') inChar = false;
                    i++;
                    continue;
                }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
                {
                    i += 2;
                    while (i < src.Length && src[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/'))
                    {
                        if (src[i] == '\n') sb.Append('\n');
                        i++;
                    }
                    i = Math.Min(src.Length, i + 2);
                    continue;
                }
                if (c == '@' && i + 1 < src.Length && src[i + 1] == '"')
                {
                    inString = true; inVerbatim = true;
                    sb.Append("@\"");
                    i += 2;
                    continue;
                }
                if (c == '"') { inString = true; inVerbatim = false; }
                else if (c == '\'') { inChar = true; }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static IEnumerable<string> EnumerateCandidateFilesInDirectory(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) yield break;
            foreach (var cs in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var norm = cs.Replace('\\', '/');
                if (norm.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (norm.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (norm.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                yield return cs;
            }
        }

        private static Dictionary<string, string> BuildConstStringTable(List<string> files)
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var cs in files)
            {
                var text = File.ReadAllText(cs);
                if (text.IndexOf("const string", StringComparison.Ordinal) < 0) continue;

                var typeMatches = TypeHeaderRegex.Matches(text);
                foreach (Match cm in ConstStringRegex.Matches(text))
                {
                    string ownerType = null;
                    for (var i = typeMatches.Count - 1; i >= 0; i--)
                    {
                        if (typeMatches[i].Index < cm.Index)
                        {
                            ownerType = typeMatches[i].Groups[1].Value;
                            break;
                        }
                    }

                    var constName = cm.Groups[1].Value;
                    var literal = cm.Groups[2].Value;
                    if (!string.IsNullOrEmpty(ownerType))
                        table[ownerType + "." + constName] = literal;
                }
            }
            return table;
        }

        private static string ResolveStringExpr(string expr, Dictionary<string, string> constStrings)
        {
            if (expr.Length >= 2 && expr[0] == '"' && expr[expr.Length - 1] == '"')
                return expr.Substring(1, expr.Length - 2);
            if (constStrings.TryGetValue(expr, out var resolved))
                return resolved;
            return expr.Trim('"');
        }

        private static IEnumerable<(int Index, int EndIndex, string Args)> ExtractAttributeCalls(string text, string prefix)
        {
            var search = 0;
            while (search < text.Length)
            {
                var idx = text.IndexOf(prefix, search, StringComparison.Ordinal);
                if (idx < 0) yield break;

                var argsStart = idx + prefix.Length;
                var depth = 1;
                var inStr = false;
                var i = argsStart;
                while (i < text.Length && depth > 0)
                {
                    var c = text[i];
                    if (c == '"' && (i == 0 || text[i - 1] != '\\')) inStr = !inStr;
                    else if (!inStr)
                    {
                        if (c == '(') depth++;
                        else if (c == ')') depth--;
                    }
                    i++;
                }

                if (depth == 0)
                {
                    var args = text.Substring(argsStart, i - argsStart - 1);
                    yield return (idx, i, args);
                }

                search = i;
            }
        }

        // UPM resolves local file: dependencies relative to the project's Packages folder.
        // Scan only explicitly referenced HCGF packages with matching package metadata.
        internal static IEnumerable<string> ProjectSourceRoots(string projectRoot)
        {
            var packages = Path.GetFullPath(Path.Combine(projectRoot, "Packages"));
            var assets = Path.GetFullPath(Path.Combine(projectRoot, "Assets"));
            if (Directory.Exists(packages)) yield return packages;
            if (Directory.Exists(assets)) yield return assets;
            foreach (var package in LocalHcgfPackages(projectRoot)) yield return package.Dir;
        }

        internal static IEnumerable<(string Name, string Dir)> LocalHcgfPackages(string projectRoot)
        {
            var packages = Path.GetFullPath(Path.Combine(projectRoot, "Packages"));
            var assets = Path.GetFullPath(Path.Combine(projectRoot, "Assets"));
            var manifest = Path.Combine(packages, "manifest.json");
            if (!File.Exists(manifest)) yield break;
            var json = ToolingJson.ParseObject(File.ReadAllText(manifest));
            if (!json.TryGetValue("dependencies", out var value) ||
                !(value is Dictionary<string, object> dependencies)) yield break;
            var tracked = ProjectLockManager.ReadProfile(projectRoot)?.LocalModulePackages;
            foreach (var pair in dependencies.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if ((!pair.Key.StartsWith("com.hcgf.", StringComparison.Ordinal) && tracked?.Contains(pair.Key) != true) ||
                    !(pair.Value is string reference) || !reference.StartsWith("file:", StringComparison.Ordinal)) continue;
                var local = reference.Substring(5);
                if (local.Length == 0 || local.StartsWith("//", StringComparison.Ordinal) ||
                    local.StartsWith(@"\\", StringComparison.Ordinal)) continue;
                var dir = Path.GetFullPath(Path.Combine(packages, local));
                if (dir.StartsWith(packages + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                    dir.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                var descriptor = Path.Combine(dir, "package.json");
                if (!File.Exists(descriptor)) continue;
                if (ToolingJson.GetString(ToolingJson.ParseObject(File.ReadAllText(descriptor)), "name") == pair.Key)
                    yield return (pair.Key, dir);
            }
        }

        private static IEnumerable<string> EnumerateCandidateFiles(string projectRoot)
        {
            foreach (var dir in ProjectSourceRoots(projectRoot))
            {
                foreach (var cs in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    var norm = cs.Replace('\\', '/');
                    if (norm.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    yield return cs;
                }
            }
        }

        private static string ExtractQuotedProp(string args, string prop)
        {
            var m = Regex.Match(args, prop + @"\s*=\s*""([^""]+)""");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string ExtractTypeofProp(string args, string prop)
        {
            var m = Regex.Match(args, prop + @"\s*=\s*typeof\(\s*([^\)]+?)\s*\)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string ExtractEnumProp(string args, string prop)
        {
            var m = Regex.Match(args, prop + @"\s*=\s*([A-Za-z0-9_\.]+)");
            if (!m.Success) return null;
            var raw = m.Groups[1].Value;
            var dot = raw.LastIndexOf('.');
            return dot >= 0 ? raw.Substring(dot + 1) : raw;
        }

        private static string ExtractPlatformsProp(string args)
        {
            var m = Regex.Match(args, @"Platforms\s*=\s*([^,\)]+)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
    }
}
