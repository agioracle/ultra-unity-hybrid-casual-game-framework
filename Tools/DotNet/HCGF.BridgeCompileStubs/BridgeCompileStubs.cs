// Offline CI doubles for bridge compilation and scripted callback tests. Never packaged in UPM.
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace UnityEngine
{
    public class Object
    {
        public string name { get; set; }
        public int GetInstanceID() => GetHashCode();
        public static T Instantiate<T>(T original, Transform parent = null, bool worldPositionStays = false) where T : Object => original;
        public static void Destroy(Object obj) { }
        public static void DestroyImmediate(Object obj) { }
        public static void DontDestroyOnLoad(Object target) { }
        public static bool operator ==(Object a, Object b) => ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !ReferenceEquals(a, b);
        public override bool Equals(object obj) => ReferenceEquals(this, obj);
        public override int GetHashCode() => base.GetHashCode();
    }

    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
        public static Vector2 one => new Vector2(1f, 1f);
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
    }

    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero => default;
        public static Vector3 one => new Vector3(1, 1, 1);
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => a;
    }

    public struct Quaternion
    {
        public static Quaternion identity => default;
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public Vector2 position => new Vector2(x, y);
        public Vector2 size => new Vector2(width, height);
        public static bool operator ==(Rect a, Rect b) => a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height;
        public static bool operator !=(Rect a, Rect b) => !(a == b);
        public override bool Equals(object obj) => obj is Rect r && this == r;
        public override int GetHashCode() => HashCode.Combine(x, y, width, height);
    }

    public struct Color
    {
        public float r, g, b, a;
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; } = new GameObject();
        public Transform transform { get; } = new Transform();
        public T GetComponent<T>() => default;
        public T GetComponentInChildren<T>(bool includeInactive = false) => default;
        public bool TryGetComponent<T>(out T comp) { comp = default; return false; }
    }

    public class Transform : Component
    {
        public Vector3 localScale { get; set; }
        public Vector3 position { get; set; }
        public void SetParent(Transform parent, bool worldPositionStays = true) { }
        public void SetPositionAndRotation(Vector3 pos, Quaternion rot) { }
    }

    public class RectTransform : Transform
    {
        public Vector2 anchorMin { get; set; }
        public Vector2 anchorMax { get; set; }
        public Vector2 offsetMin { get; set; }
        public Vector2 offsetMax { get; set; }
        public Vector2 sizeDelta { get; set; }
        public Vector2 anchoredPosition { get; set; }
    }

    public class GameObject : Object
    {
        public Transform transform { get; } = new Transform();
        public bool activeSelf { get; private set; } = true;
        public GameObject() { }
        public GameObject(string name, params Type[] components) { this.name = name; }
        public void SetActive(bool value) => activeSelf = value;
        public T GetComponent<T>() => default;
        public T GetComponentInChildren<T>(bool includeInactive = false) => default;
        public bool TryGetComponent<T>(out T comp) { comp = default; return false; }
        public T AddComponent<T>() where T : Component, new() => new T();
    }

    public class Behaviour : Component { public bool enabled { get; set; } = true; }
    public class MonoBehaviour : Behaviour { }
    public class ScriptableObject : Object { }
    public class Canvas : Behaviour { public bool overrideSorting { get; set; } public int sortingOrder { get; set; } }
    public class CanvasGroup : Component { public float alpha { get; set; } public bool interactable { get; set; } public bool blocksRaycasts { get; set; } }
    public class TextAsset : Object { public string text { get; set; } = string.Empty; }
    public class Sprite : Object { }
    public class AudioClip : Object { }
    public static class AudioListener { public static bool pause { get; set; } }
    public class AudioSource : Behaviour
    {
        public AudioClip clip { get; set; }
        public bool loop { get; set; }
        public bool playOnAwake { get; set; }
        public bool mute { get; set; }
        public float pitch { get; set; } = 1f;
        public float volume { get; set; }
        public bool isPlaying { get; }
        public void Play() { }
        public void Stop() { }
        public void Pause() { }
        public void UnPause() { }
        public void PlayOneShot(AudioClip clip, float volumeScale = 1f) { }
    }
    public enum KeyCode { Escape = 27 }
    public static class Input { public static bool GetKeyDown(KeyCode key) => false; }

    public static class Screen { public static Rect safeArea => default; public static int width => 1080; public static int height => 1920; }
    public static class Application
    {
        public static bool isPlaying => true;
        public static string persistentDataPath => "/tmp";
        public static int targetFrameRate { get; set; }
        public static event Action lowMemory { add { } remove { } }
    }
    public static class Time { public static float deltaTime => 0.016f; public static float unscaledDeltaTime => 0.016f; public static double realtimeSinceStartupAsDouble => 0.0; }
    public static class Debug { public static void Log(object m) { } public static void LogWarning(object m) { } public static void LogError(object m) { } public static void LogException(Exception e) { } }
    public static class Mathf { public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v); public static float Lerp(float a, float b, float t) => a + (b - a) * t; }

    public class ResourceRequest { public bool isDone => true; public Object asset => null; }
    public static class Resources
    {
        public static ResourceRequest LoadAsync(string path, Type type) => new ResourceRequest();
        public static AsyncOperation UnloadUnusedAssets() => new AsyncOperation();
    }
    public class AsyncOperation { public bool isDone => true; public float progress => 1f; }

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string h) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string t) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class MinAttribute : Attribute { public MinAttribute(float min) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class CreateAssetMenuAttribute : Attribute { public string menuName; public string fileName; }
    [AttributeUsage(AttributeTargets.Class)] public sealed class RequireComponent : Attribute { public RequireComponent(Type a) { } public RequireComponent(Type a, Type b) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class ExecuteAlways : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { } }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }

    namespace SceneManagement
    {
        public enum LoadSceneMode { Single = 0, Additive = 1 }
        public struct Scene { public bool IsValid() => false; public bool isLoaded => false; }
        public static class SceneManager
        {
            public static AsyncOperation LoadSceneAsync(string name, LoadSceneMode mode) => new AsyncOperation();
            public static AsyncOperation UnloadSceneAsync(Scene scene) => new AsyncOperation();
            public static Scene GetSceneByName(string name) => default;
        }
    }

    namespace Events
    {
        public delegate void UnityAction();
    }

    namespace UI
    {
        public class GraphicRaycaster : Behaviour { }
        public class Graphic : Behaviour { public Color color { get; set; } public bool raycastTarget { get; set; } = true; }
        public class Text : Graphic { public string text { get; set; } }
        public class Image : Graphic { public Sprite sprite { get; set; } }
        public class Button : Behaviour
        {
            public sealed class ButtonClickedEvent
            {
                private Action _handlers;
                public void AddListener(UnityEngine.Events.UnityAction call) => _handlers += () => call?.Invoke();
                public void RemoveListener(UnityEngine.Events.UnityAction call) { }
                public void Invoke() => _handlers?.Invoke();
            }
            public bool interactable { get; set; } = true;
            public ButtonClickedEvent onClick { get; } = new ButtonClickedEvent();
        }
        public class CanvasScaler : Behaviour
        {
            public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize }
            public enum ScreenMatchMode { MatchWidthOrHeight, Expand }
            public ScaleMode uiScaleMode { get; set; }
            public Vector2 referenceResolution { get; set; }
            public ScreenMatchMode screenMatchMode { get; set; }
            public float matchWidthOrHeight { get; set; }
        }
    }
}

