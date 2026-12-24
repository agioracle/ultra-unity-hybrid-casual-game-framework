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
        public string ProviderId { get; }
        public string Kind { get; }
        public string SourcePath { get; }

        public ScannedProviderInfo(string contractName, string providerId, string kind, string sourcePath)
        {
            ContractName = contractName;
            ProviderId = providerId;
            Kind = kind;
            SourcePath = sourcePath;
        }
    }

    /// <summary>
    /// Scans C# source directly for [HcgfModule] and [HcgfProvider] metadata (zero JSON descriptor duplication).
    /// </summary>
    public static class SourceMetadataScanner
    {
        private static readonly Regex ReqRegex = new Regex(@"\[HcgfRequiresCapability\(\s*typeof\(\s*([^\)]+?)\s*\)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex ProvRegex = new Regex(@"\[HcgfProvidesCapability\(\s*typeof\(\s*([^\)]+?)\s*\)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex SaveRegex = new Regex(@"\[HcgfModuleSave\(\s*([^,\)]+?)\s*,\s*(\d+)\s*\)\]", RegexOptions.Compiled);
        private static readonly Regex TypeHeaderRegex = new Regex(@"\b(?:class|struct)\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
        private static readonly Regex ConstStringRegex = new Regex(@"\bconst\s+string\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*""([^""]+)""\s*;", RegexOptions.Compiled);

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
                var text = File.ReadAllText(cs);
                if (text.IndexOf("[HcgfModule(", StringComparison.Ordinal) < 0) continue;

                var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, cs));
                foreach (var hit in ExtractAttributeCalls(text, "[HcgfModule("))
                {
                    var id = ExtractQuotedProp(hit.Args, "Id");
                    if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                    var display = ExtractQuotedProp(hit.Args, "DisplayName") ?? id;
                    var info = new ScannedModuleInfo(id, display, rel);

                    // Scan sibling attributes strictly between previous brace boundary and the class keyword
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
            return ScanProvidersFromFiles(projectRoot, EnumerateCandidateFiles(projectRoot));
        }

        public static List<ScannedProviderInfo> ScanProvidersInDirectory(string projectRoot, string rootDir)
        {
            return ScanProvidersFromFiles(projectRoot, EnumerateCandidateFilesInDirectory(rootDir));
        }

        private static List<ScannedProviderInfo> ScanProvidersFromFiles(string projectRoot, IEnumerable<string> files)
        {
            var results = new List<ScannedProviderInfo>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cs in files)
            {
                var text = File.ReadAllText(cs);
                if (text.IndexOf("[HcgfProvider(", StringComparison.Ordinal) < 0) continue;

                var rel = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, cs));
                foreach (var hit in ExtractAttributeCalls(text, "[HcgfProvider("))
                {
                    var id = ExtractQuotedProp(hit.Args, "Id");
                    var contract = ExtractTypeofProp(hit.Args, "Contract");
                    var kind = ExtractEnumProp(hit.Args, "Kind") ?? "Production";
                    if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(contract) && seen.Add(contract + "|" + id))
                        results.Add(new ScannedProviderInfo(contract, id, kind, rel));
                }
            }

            return results.OrderBy(r => r.ContractName, StringComparer.Ordinal).ThenBy(r => r.ProviderId, StringComparer.Ordinal).ToList();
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

        private static IEnumerable<string> EnumerateCandidateFiles(string projectRoot)
        {
            foreach (var sub in new[] { "Packages", "Assets" })
            {
                var dir = Path.Combine(projectRoot, sub);
                if (!Directory.Exists(dir)) continue;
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
    }
}
