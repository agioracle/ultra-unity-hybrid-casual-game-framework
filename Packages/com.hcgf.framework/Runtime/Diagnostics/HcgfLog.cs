using System;

namespace HCGF.Runtime.Diagnostics
{
    public enum HcgfLogLevel : byte
    {
        Verbose = 0,
        Info = 1,
        Warning = 2,
        Error = 3,
        None = 4
    }

    public delegate void HcgfLogSink(HcgfLogLevel level, string category, string message, Exception exception);

    /// <summary>
    /// Unified, level-filtered logging facade with pluggable sink routing.
    /// Routes to UnityEngine.Debug by default in Unity runtimes and remains 100% pure-C# testable offline.
    /// </summary>
    public static class HcgfLog
    {
        private static HcgfLogLevel _minLevel = HcgfLogLevel.Info;
        private static HcgfLogSink _sink;

        public static HcgfLogLevel GetMinLevel() => _minLevel;
        public static void SetMinLevel(HcgfLogLevel level) => _minLevel = level;
        public static void SetSink(HcgfLogSink sink) => _sink = sink;

        public static bool IsEnabled(HcgfLogLevel level) => level >= _minLevel && _minLevel != HcgfLogLevel.None;

        public static void Verbose(string category, string message) => Write(HcgfLogLevel.Verbose, category, message, null);
        public static void Info(string category, string message) => Write(HcgfLogLevel.Info, category, message, null);
        public static void Warning(string category, string message) => Write(HcgfLogLevel.Warning, category, message, null);
        public static void Error(string category, string message, Exception exception = null) => Write(HcgfLogLevel.Error, category, message, exception);

        public static void Exception(string category, Exception exception, string message = null)
        {
            if (exception == null) return;
            Write(HcgfLogLevel.Error, category, message ?? exception.Message, exception);
        }

        private static void Write(HcgfLogLevel level, string category, string message, Exception exception)
        {
            if (!IsEnabled(level)) return;

            var sink = _sink;
            if (sink != null)
            {
                sink(level, category ?? string.Empty, message ?? string.Empty, exception);
                return;
            }

#if UNITY_5_3_OR_NEWER
            var prefix = string.IsNullOrEmpty(category) ? "[HCGF]" : $"[HCGF/{category}]";
            var text = string.IsNullOrEmpty(message) ? prefix : $"{prefix} {message}";
            switch (level)
            {
                case HcgfLogLevel.Verbose:
                case HcgfLogLevel.Info:
                    UnityEngine.Debug.Log(text);
                    break;
                case HcgfLogLevel.Warning:
                    UnityEngine.Debug.LogWarning(text);
                    break;
                case HcgfLogLevel.Error:
                    if (exception != null)
                    {
                        UnityEngine.Debug.LogError(text);
                        UnityEngine.Debug.LogException(exception);
                    }
                    else
                    {
                        UnityEngine.Debug.LogError(text);
                    }
                    break;
            }
#endif
        }
    }
}
