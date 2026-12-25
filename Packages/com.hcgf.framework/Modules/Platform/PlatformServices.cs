using System;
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
    /// Pure-C# delegate bridge for MiniGame official SDK synchronous KV storage APIs
    /// (e.g. WeChatWASM.WX.Storage*Sync, TTSDK.TT.PlayerPrefs.*).
    /// Zero custom .jslib / P/Invoke; never coerces host exceptions into NotFound or Ok.
    /// </summary>
    public class DelegateSyncStorageBridge : ISyncStorageBridge
    {
        private readonly Func<string, bool> _hasKey;
        private readonly Func<string, string> _getString;
        private readonly Action<string, string> _setString;
        private readonly Action<string> _deleteKey;
        private readonly Func<long?> _getRemainingBytes;

        public DelegateSyncStorageBridge(
            Func<string, bool> hasKey = null,
            Func<string, string> getString = null,
            Action<string, string> setString = null,
            Action<string> deleteKey = null,
            Func<long?> getRemainingBytes = null)
        {
            _hasKey = hasKey;
            _getString = getString;
            _setString = setString;
            _deleteKey = deleteKey;
            _getRemainingBytes = getRemainingBytes;
        }

        public SyncStorageResult GetString(string key)
        {
            if (_getString == null)
                return new SyncStorageResult(SyncStorageStatus.Unsupported);

            var k = key ?? string.Empty;
            try
            {
                if (_hasKey != null && !_hasKey(k))
                    return new SyncStorageResult(SyncStorageStatus.NotFound);

                var val = _getString(k);
                if (val == null)
                    return new SyncStorageResult(SyncStorageStatus.NotFound);

                return new SyncStorageResult(SyncStorageStatus.Ok, val);
            }
            catch
            {
                return new SyncStorageResult(SyncStorageStatus.HostError);
            }
        }

        public SyncStorageStatus SetString(string key, string value)
        {
            if (_setString == null)
                return SyncStorageStatus.Unsupported;

            try
            {
                _setString(key ?? string.Empty, value ?? string.Empty);
                return SyncStorageStatus.Ok;
            }
            catch
            {
                return SyncStorageStatus.HostError;
            }
        }

        public SyncStorageStatus Remove(string key)
        {
            if (_deleteKey == null)
                return SyncStorageStatus.Unsupported;

            try
            {
                _deleteKey(key ?? string.Empty);
                return SyncStorageStatus.Ok;
            }
            catch
            {
                return SyncStorageStatus.HostError;
            }
        }

        public long? GetRemainingBytes()
        {
            if (_getRemainingBytes == null)
                return null;

            try
            {
                return _getRemainingBytes();
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Bridges MiniGame official SDK synchronous key-value storage (WeChatWASM.WX / TTSDK.TT) cleanly into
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
