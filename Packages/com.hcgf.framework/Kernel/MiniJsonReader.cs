using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HCGF.Kernel.Serialization
{
    /// <summary>
    /// Minimal, zero-dependency, netstandard2.1-safe recursive-descent JSON reader and string escaper.
    /// Eliminates fragile regex JSON extraction across HTTP clients and gateways while supporting
    /// nested objects, arrays, numbers, booleans, and full JSON string unescaping (\uXXXX, \", \\).
    /// </summary>
    public sealed class MiniJsonObject
    {
        private readonly Dictionary<string, object> _fields;

        public MiniJsonObject(Dictionary<string, object> fields)
            => _fields = fields ?? new Dictionary<string, object>(StringComparer.Ordinal);

        public bool ContainsKey(string key) => !string.IsNullOrEmpty(key) && _fields.ContainsKey(key);

        public string GetString(string key, string fallback = null)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || val == null)
                return fallback;
            return val as string ?? Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        public long GetInt64(string key, long fallback = 0L)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || val == null)
                return fallback;
            if (val is long l) return l;
            if (val is double d) return (long)d;
            if (val is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return fallback;
        }

        public double GetDouble(string key, double fallback = 0.0)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || val == null)
                return fallback;
            if (val is double d) return d;
            if (val is long l) return l;
            if (val is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return fallback;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || val == null)
                return fallback;
            if (val is bool b) return b;
            if (val is string s && bool.TryParse(s, out var parsed)) return parsed;
            return fallback;
        }

        public MiniJsonObject GetObject(string key)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val))
                return null;
            return val as MiniJsonObject;
        }

        public IReadOnlyCollection<string> Keys => _fields.Keys;

        /// <summary>Read only a JSON string, without converting numbers or other JSON types.</summary>
        public bool TryGetString(string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var raw) || !(raw is string text))
                return false;
            value = text;
            return true;
        }

        public bool TryGetBool(string key, out bool value)
        {
            value = default;
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var raw) || !(raw is bool flag)) return false;
            value = flag;
            return true;
        }

        public bool TryGetInt64(string key, out long value)
        {
            value = default;
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var raw) || !(raw is long number)) return false;
            value = number;
            return true;
        }

        public bool TryGetObjectArray(string key, out IReadOnlyList<MiniJsonObject> objects)
        {
            objects = Array.Empty<MiniJsonObject>();
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var value) || !(value is List<object> raw)) return false;
            var parsed = GetObjects(key);
            if (parsed.Count != raw.Count) return false;
            objects = parsed;
            return true;
        }

        public IReadOnlyList<MiniJsonObject> GetObjects(string key)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || !(val is List<object> raw))
                return Array.Empty<MiniJsonObject>();
            var list = new List<MiniJsonObject>(raw.Count);
            for (var i = 0; i < raw.Count; i++)
            {
                if (raw[i] is MiniJsonObject obj)
                    list.Add(obj);
            }
            return list;
        }

        public bool TryGetStringArray(string key, out IReadOnlyList<string> strings)
        {
            strings = Array.Empty<string>();
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var value) || !(value is List<object> raw)) return false;
            var parsed = GetStrings(key);
            if (parsed.Count != raw.Count) return false;
            strings = parsed;
            return true;
        }

        public IReadOnlyList<string> GetStrings(string key)
        {
            if (string.IsNullOrEmpty(key) || !_fields.TryGetValue(key, out var val) || !(val is List<object> raw))
                return Array.Empty<string>();
            var list = new List<string>(raw.Count);
            for (var i = 0; i < raw.Count; i++)
            {
                if (raw[i] is string s)
                    list.Add(s);
            }
            return list;
        }

        public Dictionary<string, string> GetStringMap(string key)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var obj = GetObject(key);
            if (obj == null) return map;
            foreach (var kv in obj._fields)
            {
                if (kv.Value is string s)
                    map[kv.Key] = s;
            }
            return map;
        }
    }

    public static class MiniJsonReader
    {
        public static MiniJsonObject ParseObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new MiniJsonObject(null);
            var parser = new Parser(json);
            return parser.TryParseValue(out var value) && value is MiniJsonObject obj && parser.AtEnd()
                ? obj
                : new MiniJsonObject(null);
        }

        public static string EscapeString(string s)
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
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        private struct Parser
        {
            private readonly string _src;
            private int _pos;
            private int _depth;
            private const int MaxDepth = 32;

            public Parser(string src)
            {
                _src = src;
                _pos = 0;
                _depth = 0;
            }

            public bool AtEnd()
            {
                SkipWs();
                return _pos == _src.Length;
            }

            public bool TryParseValue(out object value)
            {
                SkipWs();
                if (_pos >= _src.Length) { value = null; return false; }

                var c = _src[_pos];
                if (c == '{') return TryParseObject(out value);
                if (c == '[') return TryParseArray(out value);
                if (c == '"')
                {
                    var ok = TryParseString(out var s);
                    value = s;
                    return ok;
                }
                if (c == 't' && MatchLiteral("true")) { value = true; return true; }
                if (c == 'f' && MatchLiteral("false")) { value = false; return true; }
                if (c == 'n' && MatchLiteral("null")) { value = null; return true; }
                if (c == '-' || (c >= '0' && c <= '9')) return TryParseNumber(out value);

                value = null;
                return false;
            }

            private bool TryParseObject(out object value)
            {
                value = null;
                if (++_depth > MaxDepth) return false;
                _pos++; // '{'
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    _depth--;
                    value = new MiniJsonObject(map);
                    return true;
                }

                while (_pos < _src.Length)
                {
                    SkipWs();
                    if (_pos >= _src.Length || _src[_pos] != '"') { _depth--; return false; }
                    if (!TryParseString(out var key)) { _depth--; return false; }

                    SkipWs();
                    if (_pos >= _src.Length || _src[_pos] != ':') { _depth--; return false; }
                    _pos++;

                    if (!TryParseValue(out var fieldVal)) { _depth--; return false; }
                    // Ambiguous duplicate fields must never override an earlier identity or status.
                    if (map.ContainsKey(key)) { _depth--; return false; }
                    map.Add(key, fieldVal);

                    SkipWs();
                    if (_pos >= _src.Length) { _depth--; return false; }
                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        _depth--;
                        value = new MiniJsonObject(map);
                        return true;
                    }
                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    _depth--;
                    return false;
                }

                _depth--;
                return false;
            }

            private bool TryParseArray(out object value)
            {
                value = null;
                if (++_depth > MaxDepth) return false;
                _pos++; // '['
                var list = new List<object>();
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    _depth--;
                    value = list;
                    return true;
                }

                while (_pos < _src.Length)
                {
                    if (!TryParseValue(out var elem)) { _depth--; return false; }
                    list.Add(elem);
                    SkipWs();
                    if (_pos >= _src.Length) { _depth--; return false; }
                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        _depth--;
                        value = list;
                        return true;
                    }
                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    _depth--;
                    return false;
                }

                _depth--;
                return false;
            }

            private bool TryParseString(out string str)
            {
                str = null;
                if (_pos >= _src.Length || _src[_pos] != '"') return false;
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    var c = _src[_pos++];
                    if (c == '"')
                    {
                        str = sb.ToString();
                        return true;
                    }
                    if (c == '\\')
                    {
                        if (_pos >= _src.Length) return false;
                        var esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length) return false;
                                if (!ushort.TryParse(_src.Substring(_pos, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                                    return false;
                                sb.Append((char)code);
                                _pos += 4;
                                break;
                            default:
                                return false;
                        }
                    }
                    else
                    {
                        if (c < ' ') return false;
                        sb.Append(c);
                    }
                }
                return false;
            }

            private bool SkipDigits()
            {
                var start = _pos;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                return _pos != start;
            }

            private bool TryParseNumber(out object value)
            {
                var start = _pos;
                var isFloat = false;
                value = null;
                if (_src[_pos] == '-') _pos++;
                if (_pos < _src.Length && _src[_pos] == '0') _pos++;
                else if (!SkipDigits()) return false;
                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    if (!SkipDigits()) return false;
                }
                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-')) _pos++;
                    if (!SkipDigits()) return false;
                }

                var slice = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
                {
                    value = l;
                    return true;
                }
                if (double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsInfinity(d))
                {
                    value = d;
                    return true;
                }
                value = null;
                return false;
            }

            private bool MatchLiteral(string literal)
            {
                if (_pos + literal.Length > _src.Length) return false;
                for (var i = 0; i < literal.Length; i++)
                    if (_src[_pos + i] != literal[i]) return false;
                _pos += literal.Length;
                return true;
            }

            private void SkipWs()
            {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++;
            }
        }
    }
}
