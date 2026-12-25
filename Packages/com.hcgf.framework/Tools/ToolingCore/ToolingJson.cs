using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HCGF.Tooling.Core
{
    /// <summary>
    /// Minimal zero-dependency RFC-8259 recursive-descent JSON parser for HCGF.Tooling.Core (netstandard2.1).
    /// Replaces scattered regex JSON scrapers so strings containing braces/quotes/unicode (e.g. "Level {0}")
    /// and arbitrary key ordering/whitespace always parse deterministically.
    /// </summary>
    public static class ToolingJson
    {
        private const int MaxDepth = 64;

        public static object Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var i = 0;
            SkipWs(json, ref i);
            var val = ParseValue(json, ref i, 0);
            SkipWs(json, ref i);
            if (i < json.Length)
                throw new FormatException($"Unexpected trailing character '{json[i]}' at position {i}.");
            return val;
        }

        public static Dictionary<string, object> ParseObject(string json)
            => Parse(json) as Dictionary<string, object> ?? new Dictionary<string, object>(StringComparer.Ordinal);

        public static List<object> ParseArray(string json)
            => Parse(json) as List<object> ?? new List<object>();

        public static string GetString(Dictionary<string, object> obj, string key, string fallback = null)
        {
            if (obj == null || !obj.TryGetValue(key, out var raw) || raw == null) return fallback;
            if (raw is string s) return s;
            if (raw is bool b) return b ? "true" : "false";
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        public static int GetInt(Dictionary<string, object> obj, string key, int fallback = 0)
        {
            var s = GetString(obj, key, null);
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        }

        public static bool GetBool(Dictionary<string, object> obj, string key, bool fallback = false)
        {
            if (obj == null || !obj.TryGetValue(key, out var raw) || raw == null) return fallback;
            if (raw is bool b) return b;
            return bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out var parsed) ? parsed : fallback;
        }

        public static List<string> GetStringArray(Dictionary<string, object> obj, string key)
        {
            var res = new List<string>();
            if (obj == null || !obj.TryGetValue(key, out var raw) || !(raw is List<object> list)) return res;
            for (var i = 0; i < list.Count; i++)
                if (list[i] is string s) res.Add(s);
            return res;
        }

        public static List<Dictionary<string, object>> GetObjectArray(Dictionary<string, object> obj, string key)
        {
            var res = new List<Dictionary<string, object>>();
            if (obj == null || !obj.TryGetValue(key, out var raw) || !(raw is List<object> list)) return res;
            for (var i = 0; i < list.Count; i++)
                if (list[i] is Dictionary<string, object> item) res.Add(item);
            return res;
        }

        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        private static object ParseValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth)
                throw new FormatException($"JSON nesting depth exceeded maximum limit ({MaxDepth}).");
            SkipWs(s, ref i);
            if (i >= s.Length)
                throw new FormatException("Unexpected end of JSON input.");
            var c = s[i];
            if (c == '{') return ReadObject(s, ref i, depth + 1);
            if (c == '[') return ReadArray(s, ref i, depth + 1);
            if (c == '"') return ReadString(s, ref i);
            if (c == 't' && MatchLiteral(s, ref i, "true")) return true;
            if (c == 'f' && MatchLiteral(s, ref i, "false")) return false;
            if (c == 'n' && MatchLiteral(s, ref i, "null")) return null;
            return ReadNumberToken(s, ref i);
        }

        private static Dictionary<string, object> ReadObject(string s, ref int i, int depth)
        {
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            i++; // '{'
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return map; }

            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("Unterminated JSON object.");
                if (s[i] != '"')
                    throw new FormatException($"Expected string key in JSON object at position {i}, found '{s[i]}'.");
                var key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':')
                    throw new FormatException($"Expected ':' after JSON key '{key}' at position {i}.");
                i++; // ':'
                var val = ParseValue(s, ref i, depth);
                map[key] = val;

                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("Unterminated JSON object.");
                if (s[i] == '}') { i++; return map; }
                if (s[i] == ',') { i++; continue; }
                throw new FormatException($"Expected ',' or '}}' in JSON object at position {i}, found '{s[i]}'.");
            }
            throw new FormatException("Unterminated JSON object.");
        }

        private static List<object> ReadArray(string s, ref int i, int depth)
        {
            var list = new List<object>();
            i++; // '['
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }

            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("Unterminated JSON array.");
                list.Add(ParseValue(s, ref i, depth));
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("Unterminated JSON array.");
                if (s[i] == ']') { i++; return list; }
                if (s[i] == ',') { i++; continue; }
                throw new FormatException($"Expected ',' or ']' in JSON array at position {i}, found '{s[i]}'.");
            }
            throw new FormatException("Unterminated JSON array.");
        }

        private static string ReadString(string s, ref int i)
        {
            i++; // opening '"'
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                var c = s[i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (i >= s.Length) throw new FormatException("Unterminated escape sequence in JSON string.");
                    var esc = s[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length ||
                                !ushort.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
                                throw new FormatException($"Invalid \\uXXXX escape sequence at position {i}.");
                            sb.Append((char)hex);
                            i += 4;
                            break;
                        default:
                            throw new FormatException($"Invalid escape character '\\{esc}' at position {i - 1}.");
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated JSON string literal.");
        }

        private static string ReadNumberToken(string s, ref int i)
        {
            var start = i;
            if (i < s.Length && s[i] == '-') i++;
            var digitsStart = i;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            if (i == digitsStart)
                throw new FormatException($"Unexpected JSON token '{(start < s.Length ? s[start].ToString() : "EOF")}' at position {start}.");

            if (i < s.Length && s[i] == '.')
            {
                i++;
                var fracStart = i;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
                if (i == fracStart)
                    throw new FormatException($"Invalid decimal number at position {start}.");
            }

            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                var expStart = i;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
                if (i == expStart)
                    throw new FormatException($"Invalid exponent in number at position {start}.");
            }

            return s.Substring(start, i - start);
        }

        private static bool MatchLiteral(string s, ref int i, string literal)
        {
            if (i + literal.Length > s.Length) return false;
            if (string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0) return false;
            i += literal.Length;
            return true;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }
    }
}
