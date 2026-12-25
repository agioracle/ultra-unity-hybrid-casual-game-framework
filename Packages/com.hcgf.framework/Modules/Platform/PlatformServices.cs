using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;

[assembly: HcgfProviderAssembly]

namespace HCGF.Platform
{
    public enum SyncStorageStatus : int
    {
        Ok = 0,
        NotFound = 1,
        Unsupported = -1,
        HostError = -2
    }

    public readonly struct SyncStorageResult
    {
        public SyncStorageStatus Status { get; }
        public string Value { get; }
        public SyncStorageResult(SyncStorageStatus status, string value = null)
        {
            Status = status;
            Value = value;
        }
    }

    public interface ISyncStorageBridge
    {
        SyncStorageResult GetString(string key);
        SyncStorageStatus SetString(string key, string value);
        SyncStorageStatus Remove(string key);
        long? GetRemainingBytes();
    }

    /// <summary>
    /// Real WebGL P/Invoke bridge over HcgfSyncStorage.jslib (hostKind 0 = wx, 1 = tt) with
    /// deterministic WASM heap cleanup via HcgfFree and strict JSON status parsing.
    /// Never coerces HostError (-2) into NotFound (1) or Ok (0).
    /// </summary>
    public class JslibSyncStorageBridge : ISyncStorageBridge
    {
        private readonly int _hostKind;
        private readonly Func<int, int, string, string, string> _invoker;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern IntPtr HcgfStorageCall(int hostKind, int operation, string key, string value);

        [DllImport("__Internal")]
        private static extern void HcgfFree(IntPtr ptr);
#endif

        public JslibSyncStorageBridge(int hostKind, Func<int, int, string, string, string> customInvoker = null)
        {
            _hostKind = hostKind;
            _invoker = customInvoker;
        }

        public SyncStorageResult GetString(string key)
            => ParseJslibJson(InvokeJslib(0, key ?? string.Empty, string.Empty));

        public SyncStorageStatus SetString(string key, string value)
            => ParseJslibJson(InvokeJslib(1, key ?? string.Empty, value ?? string.Empty)).Status;

        public SyncStorageStatus Remove(string key)
            => ParseJslibJson(InvokeJslib(2, key ?? string.Empty, string.Empty)).Status;

        public long? GetRemainingBytes()
        {
            var res = ParseJslibJson(InvokeJslib(5, string.Empty, string.Empty));
            if (res.Status != SyncStorageStatus.Ok || string.IsNullOrEmpty(res.Value)) return null;
            return long.TryParse(res.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) ? bytes : (long?)null;
        }

        public static SyncStorageResult ParseJslibJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new SyncStorageResult(SyncStorageStatus.Unsupported);

            if (!TryReadIntField(json, "status", out var code))
                return new SyncStorageResult(SyncStorageStatus.HostError);

            var status = code == 0 ? SyncStorageStatus.Ok
                : code == 1 ? SyncStorageStatus.NotFound
                : code == -1 ? SyncStorageStatus.Unsupported
                : SyncStorageStatus.HostError;

            if (status != SyncStorageStatus.Ok)
                return new SyncStorageResult(status);

            return TryReadStringField(json, "value", out var val)
                ? new SyncStorageResult(SyncStorageStatus.Ok, val)
                : new SyncStorageResult(SyncStorageStatus.Ok, null);
        }

        private static int FindJsonFieldValueStart(string json, string fieldName)
        {
            var needle = "\"" + fieldName + "\"";
            var idx = json.IndexOf(needle, StringComparison.Ordinal);
            while (idx >= 0)
            {
                var p = idx + needle.Length;
                while (p < json.Length && char.IsWhiteSpace(json[p])) p++;
                if (p < json.Length && json[p] == ':')
                {
                    p++;
                    while (p < json.Length && char.IsWhiteSpace(json[p])) p++;
                    return p;
                }
                idx = json.IndexOf(needle, idx + needle.Length, StringComparison.Ordinal);
            }
            return -1;
        }

