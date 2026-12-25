using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Config
{
    /// <summary>
    /// Runtime loader for exported Assets/Game/Configs/Localization/{lang}.json string maps.
    /// </summary>
    public static class LocalizationJsonLoader
    {
        public static async UniTask<bool> LoadFromAssetAsync<TAsset>(
            LocalizationService service,
            IAssetService assets,
            string languageCode,
            string assetAddress,
            Func<TAsset, string> extractJson,
            CancellationToken ct = default) where TAsset : class
        {
            if (service == null || assets == null || extractJson == null ||
                string.IsNullOrWhiteSpace(languageCode) || string.IsNullOrWhiteSpace(assetAddress))
                return false;
            if (!assets.ContainsAddress(assetAddress))
                return false;
            using (var lease = await assets.LoadAsync<TAsset>(assetAddress, ct))
            {
                if (lease.Asset == null) return false;
                LoadJsonInto(service, languageCode, extractJson(lease.Asset));
                return true;
            }
        }

        public static UniTask<bool> LoadFromAssetAsync(
            LocalizationService service,
            IAssetService assets,
            string languageCode,
            string assetAddress,
            CancellationToken ct = default)
            => LoadFromAssetAsync<string>(service, assets, languageCode, assetAddress, s => s, ct);

        public static void LoadJsonInto(LocalizationService service, string languageCode, string jsonText)
        {
            if (service == null || string.IsNullOrWhiteSpace(languageCode)) return;
            service.RegisterLanguageTable(languageCode, ParseFlatStringMap(jsonText));
        }

        public static int LoadDirectoryInto(LocalizationService service, string directoryPath)
        {
            if (service == null || string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
                return 0;
            var loaded = 0;
            var files = Directory.GetFiles(directoryPath, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            for (var i = 0; i < files.Length; i++)
            {
                var lang = Path.GetFileNameWithoutExtension(files[i]);
                LoadJsonInto(service, lang, File.ReadAllText(files[i], Encoding.UTF8));
                loaded++;
            }
            return loaded;
        }

        internal static Dictionary<string, string> ParseFlatStringMap(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(json)) return map;
            var i = json.IndexOf('{');
            if (i < 0) return map;
            i++;
            while (i < json.Length)
            {
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] == '}') break;
                if (json[i] == ',') { i++; continue; }
                if (json[i] != '"') { i++; continue; }
                var key = ReadQuoted(json, ref i);
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i < json.Length && json[i] == ':') i++;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                var val = i < json.Length && json[i] == '"' ? ReadQuoted(json, ref i) : string.Empty;
                map[key] = val;
            }
            return map;
        }

        private static string ReadQuoted(string json, ref int i)
        {
            i++;
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                var c = json[i++];
                if (c == '"') break;
                if (c == '\\' && i < json.Length)
                {
                    var esc = json[i++];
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
                            if (i + 4 <= json.Length &&
                                ushort.TryParse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Multi-language localization service with deterministic fallback chain (current -> fallback -> key)
    /// and post-switch LanguageChangedEvent publication.
    /// </summary>
    public sealed class LocalizationService : ILocalizationService
    {
        private readonly Dictionary<string, Dictionary<string, string>> _dictionaries =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly IEventBus _eventBus;
        private string _fallbackLanguage = "en";
        private string _currentLanguage = "en";

        public string CurrentLanguage => _currentLanguage;

        public LocalizationService(IEventBus eventBus = null)
        {
            _eventBus = eventBus;
        }

        public void SetFallbackLanguage(string languageCode)
        {
            if (!string.IsNullOrWhiteSpace(languageCode))
                _fallbackLanguage = languageCode.Trim();
        }

        public void RegisterLanguageTable(string languageCode, IReadOnlyDictionary<string, string> entries)
        {
            if (string.IsNullOrWhiteSpace(languageCode) || entries == null) return;
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in entries)
                if (!string.IsNullOrWhiteSpace(kv.Key))
                    map[kv.Key] = kv.Value ?? string.Empty;
            _dictionaries[languageCode.Trim()] = map;
        }

        public void SetLanguage(string languageCode)
        {
            if (string.IsNullOrWhiteSpace(languageCode)) return;
            var trimmed = languageCode.Trim();
            if (string.Equals(_currentLanguage, trimmed, StringComparison.OrdinalIgnoreCase)) return;
            _currentLanguage = trimmed;
            _eventBus?.Publish(new LanguageChangedEvent(_currentLanguage));
        }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (_dictionaries.TryGetValue(_currentLanguage, out var cur) && cur.TryGetValue(key, out var val))
                return val;
            if (_dictionaries.TryGetValue(_fallbackLanguage, out var fb) && fb.TryGetValue(key, out var fbVal))
                return fbVal;
            return key;
        }

        public string Format(string key, params object[] args)
        {
            var template = Get(key);
            if (args == null || args.Length == 0) return template;
            try { return string.Format(CultureInfo.InvariantCulture, template, args); }
            catch (FormatException) { return template; }
        }
    }
}
