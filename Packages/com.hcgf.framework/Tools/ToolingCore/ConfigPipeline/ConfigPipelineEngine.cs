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
                return RunLubanPipeline(projectRoot, checkOnly);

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
            var generatedMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var genDirRel = "Assets/Game/Core/Configs/Generated";
            var dataDirRel = "Assets/Game/Configs/Tables";
            var locOutDirRel = "Assets/Game/Configs/Localization";
            var groupTag = target == ConfigProjectionTarget.Client ? "c" : "s";

            generatedMap[genDirRel + "/ConfigJsonReader.g.cs"] = EmitConfigJsonReader();

            foreach (var t in tables)
            {
                var projectedFields = t.Fields.Where(f => MatchesGroup(f.Group, groupTag)).ToList();
                generatedMap[genDirRel + "/" + t.Name + ".g.cs"] = EmitPurePocoTable(t, projectedFields, tableByName, groupTag);
                generatedMap[dataDirRel + "/" + t.Name + ".json"] = EmitProjectedJsonRows(projectedFields, rowsByTable[t.Name]);
            }

            if (locTables.Count > 0 && target == ConfigProjectionTarget.Client)
            {
                generatedMap[genDirRel + "/LocalizationKeys.g.cs"] = EmitLocalizationKeys(locTables);
                foreach (var kv in locTables.OrderBy(k => k.Key, StringComparer.Ordinal))
                    generatedMap[locOutDirRel + "/" + kv.Key + ".json"] = EmitJsonStringMap(kv.Value);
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

        private static ConfigPipelineResult RunLubanPipeline(string projectRoot, bool checkOnly)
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

            if (File.Exists(shaPath))
            {
                var shaText = File.ReadAllText(shaPath);
                var m = Regex.Match(shaText, @"""Luban\.dll""\s*:\s*""([0-9a-fA-F]{64})""");
                if (m.Success)
                {
                    var actual = ComputeSha256(lubanDll);
                    if (!string.Equals(actual, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                    {
                        res.Errors.Add($"Luban.dll SHA-256 mismatch (expected {m.Groups[1].Value}, actual {actual}).");
                        return res;
                    }
                }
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

            var outCodeDir = Path.Combine(projectRoot, "Assets", "Game", "Core", "Configs", "Generated");
            var outDataDir = Path.Combine(projectRoot, "Assets", "Game", "Configs", "Tables");
            var args = $"\"{lubanDll}\" -t client -c cs-simple-json -d json --conf \"{Path.Combine(lubanDir, "luban.conf")}\" -x outputCodeDir=\"{outCodeDir}\" -x outputDataDir=\"{outDataDir}\"";
            if (checkOnly)
            {
                res.Warnings.Add("Luban --check verified tool manifest & runtime compatibility.");
                res.Succeeded = true;
                return res;
            }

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

            res.Succeeded = true;
            return res;
        }

        private static string EmitConfigJsonReader()
        {
            return @"// <auto-generated by HCGF.Tooling.Core ConfigPipeline - DO NOT EDIT MANUALLY />
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game.Core.Configs.Generated
{
    /// <summary>
    /// Zero-dependency runtime flat JSON reader for exported config tables and localization maps.
    /// Pure C# (no UnityEngine / Newtonsoft / System.Text.Json requirement) so Game.Core stays engine-free.
    /// </summary>
    public static class ConfigJsonReader
    {
        public static List<Dictionary<string, string>> ParseRowArray(string json)
        {
            var rows = new List<Dictionary<string, string>>();
            if (string.IsNullOrWhiteSpace(json)) return rows;
            var i = 0;
            var len = json.Length;
            while (i < len)
            {
                SkipWs(json, ref i);
                if (i >= len) break;
                if (json[i] == '{')
                {
                    rows.Add(ParseObject(json, ref i));
                }
                else
                {
                    i++;
                }
            }
            return rows;
        }

        public static Dictionary<string, string> ParseStringMap(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>(StringComparer.Ordinal);
            var i = json.IndexOf('{');
            if (i < 0) return new Dictionary<string, string>(StringComparer.Ordinal);
            return ParseObject(json, ref i);
        }

        public static int GetInt(Dictionary<string, string> row, string key, int def = 0)
            => row.TryGetValue(key, out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

        public static long GetLong(Dictionary<string, string> row, string key, long def = 0L)
            => row.TryGetValue(key, out var s) && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

        public static float GetFloat(Dictionary<string, string> row, string key, float def = 0f)
            => row.TryGetValue(key, out var s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !float.IsNaN(v) && !float.IsInfinity(v) ? v : def;

        public static bool GetBool(Dictionary<string, string> row, string key, bool def = false)
            => row.TryGetValue(key, out var s) && bool.TryParse(s, out var v) ? v : def;

        public static string GetString(Dictionary<string, string> row, string key, string def = """")
            => row.TryGetValue(key, out var s) ? (s ?? def) : def;

        private static Dictionary<string, string> ParseObject(string json, ref int i)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (i >= json.Length || json[i] != '{') return map;
            i++; // '{'
            while (i < json.Length)
            {
                SkipWs(json, ref i);
                if (i >= json.Length) break;
                if (json[i] == '}') { i++; break; }
                if (json[i] == ',') { i++; continue; }
                if (json[i] != '""') { i++; continue; }
                var key = ReadQuotedString(json, ref i);
                SkipWs(json, ref i);
                if (i < json.Length && json[i] == ':') i++;
                SkipWs(json, ref i);
                var val = ReadValue(json, ref i);
                map[key] = val;
            }
            return map;
        }

        private static string ReadQuotedString(string json, ref int i)
        {
            if (i >= json.Length || json[i] != '""') return string.Empty;
            i++; // opening quote
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                var c = json[i++];
                if (c == '""') break;
                if (c == '\\' && i < json.Length)
                {
                    var esc = json[i++];
                    switch (esc)
                    {
                        case '""': sb.Append('""'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string ReadValue(string json, ref int i)
        {
            if (i >= json.Length) return string.Empty;
            if (json[i] == '""') return ReadQuotedString(json, ref i);
            var start = i;
            while (i < json.Length && json[i] != ',' && json[i] != '}' && !char.IsWhiteSpace(json[i]))
                i++;
            var raw = json.Substring(start, i - start);
            return string.Equals(raw, ""null"", StringComparison.Ordinal) ? string.Empty : raw;
        }

        private static void SkipWs(string json, ref int i)
        {
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        }
    }
}
";
        }

        private static string EmitPurePocoTable(
            TableSchema t,
            List<FieldSchema> fields,
            Dictionary<string, TableSchema> allTables,
            string groupTag)
        {
            var sb = new StringBuilder(1536);
            sb.AppendLine("// <auto-generated by HCGF.Tooling.Core ConfigPipeline - DO NOT EDIT MANUALLY />");
            sb.AppendLine("// Pure POCO schema + runtime JSON loader — runtime rows live in Assets/Game/Configs/Tables/" + t.Name + ".json");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine();
            sb.AppendLine("namespace Game.Core.Configs.Generated");
            sb.AppendLine("{");
            sb.AppendLine($"    public sealed class {t.Name}Row");
            sb.AppendLine("    {");
            foreach (var f in fields)
                sb.AppendLine($"        public {MapCSharpType(f.Type)} {f.Name} {{ get; }}");
            sb.AppendLine();
            var ctorParams = string.Join(", ", fields.Select(f => $"{MapCSharpType(f.Type)} {ToCamel(f.Name)}"));
            sb.AppendLine($"        public {t.Name}Row({ctorParams})");
            sb.AppendLine("        {");
            foreach (var f in fields)
                sb.AppendLine($"            {f.Name} = {ToCamel(f.Name)};");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();

            var keyField = fields.FirstOrDefault(f => string.Equals(f.Name, t.KeyField, StringComparison.Ordinal)) ?? fields[0];
            var keyType = MapCSharpType(keyField.Type);
            sb.AppendLine($"    public sealed class {t.Name}Table");
            sb.AppendLine("    {");
            sb.AppendLine($"        public const string DefaultAssetPath = \"Assets/Game/Configs/Tables/{t.Name}.json\";");
            sb.AppendLine($"        private readonly Dictionary<{keyType}, {t.Name}Row> _byId = new Dictionary<{keyType}, {t.Name}Row>();");
            sb.AppendLine($"        private readonly IReadOnlyList<{t.Name}Row> _all;");
            sb.AppendLine($"        public IReadOnlyList<{t.Name}Row> All => _all;");
            sb.AppendLine();
            sb.AppendLine($"        public {t.Name}Table(IReadOnlyList<{t.Name}Row> rows)");
            sb.AppendLine("        {");
            sb.AppendLine($"            _all = rows ?? Array.Empty<{t.Name}Row>();");
            sb.AppendLine("            for (var i = 0; i < _all.Count; i++)");
            sb.AppendLine($"                _byId[_all[i].{keyField.Name}] = _all[i];");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine($"        public bool TryGet({keyType} id, out {t.Name}Row row) => _byId.TryGetValue(id, out row);");
            sb.AppendLine();
            sb.AppendLine($"        public static {t.Name}Table ParseJson(string json)");
            sb.AppendLine("        {");
            sb.AppendLine("            var rawRows = ConfigJsonReader.ParseRowArray(json);");
            sb.AppendLine($"            var rows = new List<{t.Name}Row>(rawRows.Count);");
            sb.AppendLine("            for (var i = 0; i < rawRows.Count; i++)");
            sb.AppendLine("            {");
            sb.AppendLine("                var r = rawRows[i];");
            var parseArgs = string.Join(", ", fields.Select(f => FormatReaderCall(f.Type, f.Name)));
            sb.AppendLine($"                rows.Add(new {t.Name}Row({parseArgs}));");
            sb.AppendLine("            }");
            sb.AppendLine($"            return new {t.Name}Table(rows);");
            sb.AppendLine("        }");

            // Emit runtime cross-table reference validator when any projected field has a RefTable
            var refFields = fields.Where(f => !string.IsNullOrEmpty(f.RefTable) && allTables.ContainsKey(f.RefTable)).ToList();
            if (refFields.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("        public void ValidateReferences(Func<Type, object> resolveTable)");
                sb.AppendLine("        {");
                sb.AppendLine("            if (resolveTable == null) throw new ArgumentNullException(nameof(resolveTable));");
                foreach (var rf in refFields)
                {
                    var targetTable = allTables[rf.RefTable];
                    var targetFieldName = string.IsNullOrEmpty(rf.RefField) ? targetTable.KeyField : rf.RefField;
                    var targetProjected = targetTable.Fields.Any(tf => string.Equals(tf.Name, targetFieldName, StringComparison.Ordinal) && MatchesGroup(tf.Group, groupTag));
                    if (!targetProjected) continue;
                    var varName = "ref_" + rf.Name;
                    sb.AppendLine($"            var {varName}Table = ({rf.RefTable}Table)resolveTable(typeof({rf.RefTable}Table));");
                    sb.AppendLine($"            var {varName}Set = new HashSet<string>(StringComparer.Ordinal);");
                    sb.AppendLine($"            for (var j = 0; j < {varName}Table.All.Count; j++) {varName}Set.Add(Convert.ToString({varName}Table.All[j].{targetFieldName}));");
                    sb.AppendLine("            for (var i = 0; i < _all.Count; i++)");
                    sb.AppendLine("            {");
                    sb.AppendLine($"                var v = Convert.ToString(_all[i].{rf.Name});");
                    sb.AppendLine($"                if (!string.IsNullOrEmpty(v) && !{varName}Set.Contains(v))");
                    sb.AppendLine($"                    throw new InvalidOperationException($\"{t.Name}[{{i}}].{rf.Name}='{{v}}' missing in {rf.RefTable}.{targetFieldName}\");");
                    sb.AppendLine("            }");
                }
                sb.AppendLine("        }");
            }

            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string FormatReaderCall(string type, string fieldName)
        {
            switch ((type ?? "string").ToLowerInvariant())
            {
                case "int": return $"ConfigJsonReader.GetInt(r, \"{Escape(fieldName)}\")";
                case "long": return $"ConfigJsonReader.GetLong(r, \"{Escape(fieldName)}\")";
                case "float": return $"ConfigJsonReader.GetFloat(r, \"{Escape(fieldName)}\")";
                case "bool": return $"ConfigJsonReader.GetBool(r, \"{Escape(fieldName)}\")";
                default: return $"ConfigJsonReader.GetString(r, \"{Escape(fieldName)}\")";
            }
        }

        private static string EmitProjectedJsonRows(List<FieldSchema> fields, List<Dictionary<string, string>> rows)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("[");
            for (var r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var props = new List<string>(fields.Count);
                for (var f = 0; f < fields.Count; f++)
                {
                    var field = fields[f];
                    var val = row.TryGetValue(field.Name, out var v) ? v : string.Empty;
                    props.Add($"\"{Escape(field.Name)}\": {FormatJsonValue(field.Type, val)}");
                }
                var comma = r < rows.Count - 1 ? "," : "";
                sb.AppendLine("  { " + string.Join(", ", props) + " }" + comma);
            }
            sb.AppendLine("]");
            return sb.ToString();
        }

        private static string EmitJsonStringMap(Dictionary<string, string> map)
        {
            var sb = new StringBuilder(256);
            sb.AppendLine("{");
            var keys = map.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            for (var i = 0; i < keys.Count; i++)
            {
                var comma = i < keys.Count - 1 ? "," : "";
                sb.AppendLine($"  \"{Escape(keys[i])}\": \"{Escape(map[keys[i]])}\"{comma}");
            }
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string FormatJsonValue(string t, string v)
        {
            switch ((t ?? "string").ToLowerInvariant())
            {
                case "int":
                case "long":
                case "float":
                    return string.IsNullOrEmpty(v) ? "0" : v;
                case "bool":
                    return string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
                default:
                    return "\"" + Escape(v) + "\"";
            }
        }

        private static string EmitLocalizationKeys(Dictionary<string, Dictionary<string, string>> locTables)
        {
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in locTables.Values)
                foreach (var k in m.Keys) keys.Add(k);

            var sb = new StringBuilder(512);
            sb.AppendLine("// <auto-generated by HCGF.Tooling.Core ConfigPipeline - DO NOT EDIT MANUALLY />");
            sb.AppendLine("namespace Game.Core.Configs.Generated");
            sb.AppendLine("{");
            sb.AppendLine("    public static class LocalizationKeys");
            sb.AppendLine("    {");
            foreach (var k in keys)
            {
                var ident = Regex.Replace(k, @"[^A-Za-z0-9_]", "_");
                if (ident.Length > 0 && char.IsDigit(ident[0])) ident = "_" + ident;
                sb.AppendLine($"        public const string {ident} = \"{Escape(k)}\";");
            }
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static List<TableSchema> ParseSchema(string json, List<string> errors)
        {
            var list = new List<TableSchema>();
            var tableRx = new Regex(@"\{\s*""name""\s*:\s*""([^""]+)""\s*,\s*""key""\s*:\s*""([^""]+)""\s*,\s*""fields""\s*:\s*\[([^\]]*)\]\s*\}", RegexOptions.Singleline);
            var fieldRx = new Regex(@"\{([^\}]+)\}", RegexOptions.Singleline);

            foreach (Match tm in tableRx.Matches(json))
            {
                var t = new TableSchema { Name = tm.Groups[1].Value.Trim(), KeyField = tm.Groups[2].Value.Trim() };
                foreach (Match fm in fieldRx.Matches(tm.Groups[3].Value))
                {
                    var obj = ParseFlatStringMap("{" + fm.Groups[1].Value + "}");
                    var fs = new FieldSchema
                    {
                        Name = obj.TryGetValue("name", out var n) ? n : string.Empty,
                        Type = obj.TryGetValue("type", out var ty) ? ty : "string",
                        Group = obj.TryGetValue("group", out var g) ? g : "c,s"
                    };
                    if (obj.TryGetValue("ref", out var rf) && !string.IsNullOrWhiteSpace(rf))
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
            foreach (Match m in Regex.Matches(json, @"\{([^\}]+)\}", RegexOptions.Singleline))
                rows.Add(ParseFlatStringMap("{" + m.Groups[1].Value + "}"));
            return rows;
        }

        private static Dictionary<string, string> ParseFlatStringMap(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var rx = new Regex(@"""([^""]+)""\s*:\s*(?:""((?:\\.|[^""])*)""|(-?\d+(?:\.\d+)?|true|false))", RegexOptions.Singleline);
            foreach (Match m in rx.Matches(json))
            {
                var k = m.Groups[1].Value;
                var v = m.Groups[2].Success ? m.Groups[2].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : m.Groups[3].Value;
                map[k] = v;
            }
            return map;
        }

        private static bool MatchesGroup(string group, string tag)
        {
            if (string.IsNullOrWhiteSpace(group)) return true;
            foreach (var part in group.Split(','))
                if (string.Equals(part.Trim(), tag, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static string MapCSharpType(string t)
        {
            switch ((t ?? "string").ToLowerInvariant())
            {
                case "int": return "int";
                case "long": return "long";
                case "float": return "float";
                case "bool": return "bool";
                default: return "string";
            }
        }

        private static string ToCamel(string s) => string.IsNullOrEmpty(s) ? "v" : char.ToLowerInvariant(s[0]) + s.Substring(1);
        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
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