        private static bool TryReadIntField(string json, string fieldName, out int value)
        {
            value = 0;
            var p = FindJsonFieldValueStart(json, fieldName);
            if (p < 0 || p >= json.Length) return false;
            var start = p;
            if (json[p] == '-') p++;
            var digitsStart = p;
            while (p < json.Length && json[p] >= '0' && json[p] <= '9') p++;
            if (p == digitsStart) return false;
            return int.TryParse(json.Substring(start, p - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryReadStringField(string json, string fieldName, out string value)
        {
            value = null;
            var p = FindJsonFieldValueStart(json, fieldName);
            if (p < 0 || p >= json.Length || json[p] != '"') return false;
            p++;
            var sb = new StringBuilder();
            while (p < json.Length)
            {
                var c = json[p++];
                if (c == '"')
                {
                    value = sb.ToString();
                    return true;
                }
                if (c == '\\' && p < json.Length)
                {
                    var next = json[p++];
                    switch (next)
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
                            if (p + 4 <= json.Length &&
                                ushort.TryParse(json.Substring(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append((char)code);
                                p += 4;
                            }
                            break;
                        default: sb.Append(next); break;
                    }
                }
                else sb.Append(c);
            }
            return false;
        }

        private string InvokeJslib(int operation, string key, string value)
        {
            if (_invoker != null)
                return _invoker(_hostKind, operation, key, value);
#if UNITY_WEBGL && !UNITY_EDITOR
            var ptr = IntPtr.Zero;
            try
            {
                ptr = HcgfStorageCall(_hostKind, operation, key, value);
                return ReadUtf8NullTerminated(ptr);
            }
            catch
            {
                return "{\"status\":-2}";
            }
            finally
            {
                if (ptr != IntPtr.Zero) HcgfFree(ptr);
            }
#else
            return "{\"status\":-1}";
#endif
        }

        private static string ReadUtf8NullTerminated(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return null;
            var len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return string.Empty;
            var buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }
    }

    /// <summary>
    /// Bridges MiniGame synchronous key-value storage (wx/tt via HcgfSyncStorage.jslib) cleanly into
    /// HCGF's 4-bucket dual-slot A/B CRC32 ISaveBucketStore without single-JSON overwrite risk.
    /// </summary>
    public sealed class MiniGameSyncBucketStore : ISaveBucketStore
    {
        private readonly ISyncStorageBridge _bridge;

        public MiniGameSyncBucketStore(ISyncStorageBridge bridge)
        {
            _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        }

        public byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex)
        {
            var res = _bridge.GetString(MakeKey(scopeId, bucket, slotIndex));
            if (res.Status != SyncStorageStatus.Ok || string.IsNullOrEmpty(res.Value))
                return null;
            try { return Convert.FromBase64String(res.Value); }
            catch (FormatException) { return null; }
        }

        public BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data)
        {
            var b64 = Convert.ToBase64String(data.ToArray());
            var st = _bridge.SetString(MakeKey(scopeId, bucket, slotIndex), b64);
            if (st == SyncStorageStatus.Ok) return BucketWriteOutcome.Succeeded;
            if (st == SyncStorageStatus.HostError) return BucketWriteOutcome.Indeterminate;
            return BucketWriteOutcome.Failed;
        }

        public void DeleteScope(string scopeId)
        {
            foreach (SaveBucket bucket in Enum.GetValues(typeof(SaveBucket)))
            {
                _bridge.Remove(MakeKey(scopeId, bucket, 0));
                _bridge.Remove(MakeKey(scopeId, bucket, 1));
            }
        }

        public long? GetRemainingCapacityBytes() => _bridge.GetRemainingBytes();

        private static string MakeKey(string scopeId, SaveBucket bucket, int slotIndex)
            => $"hcgf_{Sanitize(scopeId)}_{(int)bucket}_s{slotIndex}";

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "default";
            var chars = new char[s.Length];
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                chars[i] = char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_';
            }
            return new string(chars);
        }
    }

    public sealed class DefaultPlatformService : IPlatformService
    {
        public PlatformKind Kind
        {
            get
            {
#if UNITY_EDITOR
                return PlatformKind.Editor;
#elif WECHAT_MINIGAME
                return PlatformKind.WeChatMiniGame;
#elif DOUYIN_MINIGAME
                return PlatformKind.DouyinMiniGame;
#elif UNITY_ANDROID
                return PlatformKind.Android;
#elif UNITY_IOS
                return PlatformKind.Ios;
#elif UNITY_WEBGL
                return PlatformKind.WebGl;
#else
                return PlatformKind.Standalone;
#endif
            }
        }

        public bool IsMiniGame => Kind == PlatformKind.WeChatMiniGame || Kind == PlatformKind.DouyinMiniGame;

        public SafeAreaRect GetSafeArea()
        {
#if UNITY_5_3_OR_NEWER
            var r = UnityEngine.Screen.safeArea;
            return new SafeAreaRect(r.x, r.y, r.width, r.height);
#else
            return new SafeAreaRect(0f, 0f, 1080f, 1920f);
#endif
        }

        public UniTask InitializeAsync(CancellationToken ct = default) => UniTask.CompletedTask;

        public UniTask<OperationResult<string>> LoginAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult<string>.Completed("guest_local"));

        public UniTask<OperationResult> ShareAsync(string title, string imageUrl = null, CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Completed("local_share"));

        public void TriggerGC() => GC.Collect();

        public void SetTargetFrameRate(int fps)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.targetFrameRate = Math.Max(15, fps);
#endif
        }
    }

    public sealed class DefaultHapticsService : IHapticsService
    {
        public bool Enabled { get; set; } = true;
        public void Play(HapticIntensity intensity)
        {
            if (!Enabled || intensity == HapticIntensity.None) return;
#if UNITY_5_3_OR_NEWER && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (intensity >= HapticIntensity.Heavy)
                UnityEngine.Handheld.Vibrate();
#endif
        }
    }

    public sealed class NullGameRecorderService : IGameRecorderService
    {
        public bool IsSupported => false;
        public bool IsRecording => false;
        public void StartRecording() { }
        public void StopRecording() { }
        public UniTask<OperationResult> ShareRecordingAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported));
    }

    public sealed class NullSidebarService : ISidebarService
    {
        public bool IsSupported => false;
        public UniTask<bool> CheckEnteredFromSidebarAsync(CancellationToken ct = default) => UniTask.FromResult(false);
        public UniTask<OperationResult> NavigateToSidebarAsync(CancellationToken ct = default)
            => UniTask.FromResult(OperationResult.Unavailable(ErrorCode.PlatformUnsupported));
    }

    [HcgfProvider(Contract = typeof(IPlatformService), Id = "hcgf.platform.default", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class DefaultPlatformProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DefaultPlatformService, IPlatformService>();
    }

    [HcgfProvider(Contract = typeof(IHapticsService), Id = "hcgf.haptics.default", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class DefaultHapticsProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<DefaultHapticsService, IHapticsService>();
    }

    [HcgfProvider(Contract = typeof(IGameRecorderService), Id = "hcgf.recorder.null", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class NullRecorderProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NullGameRecorderService, IGameRecorderService>();
    }

    [HcgfProvider(Contract = typeof(ISidebarService), Id = "hcgf.sidebar.null", Kind = ProviderKind.Production, Platforms = HcgfPlatforms.All)]
    internal sealed class NullSidebarProviderInstaller : IHcgfProviderInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
            => registrar.RegisterSingleton<NullSidebarService, ISidebarService>();
    }
}
