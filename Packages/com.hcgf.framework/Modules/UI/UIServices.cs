using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;

[assembly: HcgfModuleAssembly]

namespace HCGF.UI
{
    /// <summary>
    /// Implemented by presenters whose view visibility can be culled when a fullscreen window opens above them.
    /// </summary>
    public interface IFullscreenCullable
    {
        void SetFullscreenCulled(bool culled);
    }

    /// <summary>
    /// Enables UIService to attach an instantiated IWindowView from an asset prefab directly to its presenter.
    /// </summary>
    public interface IViewAttachablePresenter
    {
        bool TryAttachView(object viewInstance);
    }

    /// <summary>
    /// Passive MVP presenter owning an explicit WindowScope: closing cancels open-scoped tasks
    /// and disposes UI subscriptions cleanly without ever cancelling commercial transactions.
    /// </summary>
    public abstract class WindowPresenterBase<TView, TArgs> : IWindowPresenter, IFullscreenCullable, IViewAttachablePresenter where TView : class, IWindowView
    {
        protected TView View { get; private set; }
        protected WindowScope Scope { get; } = new WindowScope();

        public virtual UILayer Layer => UILayer.Popup;
        public virtual bool CacheOnClose => false;
        public virtual bool Fullscreen => false;
        public virtual bool CloseOnBack => true;
        public bool IsOpen { get; private set; }
        public bool IsCulledByFullscreen { get; private set; }

        public void AttachView(TView view) => View = view;

        public bool TryAttachView(object viewInstance)
        {
            if (viewInstance is TView typed)
            {
                View = typed;
                return true;
            }
            return false;
        }

        public void SetFullscreenCulled(bool culled)
        {
            if (IsCulledByFullscreen == culled) return;
            IsCulledByFullscreen = culled;
            if (IsOpen) View?.SetVisible(!culled);
        }