namespace TMPro
{
    public class TMP_Text : UnityEngine.UI.Graphic { public string text { get; set; } }
}

namespace WeChatWASM
{
    public class SafeArea { public double left, top, width, height; }
    public class WindowInfo { public SafeArea safeArea; public double pixelRatio = 1.0; public double windowHeight = 1920.0; public double windowWidth = 1080.0; }
    public class DeviceInfo { public string platform = "android"; }
    public class StorageInfo { public int currentSize; public int limitSize; }
    public class LoginSuccessCallbackResult { public string code; }
    public class GeneralCallbackResult { public string errMsg; public int errCode; }
    public class LoginOption { public Action<LoginSuccessCallbackResult> success; public Action<GeneralCallbackResult> fail; }
    public class ShareAppMessageOption { public string title; public string imageUrl; }
    public class VibrateShortOption { public string type; }
    public class VibrateLongOption { }
    public class WXCreateRewardedVideoAdParam { public string adUnitId; }
    public class WXCreateInterstitialAdParam { public string adUnitId; }
    public class Style { public int left, top, width; }
    public class WXCreateBannerAdParam { public string adUnitId; public int adIntervals; public Style style; }
    public class WXRewardedVideoAdOnCloseResponse { public bool isEnded; }
    public class WXADErrorResponse { public int errCode; public string errMsg; }
    public class WXBaseAd
    {
        public int Shows, Loads;
        public bool Destroyed;
        public Action<GeneralCallbackResult> ShowFailed, Loaded;
        public Action<WXADErrorResponse> Error;
        public void Show(Action<GeneralCallbackResult> success = null, Action<GeneralCallbackResult> failed = null)
        {
            Shows++;
            ShowFailed = failed;
        }
        public void Load(Action<GeneralCallbackResult> success = null, Action<GeneralCallbackResult> failed = null)
        {
            Loads++;
            Loaded = success;
        }
        public void OnError(Action<WXADErrorResponse> cb) => Error += cb;
        public void OffError(Action<WXADErrorResponse> cb) => Error -= cb;
        public void Destroy() => Destroyed = true;
    }
    public class WXRewardedVideoAd : WXBaseAd
    {
        public Action<WXRewardedVideoAdOnCloseResponse> Close;
        public void OnClose(Action<WXRewardedVideoAdOnCloseResponse> cb) => Close += cb;
        public void OffClose(Action<WXRewardedVideoAdOnCloseResponse> cb) => Close -= cb;
    }
    public class WXInterstitialAd : WXBaseAd
    {
        public Action Close;
        public void OnClose(Action cb) => Close += cb;
        public void OffClose(Action cb) => Close -= cb;
    }
    public class WXBannerAd
    {
        public int Shows, Hides, Destroys;
        public void Show() => Shows++;
        public void Hide() => Hides++;
        public void Destroy() => Destroys++;
    }
    public class OpenCustomerServiceConversationOption
    {
        public string sessionFrom; public bool showMessageCard; public string sendMessageTitle; public string sendMessagePath;
        public Action<GeneralCallbackResult> success; public Action<GeneralCallbackResult> fail;
    }
    public class RequestMidasPaymentOption
    {
        public string mode; public int env; public string offerId; public string currencyType; public int buyQuantity;
        public string zoneId; public string outTradeNo;
        public Action<GeneralCallbackResult> success; public Action<GeneralCallbackResult> fail;
    }
    public class OnMemoryWarningListenerResult { }
    public static class WX
    {
        public static void OnMemoryWarning(Action<OnMemoryWarningListenerResult> cb) { }
        public static void OffMemoryWarning(Action<OnMemoryWarningListenerResult> cb) { }
        public static int InitCalls;
        public static void InitSDK(Action<int> cb) { InitCalls++; cb(0); }
        public static LoginOption LastLogin;
        public static void Login(LoginOption opt) => LastLogin = opt;
        public static ShareAppMessageOption LastShare;
        public static void ShareAppMessage(ShareAppMessageOption opt) => LastShare = opt;
        public static WindowInfo GetWindowInfo() => new WindowInfo();
        public static string PlatformOverride;
        public static DeviceInfo GetDeviceInfo() => new DeviceInfo { platform = PlatformOverride ?? "android" };
        public static void TriggerGC() { }
        public static void SetPreferredFramesPerSecond(int fps) { }
        public static void VibrateShort(VibrateShortOption opt) { }
        public static void VibrateLong(VibrateLongOption opt) { }
        public static Func<string, string, object[], string> InvokeHost;
        public static string CallJSFunctionWithReturn(string sdk, string method, params object[] args)
            => InvokeHost(sdk, method, args);
        public static bool StorageHasKeySync(string k) => false;
        public static string StorageGetStringSync(string k, string def) => def;
        public static void StorageSetStringSync(string k, string v) { }
        public static void StorageDeleteKeySync(string k) { }
        public static StorageInfo GetStorageInfoSync() => new StorageInfo();
        public static WXRewardedVideoAd Rewarded;
        public static WXInterstitialAd Interstitial;
        public static string LastUnit;
        public static WXRewardedVideoAd CreateRewardedVideoAd(WXCreateRewardedVideoAdParam p)
        {
            LastUnit = p.adUnitId;
            return Rewarded = new WXRewardedVideoAd();
        }
        public static WXInterstitialAd CreateInterstitialAd(WXCreateInterstitialAdParam p) => Interstitial = new WXInterstitialAd();
        public static WXBannerAd Banner;
        public static WXBannerAd CreateBannerAd(WXCreateBannerAdParam p) => Banner = new WXBannerAd();
        public static void OpenCustomerServiceConversation(OpenCustomerServiceConversationOption opt) { }
        public static Action<RequestMidasPaymentOption> Payment;
        public static void RequestMidasPayment(RequestMidasPaymentOption opt) => Payment(opt);
    }
}

