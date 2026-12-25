using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HCGF.Tooling.Core.ConfigPipeline
{
    public enum ConfigSourceKind : byte
    {
        None = 0,
        Json = 1,
        Luban = 2
    }

    public enum ConfigProjectionTarget : byte
    {
        Client = 0,
        Server = 1
    }

    public sealed class ConfigPipelineResult
    {
        public bool Succeeded { get; set; }
        public ConfigSourceKind SourceKind { get; set; }
        public List<string> GeneratedFiles { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
    }

    internal sealed class TableSchema
    {
        public string Name;
        public string KeyField;
        public List<FieldSchema> Fields = new List<FieldSchema>();
    }

    internal sealed class FieldSchema
    {
        public string Name;
        public string Type; // int | long | float | bool | string
        public string Group; // c | s | c,s
        public string RefTable;
        public string RefField;
    }

    /// <summary>
    /// Pure-C# zero-Python config export & drift verification pipeline supporting None / JSON / Excel(Luban).
    /// Enforces Single-ConfigSource, column type validation, cross-table ref integrity on arbitrary target fields,
    /// case-insensitive localization key parity across all languages, c/s/c,s field projection,
    /// and pure POCO + zero-dependency JSON parser + cross-table validator generation into Assets/Game/Core/Configs/Generated/.
    /// </summary>
    public static class ConfigPipelineEngine
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ConfigSourceKind DetectConfigSource(string projectRoot, List<string> errors)
        {
            var jsonDir = Path.Combine(projectRoot, "Sources", "ConfigSource", "JSON");
            var lubanDir = Path.Combine(projectRoot, "Sources", "ConfigSource", "Luban");
            var hasJson = File.Exists(Path.Combine(jsonDir, "schema.json"));
            var hasLuban = File.Exists(Path.Combine(lubanDir, "luban.conf"));

            if (hasJson && hasLuban)
            {
                errors?.Add("Single-ConfigSource violation: both Sources/ConfigSource/JSON/schema.json and Sources/ConfigSource/Luban/luban.conf exist.");
                return ConfigSourceKind.None;
            }
            if (hasLuban) return ConfigSourceKind.Luban;
            if (hasJson) return ConfigSourceKind.Json;
            return ConfigSourceKind.None;
        }

        public static ConfigPipelineResult Export(string projectRoot, ConfigProjectionTarget target = ConfigProjectionTarget.Client, bool checkOnly = false)
        {
            var res = new ConfigPipelineResult();
            res.SourceKind = DetectConfigSource(projectRoot, res.Errors);
            if (res.Errors.Count > 0) return res;

            if (res.SourceKind == ConfigSourceKind.None)
            {
                res.Succeeded = true;
                return res;
            }

            if (res.SourceKind == ConfigSourceKind.Luban)
                return RunLubanPipeline(projectRoot, target, checkOnly);

            return RunJsonPipeline(projectRoot, target, checkOnly);
        }

        private static ConfigPipelineResult RunJsonPipeline(string projectRoot, ConfigProjectionTarget target, bool checkOnly)
        {
            var res = new ConfigPipelineResult { SourceKind = ConfigSourceKind.Json };
            var srcDir = Path.Combine(projectRoot, "Sources", "ConfigSource", "JSON");
            var schemaPath = Path.Combine(srcDir, "schema.json");
            var tables = ParseSchema(File.ReadAllText(schemaPath), res.Errors);
            if (res.Errors.Count > 0) return res;

            // 1. Load, parse, and validate column types & primary keys for all tables
            var rowsByTable = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
            var tableByName = new Dictionary<string, TableSchema>(StringComparer.Ordinal);
            var fieldIndexByTableAndField = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

            foreach (var t in tables)
            {
                tableByName[t.Name] = t;
                var relDataPath = $"Sources/ConfigSource/JSON/tables/{t.Name}.json";
                var dataPath = Path.Combine(srcDir, "tables", t.Name + ".json");
                if (!File.Exists(dataPath))
                {
                    res.Errors.Add($"Missing table JSON data file: {relDataPath}");
                    continue;
                }
                var rows = ParseFlatObjectArray(File.ReadAllText(dataPath));
                rowsByTable[t.Name] = rows;

                var keySet = new HashSet<string>(StringComparer.Ordinal);
                var perFieldSets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                foreach (var f in t.Fields)
                    perFieldSets[f.Name] = new HashSet<string>(StringComparer.Ordinal);

                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (!row.TryGetValue(t.KeyField, out var keyVal) || string.IsNullOrWhiteSpace(keyVal))
                        res.Errors.Add($"{relDataPath} row {i}: missing primary key '{t.KeyField}'.");
                    else if (!keySet.Add(keyVal))
                        res.Errors.Add($"{relDataPath} row {i}: duplicate primary key '{t.KeyField}={keyVal}'.");

                    foreach (var f in t.Fields)
                    {
                        if (!row.TryGetValue(f.Name, out var cellVal)) continue;
                        if (!ValidateCellType(f.Type, cellVal, out var typeErr))
                            res.Errors.Add($"{relDataPath} row {i} field '{f.Name}': {typeErr}");
                        else if (!string.IsNullOrEmpty(cellVal))
                            perFieldSets[f.Name].Add(cellVal);
                    }
                }

                foreach (var kv in perFieldSets)
                    fieldIndexByTableAndField[t.Name + "." + kv.Key] = kv.Value;
            }

            // 2. Cross-table ref validation against the EXACT referenced field (RefTable.RefField)
            foreach (var t in tables)
            {
                if (!rowsByTable.TryGetValue(t.Name, out var rows)) continue;
                var relDataPath = $"Sources/ConfigSource/JSON/tables/{t.Name}.json";
                foreach (var f in t.Fields)
                {
                    if (string.IsNullOrEmpty(f.RefTable)) continue;
                    var refField = string.IsNullOrEmpty(f.RefField) && tableByName.TryGetValue(f.RefTable, out var rt)
                        ? rt.KeyField
                        : f.RefField;
                    var lookupKey = f.RefTable + "." + refField;
                    if (!fieldIndexByTableAndField.TryGetValue(lookupKey, out var refValues))
                    {
                        res.Errors.Add($"Schema {t.Name}.{f.Name}: references unknown table/field '{lookupKey}'.");
                        continue;
                    }
                    for (var i = 0; i < rows.Count; i++)
                    {
                        if (!rows[i].TryGetValue(f.Name, out var val) || string.IsNullOrEmpty(val)) continue;
                        if (!refValues.Contains(val))
                            res.Errors.Add($"Cross-table ref violation in {relDataPath} row {i} field '{f.Name}': value '{val}' does not exist in {lookupKey}.");
                    }
                }
            }

            // 3. Localization key parity check (case-insensitive discovery for Localization / localization)
            var locDir = FindSubdirectoryCaseInsensitive(srcDir, "localization");
            var locTables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(locDir) && Directory.Exists(locDir))
            {
                foreach (var locFile in Directory.GetFiles(locDir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
                {
                    var lang = Path.GetFileNameWithoutExtension(locFile);
                    locTables[lang] = ParseFlatStringMap(File.ReadAllText(locFile));
                }
                if (locTables.Count > 1)
                {
                    var allKeys = new SortedSet<string>(StringComparer.Ordinal);
                    foreach (var map in locTables.Values)
                        foreach (var k in map.Keys) allKeys.Add(k);
                    foreach (var kv in locTables)
                    {
                        foreach (var k in allKeys)
                            if (!kv.Value.ContainsKey(k))
                                res.Errors.Add($"Localization parity violation ({Path.GetFileName(locDir)}/{kv.Key}.json): missing key '{k}'.");
                    }
                }
            }

            if (res.Errors.Count > 0) return res;

            // 4. Generate pure POCO C# files + runtime zero-dep JSON parser + separate runtime JSON tables
            // Strictly isolate Client (Assets/Game/...) vs Server (Server/Configs/...) projections so Server export NEVER clobbers Client!
            var generatedMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var genDirRel = target == ConfigProjectionTarget.Client
                ? "Assets/Game/Core/Configs/Generated"
                : "Server/Configs/Generated";
            var dataDirRel = target == ConfigProjectionTarget.Client
                ? "Assets/Game/Configs/Tables"
                : "Server/Configs/Tables";
            var locOutDirRel = "Assets/Game/Configs/Localization";
            var groupTag = target == ConfigProjectionTarget.Client ? "c" : "s";

            generatedMap[genDirRel + "/ConfigJsonReader.g.cs"] = ConfigCodeGenerator.EmitConfigJsonReader();

            foreach (var t in tables)
            {
                var projectedFields = t.Fields.Where(f => ConfigCodeGenerator.MatchesGroup(f.Group, groupTag)).ToList();
                generatedMap[genDirRel + "/" + t.Name + ".g.cs"] = ConfigCodeGenerator.EmitPurePocoTable(t, projectedFields, tableByName, groupTag);
                generatedMap[dataDirRel + "/" + t.Name + ".json"] = ConfigCodeGenerator.EmitProjectedJsonRows(projectedFields, rowsByTable[t.Name]);
            }

            if (locTables.Count > 0 && target == ConfigProjectionTarget.Client)
            {
                generatedMap[genDirRel + "/LocalizationKeys.g.cs"] = ConfigCodeGenerator.EmitLocalizationKeys(locTables);
                foreach (var kv in locTables.OrderBy(k => k.Key, StringComparer.Ordinal))
                    generatedMap[locOutDirRel + "/" + kv.Key + ".json"] = ConfigCodeGenerator.EmitJsonStringMap(kv.Value);
            }

            // 5. Either verify drift (--check) or write files cleanly
            foreach (var kv in generatedMap.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var abs = Path.Combine(projectRoot, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                if (checkOnly)
                {
                    if (!File.Exists(abs))
                        res.Errors.Add($"Config drift: missing generated file '{kv.Key}'. Run 'hcgf config export'.");
                    else
                    {
                        var actual = File.ReadAllText(abs);
                        if (!string.Equals(NormalizeNewlines(actual), NormalizeNewlines(kv.Value), StringComparison.Ordinal))
                            res.Errors.Add($"Config drift: generated file '{kv.Key}' is out of date. Run 'hcgf config export'.");
                    }
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(abs));
                    File.WriteAllText(abs, kv.Value, Utf8NoBom);
                }
                res.GeneratedFiles.Add(kv.Key);
            }

            res.Succeeded = res.Errors.Count == 0;
            return res;
        }

        private static string FindSubdirectoryCaseInsensitive(string parentDir, string expectedName)
        {
            if (!Directory.Exists(parentDir)) return null;
            var exact = Path.Combine(parentDir, expectedName);
            if (Directory.Exists(exact)) return exact;
            foreach (var dir in Directory.GetDirectories(parentDir))
                if (string.Equals(Path.GetFileName(dir), expectedName, StringComparison.OrdinalIgnoreCase))
                    return dir;
            return null;
        }

        private static bool ValidateCellType(string fieldType, string val, out string error)
        {
            error = null;
            var raw = (val ?? string.Empty).Trim();
            switch ((fieldType ?? "string").ToLowerInvariant())
            {
                case "int":
                    if (string.IsNullOrEmpty(raw)) return true;
                    if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"expected int, got '{raw}'.";
                        return false;
                    }
                    return true;
                case "long":
                    if (string.IsNullOrEmpty(raw)) return true;
                    if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"expected long, got '{raw}'.";
                        return false;
                    }
                    return true;
                case "float":
                    if (string.IsNullOrEmpty(raw)) return true;
                    if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var fl) || float.IsNaN(fl) || float.IsInfinity(fl))
                    {
                        error = $"expected finite float, got '{raw}'.";
                        return false;
                    }
                    return true;
                case "bool":
                    if (string.IsNullOrEmpty(raw)) return true;
                    if (!string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) && !string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase))
                    {
                        error = $"expected bool (true/false), got '{raw}'.";
                        return false;
                    }
                    return true;
                default:
                    return true;
            }
        }

        private static ConfigPipelineResult RunLubanPipeline(string projectRoot, ConfigProjectionTarget target, bool checkOnly)
        {
            var res = new ConfigPipelineResult { SourceKind = ConfigSourceKind.Luban };
            var lubanDir = Path.Combine(projectRoot, "Sources", "ConfigSource", "Luban");
            var lubanDll = Path.Combine(lubanDir, "Tools", "Luban.dll");
            var shaPath = Path.Combine(lubanDir, "Tools", "sha256.json");

            if (!File.Exists(lubanDll))
            {
                res.Errors.Add("Luban mode active but Sources/ConfigSource/Luban/Tools/Luban.dll is not installed. Place a .NET 8/9-compatible Luban.dll and sha256.json or switch to JSON config source.");
                return res;
            }

            if (!File.Exists(shaPath))
            {
                res.Errors.Add("Luban integrity check failed (fail-closed): missing Sources/ConfigSource/Luban/Tools/sha256.json.");
                return res;
            }

            var shaText = File.ReadAllText(shaPath);
            var m = Regex.Match(shaText, @"""Luban\.dll""\s*:\s*""([0-9a-fA-F]{64})""");
            if (!m.Success)
            {
                res.Errors.Add("Luban integrity check failed (fail-closed): sha256.json missing valid 64-hex 'Luban.dll' digest.");
                return res;
            }
            var actualSha = ComputeSha256(lubanDll);
            if (!string.Equals(actualSha, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
            {
                res.Errors.Add($"Luban.dll SHA-256 mismatch (expected {m.Groups[1].Value}, actual {actualSha}).");
                return res;
            }

            var runtimeCfg = Path.Combine(lubanDir, "Tools", "Luban.runtimeconfig.json");
            if (File.Exists(runtimeCfg))
            {
                var cfgText = File.ReadAllText(runtimeCfg);
                var tfmMatch = Regex.Match(cfgText, @"""tfm""\s*:\s*""(net\d+\.\d+)""");
                if (tfmMatch.Success && string.Equals(tfmMatch.Groups[1].Value, "net10.0", StringComparison.OrdinalIgnoreCase))
                {
                    res.Errors.Add("Bundled Luban.dll targets net10.0 which is incompatible with the .NET 8/9 LTS toolchain. Upgrade Luban.dll to a net8.0/net9.0 build.");
                    return res;
                }
            }

            var isClient = target == ConfigProjectionTarget.Client;
            var targetName = isClient ? "client" : "server";
            var repoCodeDir = Path.Combine(projectRoot, isClient ? Path.Combine("Assets", "Game", "Core", "Configs", "Generated") : Path.Combine("Server", "Configs", "Generated"));
            var repoDataDir = Path.Combine(projectRoot, isClient ? Path.Combine("Assets", "Game", "Configs", "Tables") : Path.Combine("Server", "Configs", "Tables"));

            string stagingDir = null;
            var effCodeDir = repoCodeDir;
            var effDataDir = repoDataDir;
            if (checkOnly)
            {
                stagingDir = Path.Combine(Path.GetTempPath(), "hcgf-luban-check-" + Guid.NewGuid().ToString("N"));
                effCodeDir = Path.Combine(stagingDir, "code");
                effDataDir = Path.Combine(stagingDir, "data");
            }
            Directory.CreateDirectory(effCodeDir);
            Directory.CreateDirectory(effDataDir);

            try
            {
                var args = $"--roll-forward Major \"{lubanDll}\" -t {targetName} -c cs-simple-json -d json --validationFailAsError --conf \"{Path.Combine(lubanDir, "luban.conf")}\" -x outputCodeDir=\"{effCodeDir}\" -x outputDataDir=\"{effDataDir}\"";
                var psi = new ProcessStartInfo("dotnet", args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    WorkingDirectory = lubanDir
                };
                using (var proc = Process.Start(psi))
                {
                    var stdout = proc.StandardOutput.ReadToEnd();
                    var stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode != 0)
                    {
                        res.Errors.Add($"Luban exited with code {proc.ExitCode}: {stderr} {stdout}".Trim());
                        return res;
                    }
                }

                if (checkOnly)
                {
                    CompareLubanOutputDir(projectRoot, effCodeDir, repoCodeDir, res);
                    CompareLubanOutputDir(projectRoot, effDataDir, repoDataDir, res);
                }
                else
                {
                    CollectGeneratedFiles(projectRoot, effCodeDir, res.GeneratedFiles);
                    CollectGeneratedFiles(projectRoot, effDataDir, res.GeneratedFiles);
                }

                res.Succeeded = res.Errors.Count == 0;
                return res;
            }
            finally
            {
                if (stagingDir != null && Directory.Exists(stagingDir))
                {
                    try { Directory.Delete(stagingDir, true); } catch { }
                }
            }
        }

        private static void CollectGeneratedFiles(string projectRoot, string dir, List<string> outList)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
            {
                if (f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                outList.Add(FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, f)));
            }
        }

        private static void CompareLubanOutputDir(string projectRoot, string expectedDir, string actualDir, ConfigPipelineResult res)
        {
            if (!Directory.Exists(expectedDir)) return;
            foreach (var expFile in Directory.GetFiles(expectedDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
            {
                var relWithin = FileOwnershipClassifier.GetRelativePathCompat(expectedDir, expFile);
                var repoFile = Path.Combine(actualDir, relWithin);
                var relRepo = FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, repoFile));
                res.GeneratedFiles.Add(relRepo);
                if (!File.Exists(repoFile))
                {
                    res.Errors.Add($"Luban config drift: missing generated file '{relRepo}'. Run 'hcgf config export'.");
                }
                else if (!string.Equals(NormalizeNewlines(File.ReadAllText(repoFile)), NormalizeNewlines(File.ReadAllText(expFile)), StringComparison.Ordinal))
                {
                    res.Errors.Add($"Luban config drift: generated file '{relRepo}' is out of date. Run 'hcgf config export'.");
                }
            }
        }

        private static List<TableSchema> ParseSchema(string json, List<string> errors)
        {
            var list = new List<TableSchema>();
            var root = ToolingJson.ParseObject(json);
            var tableObjs = ToolingJson.GetObjectArray(root, "tables");
            foreach (var tm in tableObjs)
            {
                var name = ToolingJson.GetString(tm, "name", string.Empty).Trim();
                var key = ToolingJson.GetString(tm, "key", string.Empty).Trim();
                if (string.IsNullOrEmpty(name)) continue;

                var t = new TableSchema { Name = name, KeyField = key };
                foreach (var fm in ToolingJson.GetObjectArray(tm, "fields"))
                {
                    var fs = new FieldSchema
                    {
                        Name = ToolingJson.GetString(fm, "name", string.Empty).Trim(),
                        Type = ToolingJson.GetString(fm, "type", "string").Trim(),
                        Group = ToolingJson.GetString(fm, "group", "c,s").Trim()
                    };
                    var rf = ToolingJson.GetString(fm, "ref", string.Empty);
                    if (!string.IsNullOrWhiteSpace(rf))
                    {
                        var dot = rf.IndexOf('.');
                        if (dot > 0)
                        {
                            fs.RefTable = rf.Substring(0, dot).Trim();
                            fs.RefField = rf.Substring(dot + 1).Trim();
                        }
                    }
                    if (!string.IsNullOrEmpty(fs.Name)) t.Fields.Add(fs);
                }
                if (t.Fields.Count == 0) errors.Add($"Schema table '{t.Name}' has no fields.");
                list.Add(t);
            }
            if (list.Count == 0) errors.Add("schema.json contains no valid table definitions.");
            return list;
        }

        private static List<Dictionary<string, string>> ParseFlatObjectArray(string json)
        {
            var rows = new List<Dictionary<string, string>>();
            var arr = ToolingJson.ParseArray(json);
            for (var i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is Dictionary<string, object> obj)) continue;
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in obj)
                    row[kv.Key] = ToolingJson.GetString(obj, kv.Key, string.Empty);
                rows.Add(row);
            }
            return rows;
        }

        private static Dictionary<string, string> ParseFlatStringMap(string json)
        {
            var obj = ToolingJson.ParseObject(json);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in obj)
                map[kv.Key] = ToolingJson.GetString(obj, kv.Key, string.Empty);
            return map;
        }

        private static string NormalizeNewlines(string s) => (s ?? string.Empty).Replace("\r\n", "\n");

        private static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                var bytes = sha.ComputeHash(fs);
                var sb = new StringBuilder(64);
                for (var i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