        public async UniTask OpenInternalAsync(object args, CancellationToken ct)
        {
            var typed = args is TArgs t ? t : default;
            IsOpen = true;
            IsCulledByFullscreen = false;
            View?.SetVisible(true);
            if (ct.CanBeCanceled)
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(Scope.OpenToken, ct))
                    await OnOpenAsync(typed, linked.Token);
            }
            else
            {
                await OnOpenAsync(typed, Scope.OpenToken);
            }
        }

        public void BeginClose()
        {
            if (!IsOpen) return;
            OnBeforeClose();
        }

        public void CloseInternal()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Scope.CloseAndReset();
            View?.SetVisible(false);
            OnClosed();
            if (!CacheOnClose)
            {
                View?.DestroyView();
                View = null;
            }
        }

        protected virtual UniTask OnOpenAsync(TArgs args, CancellationToken windowCt) => UniTask.CompletedTask;
        protected virtual void OnBeforeClose() { }
        protected virtual void OnClosed() { }

        public virtual void Dispose()
        {
            CloseInternal();
            Scope.Dispose();
        }
    }

    public sealed class UIService : IUIService, IDisposable
    {
        private readonly Dictionary<Type, Func<IWindowPresenter>> _factories = new Dictionary<Type, Func<IWindowPresenter>>();
        private readonly Dictionary<Type, IWindowPresenter> _cache = new Dictionary<Type, IWindowPresenter>();
        private readonly List<IWindowPresenter> _openStack = new List<IWindowPresenter>();
        private readonly HashSet<Type> _openingTypes = new HashSet<Type>();
        private readonly Dictionary<Type, RegisteredWindowDescriptor> _descriptors = new Dictionary<Type, RegisteredWindowDescriptor>();
        private readonly HCGF.Contracts.Assets.IAssetService _assets;
        private readonly IOperationTracer _tracer;
        private Action _acquireInputBlock;
        private Action _releaseInputBlock;
#if UNITY_5_3_OR_NEWER
        private UIRoot _unityRoot;
        private readonly Dictionary<IWindowPresenter, IDisposable> _windowAssetLeases = new Dictionary<IWindowPresenter, IDisposable>();
        private readonly Dictionary<IWindowPresenter, UnityEngine.GameObject> _spawnedWindowObjects = new Dictionary<IWindowPresenter, UnityEngine.GameObject>();
#endif

        public int OpenCount => _openStack.Count;
        public int RegisteredDescriptorCount => _descriptors.Count;

        public UIService(HCGF.Contracts.Assets.IAssetService assets = null, IOperationTracer tracer = null)
        {
            _assets = assets;
            _tracer = tracer;
        }

        public void SetInputBlockerHooks(Action acquire, Action release)
        {
            _acquireInputBlock = acquire;
            _releaseInputBlock = release;
        }

#if UNITY_5_3_OR_NEWER
        public void BindUnityHost(UIRoot uiRoot, InputBlocker inputBlocker = null)
        {
            _unityRoot = uiRoot;
            if (inputBlocker != null)
                SetInputBlockerHooks(inputBlocker.Acquire, inputBlocker.Release);
        }
#endif

        public void RegisterDescriptor(RegisteredWindowDescriptor descriptor)
        {
            if (descriptor.PresenterType != null)
                _descriptors[descriptor.PresenterType] = descriptor;
        }

        public void RegisterWindowDescriptors(IEnumerable<RegisteredWindowDescriptor> descriptors)
        {
            if (descriptors == null) return;
            foreach (var d in descriptors)
                RegisterDescriptor(d);
        }

        public bool TryGetDescriptor(Type presenterType, out RegisteredWindowDescriptor descriptor)
        {
            if (presenterType == null) { descriptor = default; return false; }
            return _descriptors.TryGetValue(presenterType, out descriptor);
        }

        public void RegisterFactory<TPresenter>(Func<TPresenter> factory) where TPresenter : class, IWindowPresenter
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            _factories[typeof(TPresenter)] = () => factory();
        }

        public UniTask<TPresenter> OpenAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter
            => OpenInternalAsync<TPresenter>(null, ct);

        public UniTask<TPresenter> OpenAsync<TPresenter, TArgs>(TArgs args, CancellationToken ct = default) where TPresenter : class, IWindowPresenter
            => OpenInternalAsync<TPresenter>(args, ct);

        private async UniTask<TPresenter> OpenInternalAsync<TPresenter>(object args, CancellationToken ct) where TPresenter : class, IWindowPresenter
        {
            ct.ThrowIfCancellationRequested();
            var type = typeof(TPresenter);
            if (!_openingTypes.Add(type))
                throw new InvalidOperationException($"Window presenter '{type.Name}' is already opening.");

            _acquireInputBlock?.Invoke();
            IWindowPresenter createdPresenter = null;
            IWindowPresenter presenter = null;
            var addedToStack = false;
            try
            {
                if (!_cache.TryGetValue(type, out presenter))
                {
                    if (!_factories.TryGetValue(type, out var factory))
                        throw new KeyNotFoundException($"Window presenter '{type.Name}' has no registered factory.");
                    presenter = factory();
                    createdPresenter = presenter;

#if UNITY_5_3_OR_NEWER
                    if (_assets != null && _unityRoot != null &&
                        _descriptors.TryGetValue(type, out var desc) &&
                        !string.IsNullOrEmpty(desc.Address) &&
                        _assets.ContainsAddress(desc.Address))
                    {
                        var lease = await _assets.LoadAsync<UnityEngine.GameObject>(desc.Address, ct);
                        if (lease.Asset != null)
                        {
                            var parent = _unityRoot.GetLayerRoot(desc.Layer);
                            var spawned = UnityEngine.Object.Instantiate(lease.Asset, parent, false);
                            _spawnedWindowObjects[presenter] = spawned;
                            _windowAssetLeases[presenter] = lease;

                            if (presenter is IViewAttachablePresenter attachable)
                            {
                                var viewComp = spawned.GetComponent<IWindowView>() ?? spawned.GetComponentInChildren<IWindowView>(true);
                                if (viewComp != null)
                                    attachable.TryAttachView(viewComp);
                            }
                        }
                        else
                        {
                            lease.Dispose();
                        }
                    }
#endif
                }

                if (!_openStack.Contains(presenter))
                {
                    _openStack.Add(presenter);
                    addedToStack = true;
                }

                await presenter.OpenInternalAsync(args, ct);
#if UNITY_5_3_OR_NEWER
                if (_spawnedWindowObjects.TryGetValue(presenter, out var openGo) && openGo != null &&
                    openGo.TryGetComponent<UnityEngine.CanvasGroup>(out var cg) && UnityEngine.Application.isPlaying)
                {
                    await FadeScaleTransition.PlayAsync(cg, openGo.transform, show: true, durationSeconds: 0.12f, ct: ct);
                }
#endif
                if (createdPresenter != null && presenter.CacheOnClose)
                    _cache[type] = presenter;

                RefreshFullscreenCulling();
                _tracer?.Record(OperationId.Compose("ui", type.Name), "ui_opened", type.Name);
                return (TPresenter)presenter;
            }
            catch
            {
                if (addedToStack && presenter != null)
                    _openStack.Remove(presenter);
                if (createdPresenter != null)
                {
                    ClosePresenterInstance(createdPresenter);
                    _cache.Remove(type);
                }
                else if (presenter != null && presenter.IsOpen)
                {
                    presenter.BeginClose();
                    presenter.CloseInternal();
                }
                RefreshFullscreenCulling();
                throw;
            }
            finally
            {
                _openingTypes.Remove(type);
                _releaseInputBlock?.Invoke();
            }
        }

        public bool Close<TPresenter>() where TPresenter : class, IWindowPresenter
        {
            var type = typeof(TPresenter);
            for (var i = _openStack.Count - 1; i >= 0; i--)
            {
                if (_openStack[i].GetType() == type)
                {
                    var p = _openStack[i];
                    _openStack.RemoveAt(i);
                    ClosePresenterInstance(p);
                    RefreshFullscreenCulling();
                    return true;
                }
            }
            return false;
        }

        public bool HandleBackPressed()
        {
            for (var i = _openStack.Count - 1; i >= 0; i--)
            {
                var p = _openStack[i];
                if (!p.CloseOnBack) continue;
                _openStack.RemoveAt(i);
                ClosePresenterInstance(p);
                RefreshFullscreenCulling();
                return true;
            }
            return false;
        }

        private void ClosePresenterInstance(IWindowPresenter p)
        {
            p.BeginClose();
            p.CloseInternal();
            _tracer?.Record(OperationId.Compose("ui", p.GetType().Name), "ui_closed", p.GetType().Name);
            if (!p.CacheOnClose)
            {
                p.Dispose();
#if UNITY_5_3_OR_NEWER
                if (_spawnedWindowObjects.TryGetValue(p, out var go))
                {
                    _spawnedWindowObjects.Remove(p);
                    if (go != null)
                    {
                        if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(go);
                        else UnityEngine.Object.DestroyImmediate(go);
                    }
                }
                if (_windowAssetLeases.TryGetValue(p, out var lease))
                {
                    _windowAssetLeases.Remove(p);
                    lease.Dispose();
                }
#endif
            }
        }

        private void RefreshFullscreenCulling()
        {
            var occluded = false;
            for (var i = _openStack.Count - 1; i >= 0; i--)
            {
                var p = _openStack[i];
                if (p is IFullscreenCullable cullable)
                    cullable.SetFullscreenCulled(occluded);
                if (p.Fullscreen)
                    occluded = true;
            }
        }

        public void Dispose()
        {
            var disposed = new HashSet<IWindowPresenter>();
            for (var i = _openStack.Count - 1; i >= 0; i--)
                if (disposed.Add(_openStack[i])) _openStack[i].Dispose();
            _openStack.Clear();
            foreach (var kv in _cache)
                if (disposed.Add(kv.Value)) kv.Value.Dispose();
            _cache.Clear();
#if UNITY_5_3_OR_NEWER
            foreach (var kv in _spawnedWindowObjects)
            {
                if (kv.Value != null)
                {
                    if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(kv.Value);
                    else UnityEngine.Object.DestroyImmediate(kv.Value);
                }
            }
            _spawnedWindowObjects.Clear();
            foreach (var kv in _windowAssetLeases)
                kv.Value.Dispose();
            _windowAssetLeases.Clear();
#endif
        }
    }

    /// <summary>
    /// Hierarchical prefix-tree red-dot aggregator (e.g. "home/shop/daily" rolls up automatically
    /// into "home/shop" and "home") with leak-free subscription disposal.
    /// </summary>
    public sealed class RedDotService : IRedDotService
    {
        private sealed class Node
        {
            public readonly string FullPath;
            public readonly Node Parent;
            public readonly Dictionary<string, Node> Children = new Dictionary<string, Node>(StringComparer.Ordinal);
            public readonly List<Action<int>> Subscribers = new List<Action<int>>(2);
            public int LeafCount;
            public int TotalCount;

            public Node(string fullPath, Node parent)
            {
                FullPath = fullPath;
                Parent = parent;
            }
        }

        private readonly Node _root = new Node(string.Empty, null);

        public void SetCount(string path, int count)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var clamped = count < 0 ? 0 : count;
            var node = GetOrCreateNode(Normalize(path));
            var delta = clamped - node.LeafCount;
            if (delta == 0) return;

            node.LeafCount = clamped;
            var cur = node;
            while (cur != null && cur != _root)
            {
                cur.TotalCount += delta;
                for (var i = cur.Subscribers.Count - 1; i >= 0; i--)
                    cur.Subscribers[i](cur.TotalCount);
                cur = cur.Parent;
            }
        }

        public int GetCount(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return 0;
            var node = FindNode(Normalize(path));
            return node?.TotalCount ?? 0;
        }

        public IDisposable Subscribe(string path, Action<int> onChanged)
        {
            if (string.IsNullOrWhiteSpace(path) || onChanged == null) return EmptyDisposable.Instance;
            var node = GetOrCreateNode(Normalize(path));
            node.Subscribers.Add(onChanged);
            onChanged(node.TotalCount);
            return new Sub(node, onChanged);
        }

        private Node GetOrCreateNode(string normalized)
        {
            var segments = normalized.Split('/');
            var cur = _root;
            var built = string.Empty;
            for (var i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (seg.Length == 0) continue;
                built = built.Length == 0 ? seg : built + "/" + seg;
                if (!cur.Children.TryGetValue(seg, out var next))
                {
                    next = new Node(built, cur);
                    cur.Children[seg] = next;
                }
                cur = next;
            }
            return cur;
        }

        private Node FindNode(string normalized)
        {
            var segments = normalized.Split('/');
            var cur = _root;
            for (var i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (seg.Length == 0) continue;
                if (!cur.Children.TryGetValue(seg, out cur)) return null;
            }
            return cur;
        }

        private static string Normalize(string path) => path.Trim().Trim('/');

        private sealed class Sub : IDisposable
        {
            private Node _node;
            private Action<int> _cb;
            public Sub(Node node, Action<int> cb) { _node = node; _cb = cb; }
            public void Dispose() { _node?.Subscribers.Remove(_cb); _node = null; _cb = null; }
        }

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new EmptyDisposable();
            public void Dispose() { }
        }
    }

    /// <summary>
    /// Priority-ordered sequential popup scheduler with condition re-evaluation and pause/resume control.
    /// </summary>
    public sealed class PopupQueueService : IPopupQueue, IDisposable
    {
        private readonly struct Entry
        {
            public readonly int Priority;
            public readonly long Seq;
            public readonly Func<bool> CanShow;
            public readonly Func<CancellationToken, UniTask> ShowAction;

            public Entry(int priority, long seq, Func<bool> canShow, Func<CancellationToken, UniTask> showAction)
            {
                Priority = priority;
                Seq = seq;
                CanShow = canShow;
                ShowAction = showAction;
            }
        }

        private readonly List<Entry> _queue = new List<Entry>(8);
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private long _nextSeq;
        private bool _paused;
        private bool _running;

        public int PendingCount => _queue.Count;

        public void Enqueue(int priority, Func<bool> canShow, Func<CancellationToken, UniTask> showAction)
        {
            if (showAction == null) return;
            _queue.Add(new Entry(priority, _nextSeq++, canShow, showAction));
            _queue.Sort((a, b) =>
            {
                var c = b.Priority.CompareTo(a.Priority); // Higher priority first
                return c != 0 ? c : a.Seq.CompareTo(b.Seq);
            });
            PumpAsync().Forget();
        }

        public void Pause() => _paused = true;

        public void Resume()
        {
            _paused = false;
            PumpAsync().Forget();
        }

        public void Clear()
        {
            _queue.Clear();
            _cts.Cancel();
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }

        public async UniTask DrainNowAsync(CancellationToken ct = default)
        {
            if (_running || _paused) return;
            _running = true;
            try
            {
                while (!_paused && _queue.Count > 0 && !ct.IsCancellationRequested)
                {
                    var next = _queue[0];
                    _queue.RemoveAt(0);
                    if (next.CanShow != null && !next.CanShow())
                        continue;
                    await next.ShowAction(ct);
                }
            }
            finally
            {
                _running = false;
            }
            if (!_paused && _queue.Count > 0 && !ct.IsCancellationRequested && !_cts.IsCancellationRequested)
                PumpAsync().Forget();
        }

        private UniTask PumpAsync() => DrainNowAsync(_cts.Token);

        public void Dispose()
        {
            _queue.Clear();
            _cts.Cancel();
            _cts.Dispose();
        }
    }

    [HcgfModule(Id = "hcgf.ui", DisplayName = "HCGF Passive MVP UI", Order = 50, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfProvidesCapability(typeof(IUIService))]
    [HcgfProvidesCapability(typeof(IRedDotService))]
    [HcgfProvidesCapability(typeof(IPopupQueue))]
    internal sealed class UIModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<UIService>(r =>
            {
                r.TryResolve<HCGF.Contracts.Assets.IAssetService>(out var assets);
                r.TryResolve<IOperationTracer>(out var tracer);
                var ui = new UIService(assets, tracer);
                if (r.TryResolve<IReadOnlyList<RegisteredWindowDescriptor>>(out var descriptors))
                    ui.RegisterWindowDescriptors(descriptors);
                return ui;
            });
            registrar.RegisterFactory<IUIService>(r => r.Resolve<UIService>());
            registrar.RegisterSingletonAsSelfAnd<RedDotService, IRedDotService>();
            registrar.RegisterSingletonAsSelfAnd<PopupQueueService, IPopupQueue>();
        }
    }
}