namespace TTSDK
{
    namespace UNBridgeLib.LitJson
    {
        public class JsonData
        {
            private readonly Dictionary<string, object> _d = new Dictionary<string, object>();
            public object this[string key] { get => _d.TryGetValue(key, out var v) ? v : null; set => _d[key] = value; }
        }
    }
    public struct TTSafeArea { public float left, top, width, height; }
    public class TTSystemInfo { public TTSafeArea safeArea; public double pixelRatio = 1; public int screenHeight = 1920; public string platform = "android"; }
    public sealed class ContainerEnv
    {
        public string From, Location;
        public string GetLaunchFrom() => From;
        public string GetLocation() => Location;
    }
    public class LaunchOption { public string Scene; public Dictionary<string, string> Query; }
    public class CreateRewardedVideoAdParam { public string AdUnitId; }
    public class CreateInterstitialAdParam { public string InterstitialAdId; }
    public class TTBannerStyle { public int top, left, width; }
    public class CreateBannerAdParam { public string BannerAdId; public int AdIntervals; public TTBannerStyle Style; }
    public delegate void RewardedAdClosedDelegate(bool ended, int count);
    public delegate void AdErrorDelegate(int code, string message);
    public delegate void AdLoadDelegate();
    public delegate void AdCloseDelegate();
    public static class TTSideBar { public enum SceneEnum { SideBar } }
    public class TTRewardedVideoAd
    {
        public event RewardedAdClosedDelegate OnClose;
        public event AdErrorDelegate OnError;
        public bool Subscribed => OnClose != null || OnError != null;
        public int Shows;
        public void Show() => Shows++;
        public void Close(bool ended) => OnClose?.Invoke(ended, 1);
        public void Fail() => OnError?.Invoke(1, "test");
    }
    public class TTInterstitialAd
    {
        public event AdLoadDelegate OnLoad;
        public event AdCloseDelegate OnClose;
        public event AdErrorDelegate OnError;
        public bool Subscribed => OnLoad != null || OnClose != null || OnError != null;
        public bool Destroyed;
        public int Shows, Loads;
        public void Load() => Loads++;
        public void Loaded() => OnLoad?.Invoke();
        public void Show() => Shows++;
        public void Close() => OnClose?.Invoke();
        public void Fail() => OnError?.Invoke(1, "test");
        public void Destroy() => Destroyed = true;
    }
    public class TTBannerAd
    {
        public int Shows, Hides, Destroys;
        public void Show() => Shows++;
        public void Hide() => Hides++;
        public void Destroy() => Destroys++;
    }
    public class TTGameRecorder
    {
        public bool Start(bool audio, int seconds, Action started, Action<int, string> error, Action<string> complete) => false;
        public bool Stop(Action<string> complete, Action<int, string> error) => false;
    }
    public class TTAppLifeCycle { public event Action OnHide { add { } remove { } } public event Action<Dictionary<string, object>> OnShow { add { } remove { } } }
    public class OnMemoryWarningListenerResult { }
    public static class TT
    {
        public static void OnMemoryWarning(Action<OnMemoryWarningListenerResult> cb) { }
        public static class PlayerPrefs
        {
            public static bool HasKey(string k) => false;
            public static string GetString(string k, string def = "") => def;
            public static void SetString(string k, string v) { }
            public static void DeleteKey(string k) { }
            public static void Save() { }
        }
        public static ContainerEnv LaunchEnvironment;
        public static int InitCalls;
        public static void InitSDK(Action<int, ContainerEnv> cb) { InitCalls++; cb(0, LaunchEnvironment); }
        public static Action<string, string, bool> LoginSuccess;
        public static void Login(Action<string, string, bool> success, Action<string> fail, bool forceLogin = true) => LoginSuccess = success;
        public static UNBridgeLib.LitJson.JsonData LastShare;
        public static Action<Dictionary<string, object>> ShareSuccess;
        public static Action ShareCancel;
        public static void ShareAppMessage(UNBridgeLib.LitJson.JsonData data, Action<Dictionary<string, object>> ok, Action<string> err, Action cancel)
        {
            LastShare = data;
            ShareSuccess = ok;
            ShareCancel = cancel;
        }
        public static string PlatformOverride;
        public static TTSystemInfo GetSystemInfo() => new TTSystemInfo { platform = PlatformOverride ?? "android" };
        public static LaunchOption GetLaunchOptionsSync() => new LaunchOption();
        public static TTAppLifeCycle GetAppLifeCycle() => new TTAppLifeCycle();
        public static void Vibrate(long[] pattern) { }
        public static TTRewardedVideoAd Rewarded;
        public static TTInterstitialAd Interstitial;
        public static TTRewardedVideoAd CreateRewardedVideoAd(CreateRewardedVideoAdParam p) => Rewarded = new TTRewardedVideoAd();
        public static TTInterstitialAd CreateInterstitialAd(CreateInterstitialAdParam p) => Interstitial = new TTInterstitialAd();
        public static TTBannerAd Banner;
        public static TTBannerAd CreateBannerAd(CreateBannerAdParam p) => Banner = new TTBannerAd();
        public static Action<Dictionary<string, object>, Action, Action<int, string>> Payment;
        public static void RequestGamePayment(Dictionary<string, object> orderInfo, Action ok, Action<int, string> fail)
            => Payment(orderInfo, ok, fail);
        public static TTGameRecorder GetGameRecorder() => new TTGameRecorder();
        public static Action<Action<bool>> CheckSceneHandler;
        public static int SidebarNavigations;
        public static void CheckScene(TTSideBar.SceneEnum scene, Action<bool> success, Action complete, Action<int, string> error)
        {
            if (CheckSceneHandler != null) CheckSceneHandler(success);
            else { success(true); complete(); }
        }
        public static void NavigateToScene(UNBridgeLib.LitJson.JsonData data, Action success, Action complete, Action<int, string> error)
        { SidebarNavigations++; success(); complete(); }
    }
}

namespace YooAsset
{
    public enum EOperationStatus { None = 0, Succeed = 1, Failed = 2 }
    public enum EPlayMode { EditorSimulateMode, OfflinePlayMode, HostPlayMode, WebPlayMode }
    public class OperationBase { public bool IsDone => true; public EOperationStatus Status => EOperationStatus.Succeed; public string Error => string.Empty; }
    public class AssetHandle { public bool IsDone => true; public EOperationStatus Status => EOperationStatus.Succeed; public string LastError => string.Empty; public object AssetObject => null; public void Release() { } }
    public class SceneHandle { public bool IsDone => true; public EOperationStatus Status => EOperationStatus.Succeed; public string LastError => string.Empty; public float Progress => 1f; public OperationBase UnloadAsync() => new OperationBase(); }
    public class ResourceDownloaderOperation : OperationBase { public int TotalDownloadCount => 0; public void BeginDownload() { } public void CancelDownload() { } }
    public class RequestPackageVersionOperation : OperationBase { public string PackageVersion => "1.0.0"; }
    public class InitializeParameters { }
    public interface IRemoteServices { string GetRemoteMainURL(string fileName); string GetRemoteFallbackURL(string fileName); }
    public class PackageInvokeBuildResult { public string PackageRootDirectory; }
    public static class EditorSimulateModeHelper { public static PackageInvokeBuildResult SimulateBuild(string name) => new PackageInvokeBuildResult(); }
    public class FileSystemParameters
    {
        public static FileSystemParameters CreateDefaultEditorFileSystemParameters(string root) => null;
        public static FileSystemParameters CreateDefaultBuildinFileSystemParameters(object decryptionServices = null, string packageRoot = null) => null;
        public static FileSystemParameters CreateDefaultCacheFileSystemParameters(IRemoteServices services, object decryptionServices = null, string packageRoot = null) => null;
        public static FileSystemParameters CreateDefaultWebServerFileSystemParameters() => null;
        public static FileSystemParameters CreateDefaultWebRemoteFileSystemParameters(IRemoteServices services) => null;
    }
    public class EditorSimulateModeParameters : InitializeParameters { public FileSystemParameters EditorFileSystemParameters; }
    public class OfflinePlayModeParameters : InitializeParameters { public FileSystemParameters BuildinFileSystemParameters; }
    public class HostPlayModeParameters : InitializeParameters { public FileSystemParameters BuildinFileSystemParameters, CacheFileSystemParameters; }
    public class WebPlayModeParameters : InitializeParameters { public FileSystemParameters WebServerFileSystemParameters, WebRemoteFileSystemParameters; }
    public class AssetInfo { public string AssetPath; public bool IsInvalid; }
    public class ResourcePackage
    {
        public AssetInfo GetAssetInfo(string location) => new AssetInfo();
        public bool PackageValid => false;
        public EOperationStatus InitializeStatus => EOperationStatus.None;
        public bool CheckLocationValid(string addr) => true;
        public OperationBase InitializeAsync(InitializeParameters p) => new OperationBase();
        public RequestPackageVersionOperation RequestPackageVersionAsync(bool appendTimeTicks = true, int timeout = 60) => new RequestPackageVersionOperation();
        public OperationBase UpdatePackageManifestAsync(string version, int timeout = 60) => new OperationBase();
        public AssetHandle LoadAssetAsync(string addr, Type t) => new AssetHandle();
        public SceneHandle LoadSceneAsync(string loc, UnityEngine.SceneManagement.LoadSceneMode mode, bool suspendLoad = false) => new SceneHandle();
        public ResourceDownloaderOperation CreateResourceDownloader(string tag, int max, int retry) => new ResourceDownloaderOperation();
        public OperationBase UnloadUnusedAssetsAsync() => new OperationBase();
    }
    public static class YooAssets
    {
        public static bool Initialized => false;
        public static void Initialize() { }
        public static ResourcePackage TryGetPackage(string name) => new ResourcePackage();
        public static ResourcePackage CreatePackage(string name) => new ResourcePackage();
        public static ResourcePackage GetPackage(string name) => new ResourcePackage();
        public static void SetDefaultPackage(ResourcePackage pkg) { }
    }
}

namespace R3
{
    public sealed class CompositeDisposable : IDisposable
    {
        private readonly List<IDisposable> _list = new List<IDisposable>();
        public void Add(IDisposable d) { if (d != null) _list.Add(d); }
        public void Clear() { for (var i = _list.Count - 1; i >= 0; i--) _list[i].Dispose(); _list.Clear(); }
        public void Dispose() => Clear();
    }
    public abstract class Observable<T>
    {
        public abstract IDisposable Subscribe(Action<T> onNext);
    }
    public abstract class ReadOnlyReactiveProperty<T> : Observable<T>
    {
        public abstract T CurrentValue { get; }
    }
    public sealed class ReactiveProperty<T> : ReadOnlyReactiveProperty<T>, IDisposable
    {
        private T _value;
        private readonly List<Action<T>> _subs = new List<Action<T>>();
        public ReactiveProperty(T initial = default) => _value = initial;
        public T Value { get => _value; set { _value = value; foreach (var s in _subs.ToArray()) s(value); } }
        public override T CurrentValue => _value;
        public override IDisposable Subscribe(Action<T> onNext) { onNext(_value); _subs.Add(onNext); return new Sub(() => _subs.Remove(onNext)); }
        public void Dispose() => _subs.Clear();
        private sealed class Sub : IDisposable { private Action _a; public Sub(Action a) => _a = a; public void Dispose() { _a?.Invoke(); _a = null; } }
    }
    public sealed class Subject<T> : Observable<T>, IDisposable
    {
        private readonly List<Action<T>> _subs = new List<Action<T>>();
        public void OnNext(T value) { foreach (var s in _subs.ToArray()) s(value); }
        public override IDisposable Subscribe(Action<T> onNext) { _subs.Add(onNext); return new Sub(() => _subs.Remove(onNext)); }
        public void Dispose() => _subs.Clear();
        private sealed class Sub : IDisposable { private Action _a; public Sub(Action a) => _a = a; public void Dispose() { _a?.Invoke(); _a = null; } }
    }
    public static class DisposableExtensions
    {
        public static T AddTo<T>(this T d, CompositeDisposable bag) where T : IDisposable { bag?.Add(d); return d; }
    }
}

namespace PrimeTween
{
    public enum Ease { Default, Linear, OutQuad, InQuad, OutBack, InBack }
    public struct Tween
    {
        public bool isAlive => false;
        public void Stop() { }
        public static Tween Alpha(UnityEngine.CanvasGroup target, float endValue, float duration, Ease ease = Ease.Default, bool useUnscaledTime = false) => default;
        public static Tween Scale(UnityEngine.Transform target, UnityEngine.Vector3 endValue, float duration, Ease ease = Ease.Default, bool useUnscaledTime = false) => default;
        public static Tween Position(UnityEngine.Transform target, UnityEngine.Vector3 endValue, float duration, Ease ease = Ease.Default, bool useUnscaledTime = false) => default;
    }
}
