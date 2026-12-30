using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Diagnostics;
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

    internal interface IWindowViewBinding
    {
        bool HasAttachedView { get; }
    }

    /// <summary>
    /// Passive MVP presenter owning an explicit WindowScope: closing cancels open-scoped tasks
    /// and disposes UI subscriptions cleanly without ever cancelling commercial transactions.
    /// </summary>
    public abstract class WindowPresenterBase<TView, TArgs> : IWindowPresenter, IFullscreenCullable, IViewAttachablePresenter, IWindowDescriptorConfigurable, IWindowViewBinding where TView : class, IWindowView
    {
        private bool _hasDescriptor;
        private UILayer _descLayer = UILayer.Popup;
        private bool _descCache;
        private bool _descFullscreen;
        private bool _descCloseOnBack = true;

        protected TView View { get; private set; }
        protected WindowScope Scope { get; } = new WindowScope();

        public virtual UILayer Layer => _hasDescriptor ? _descLayer : UILayer.Popup;
        public virtual bool CacheOnClose => _hasDescriptor && _descCache;
        public virtual bool Fullscreen => _hasDescriptor && _descFullscreen;
        public virtual bool CloseOnBack => !_hasDescriptor || _descCloseOnBack;
        public bool IsOpen { get; private set; }
        public bool IsCulledByFullscreen { get; private set; }

        public void ApplyDescriptor(RegisteredWindowDescriptor descriptor)
        {
            _hasDescriptor = true;
            _descLayer = descriptor.Layer;
            _descCache = descriptor.Cache;
            _descFullscreen = descriptor.Fullscreen;
            _descCloseOnBack = descriptor.CloseOnBack;
        }

        bool IWindowViewBinding.HasAttachedView => View != null;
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
            ct.ThrowIfCancellationRequested();
            if (IsOpen)
            {
                // A refresh keeps the view, but must not keep the previous open's listeners.
                BeginClose();
                IsOpen = false;
                try
                {
                    Scope.CloseAndReset();
                    OnClosed();
                    ct.ThrowIfCancellationRequested();
                }
                catch
                {
                    // A synchronous Close from the old token leaves IsOpen false, so
                    // CloseInternal will have nothing to do during stack rollback.
                    View?.SetVisible(false);
                    throw;
                }
            }
            var typed = args is TArgs t ? t : default;
            IsOpen = true;
            IsCulledByFullscreen = false;
            View?.SetVisible(true);
            ct.ThrowIfCancellationRequested();
            if (ct.CanBeCanceled)
            {
                using (ct.Register(() => Scope.CloseAndReset()))
                    await OnOpenAsync(typed, Scope.OpenToken);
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
            BeginClose();
            CloseInternal();
            Scope.Dispose();
            View?.DestroyView();
            View = null;
        }
    }

    public sealed class UIService : IUI, IDisposable
    {
        private readonly Dictionary<Type, Func<IWindowPresenter>> _factories = new Dictionary<Type, Func<IWindowPresenter>>();
        private readonly Dictionary<Type, IWindowPresenter> _cache = new Dictionary<Type, IWindowPresenter>();
        private readonly List<IWindowPresenter> _openStack = new List<IWindowPresenter>();
        private readonly HashSet<Type> _openingTypes = new HashSet<Type>();
        private readonly HashSet<Type> _closingTypes = new HashSet<Type>();
        private readonly Dictionary<Type, CancellationTokenSource> _openingCts = new Dictionary<Type, CancellationTokenSource>();
        private readonly HashSet<Type> _pendingCancelOpen = new HashSet<Type>();
        private readonly Dictionary<Type, RegisteredWindowDescriptor> _descriptors = new Dictionary<Type, RegisteredWindowDescriptor>();
        private readonly HCGF.Contracts.Assets.IAssets _assets;
        private readonly IOperationTracer _tracer;
        private readonly IViewTransition _transition;
        private readonly UIRuntimeSettings _settings;
        private readonly IRedDotService _redDots;
        private readonly IPopupQueue _popups;
        private bool _disposed;
        private Action _acquireInputBlock;
        private Action _releaseInputBlock;
#if UNITY_5_3_OR_NEWER
        private UIRoot _unityRoot;
        private readonly Dictionary<IWindowPresenter, IDisposable> _windowAssetLeases = new Dictionary<IWindowPresenter, IDisposable>();
        private readonly Dictionary<IWindowPresenter, UnityEngine.GameObject> _spawnedWindowObjects = new Dictionary<IWindowPresenter, UnityEngine.GameObject>();
#endif

        public int OpenCount => _openStack.Count;
        public int RegisteredDescriptorCount => _descriptors.Count;
        public UIRuntimeSettings Settings => _settings;
        public IRedDotService RedDots => _redDots;
        public IPopupQueue Popups => _popups;
        public bool HandleBack() => HandleBackPressed();

        public UIService(
            HCGF.Contracts.Assets.IAssets assets = null,
            IOperationTracer tracer = null,
            IViewTransition transition = null,
            UIRuntimeSettings settings = null,
            IRedDotService redDots = null,
            IPopupQueue popups = null)
        {
            _assets = assets;
            _tracer = tracer;
            _transition = transition ?? new FadeScaleViewTransition();
            _settings = settings ?? new UIRuntimeSettings();
            _redDots = redDots ?? new RedDotService();
            _popups = popups ?? new PopupQueueService();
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
            if (_unityRoot != null && _settings != null)
                _unityRoot.ApplySettings(_settings);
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

        public void RegisterFactory(Type presenterType, Func<IWindowPresenter> factory)
        {
            if (presenterType == null) throw new ArgumentNullException(nameof(presenterType));
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            _factories[presenterType] = factory;
        }

        public UniTask<TPresenter> OpenAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter
            => OpenInternalAsync<TPresenter>(null, ct);

        public UniTask<TPresenter> OpenAsync<TPresenter, TArgs>(TArgs args, CancellationToken ct = default) where TPresenter : class, IWindowPresenter
            => OpenInternalAsync<TPresenter>(args, ct);

        private async UniTask<TPresenter> OpenInternalAsync<TPresenter>(object args, CancellationToken ct) where TPresenter : class, IWindowPresenter
        {
            ct.ThrowIfCancellationRequested();
            var type = typeof(TPresenter);

            if (_disposed) throw new ObjectDisposedException(nameof(UIService));
            if (_closingTypes.Contains(type))
                throw new InvalidOperationException($"Window presenter '{type.Name}' is still closing. Await CloseAsync before reopening.");
            if (!_openingTypes.Add(type))
                throw new InvalidOperationException($"Window presenter '{type.Name}' is already opening.");

            _pendingCancelOpen.Remove(type);
            var openCts = ct.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ct)
                : new CancellationTokenSource();
            _openingCts[type] = openCts;
            var effCt = openCts.Token;

            bool acquired = false;
            IWindowPresenter createdPresenter = null;
            IWindowPresenter presenter = null;
            var addedToStack = false;
            try
            {
                _acquireInputBlock?.Invoke();
                acquired = true;
                effCt.ThrowIfCancellationRequested();
                for (int i = 0; i < _openStack.Count; i++)
                {
                    if (_openStack[i].GetType() != type) continue;
                    presenter = _openStack[i];
                    _openStack.RemoveAt(i);
                    break;
                }
                if (presenter == null && !_cache.TryGetValue(type, out presenter))
                {
                    if (!_factories.TryGetValue(type, out var factory))
                        throw new KeyNotFoundException($"Window presenter '{type.Name}' has no registered factory.");
                    presenter = factory();
                    createdPresenter = presenter;
                    if (_descriptors.TryGetValue(type, out var descMeta) &&
                        presenter is IWindowDescriptorConfigurable configurable)
                    {
                        configurable.ApplyDescriptor(descMeta);
                    }

#if UNITY_5_3_OR_NEWER
                    // A factory may already own a scene or procedural view. Do not delay
                    // its first visible frame or replace it with a second prefab.
                    if (_assets != null && _unityRoot != null &&
                        !(presenter is IWindowViewBinding binding && binding.HasAttachedView) &&
                        _descriptors.TryGetValue(type, out var desc) &&
                        !string.IsNullOrEmpty(desc.Address))
                    {
                        var canTryLoad = _assets.ContainsAddress(desc.Address) || _assets is LocalAssetService;
                        if (canTryLoad)
                        {
                            HCGF.Contracts.Assets.AssetLease<UnityEngine.GameObject> lease = default;
                            var loadedOk = false;
                            try
                            {
                                lease = await _assets.LoadAsync<UnityEngine.GameObject>(desc.Address, effCt);
                                loadedOk = true;
                            }
                            catch (KeyNotFoundException)
                            {
                                HcgfLog.Warning("UI", $"Window '{type.Name}' prefab address '{desc.Address}' not found in registered assets or Resources.");
                            }

                            if (loadedOk)
                            {
                                if (_disposed || _pendingCancelOpen.Contains(type) || effCt.IsCancellationRequested)
                                {
                                    lease.Dispose();
                                    throw new OperationCanceledException(effCt);
                                }
                                if (lease.Asset != null && _unityRoot != null)
                                {
                                    UnityEngine.GameObject spawned = null;
                                    try
                                    {
                                        var parent = _unityRoot.GetLayerRoot(desc.Layer);
                                        spawned = UnityEngine.Object.Instantiate(lease.Asset, parent, false);
                                        _spawnedWindowObjects[presenter] = spawned;
                                        _windowAssetLeases[presenter] = lease;
                                    }
                                    catch
                                    {
                                        if (spawned != null)
                                        {
                                            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(spawned);
                                            else UnityEngine.Object.DestroyImmediate(spawned);
                                        }
                                        _spawnedWindowObjects.Remove(presenter);
                                        _windowAssetLeases.Remove(presenter);
                                        lease.Dispose();
                                        throw;
                                    }

                                    if (presenter is IViewAttachablePresenter attachable)
                                    {
                                        var viewComp = spawned.GetComponent<IWindowView>() ?? spawned.GetComponentInChildren<IWindowView>(true);
                                        if (viewComp != null)
                                            attachable.TryAttachView(viewComp);
                                        else
                                            HcgfLog.Warning("UI", $"Prefab at '{desc.Address}' for '{type.Name}' contains no IWindowView component.");
                                    }
                                }
                                else
                                {
                                    lease.Dispose();
                                }
                            }
                        }
                        else
                        {
                            HcgfLog.Warning("UI", $"Window '{type.Name}' prefab address '{desc.Address}' is not registered in IAssets.");
                        }
                    }
#endif
                }

                if (_pendingCancelOpen.Contains(type) || effCt.IsCancellationRequested)
                    throw new OperationCanceledException(effCt);

                if (!_openStack.Contains(presenter))
                {
                    _openStack.Add(presenter);
                    addedToStack = true;
                }

                await presenter.OpenInternalAsync(args, effCt);
                if (_pendingCancelOpen.Contains(type) || effCt.IsCancellationRequested)
                    throw new OperationCanceledException(effCt);

#if UNITY_5_3_OR_NEWER
                if (_spawnedWindowObjects.TryGetValue(presenter, out var openGo) && openGo != null &&
                    UnityEngine.Application.isPlaying && _transition != null)
                {
                    await _transition.ShowAsync(openGo, effCt);
                }
                if (_pendingCancelOpen.Contains(type) || effCt.IsCancellationRequested)
                    throw new OperationCanceledException(effCt);
#endif
                if (createdPresenter != null && presenter.CacheOnClose)
                    _cache[type] = presenter;

                RefreshFullscreenCulling();
                _tracer?.Record(OperationId.Compose("ui", type.Name), "ui_opened", type.Name);
                return (TPresenter)presenter;
            }
            catch
            {
                // During shutdown the stack snapshot already owns the pending presenter.
                if (presenter != null && !(_disposed && addedToStack))
                {
                    if (addedToStack) _openStack.Remove(presenter);
                    if (createdPresenter != null) _cache.Remove(type);
                    ClosePresenterInstance(presenter, discard: createdPresenter != null);
                }
                RefreshFullscreenCulling();
                throw;
            }
            finally
            {
                _openingTypes.Remove(type);
                _pendingCancelOpen.Remove(type);
                _openingCts.Remove(type);
                openCts.Dispose();
                if (acquired) _releaseInputBlock?.Invoke();
            }
        }

        public bool Close<TPresenter>() where TPresenter : class, IWindowPresenter
        {
            var type = typeof(TPresenter);

            if (CancelOpening(type)) return true;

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

        public async UniTask<bool> CloseAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter
        {
            if (_disposed) return false;
            var type = typeof(TPresenter);

            if (CancelOpening(type)) return true;
            if (!_closingTypes.Add(type)) return false;

            var acquired = false;
            try
            {
                IWindowPresenter target = null;
                for (var i = _openStack.Count - 1; i >= 0; i--)
                {
                    if (_openStack[i].GetType() == type)
                    {
                        target = _openStack[i];
                        break;
                    }
                }
                if (target == null) return false;

                _acquireInputBlock?.Invoke();
                acquired = true;
#if UNITY_5_3_OR_NEWER
                if (_spawnedWindowObjects.TryGetValue(target, out var openGo) && openGo != null &&
                    UnityEngine.Application.isPlaying && _transition != null)
                {
                    try { await _transition.HideAsync(openGo, ct); }
                    catch (OperationCanceledException) { }
                }
#else
                await UniTask.CompletedTask;
#endif
                if (_disposed) return true;
                var idx = _openStack.IndexOf(target);
                if (idx >= 0)
                {
                    _openStack.RemoveAt(idx);
                    ClosePresenterInstance(target);
                    RefreshFullscreenCulling();
                }
                return true;
            }
            finally
            {
                _closingTypes.Remove(type);
                if (acquired) _releaseInputBlock?.Invoke();
            }
        }

        private bool CancelOpening(Type type)
        {
            if (!_openingCts.TryGetValue(type, out var cts)) return false;
            if (_pendingCancelOpen.Add(type)) cts.Cancel();
            return true;
        }

        public bool HandleBackPressed()
        {
            if (_openStack.Count == 0) return false;
            // Match RefreshFullscreenCulling(): close the visually topmost CloseOnBack window
            // ordered by UILayer descending, then stack order descending.
            var bestIndex = -1;
            var bestLayer = int.MinValue;
            for (var i = _openStack.Count - 1; i >= 0; i--)
            {
                var p = _openStack[i];
                if (!p.CloseOnBack) continue;
                var layer = (int)p.Layer;
                if (bestIndex < 0 || layer > bestLayer)
                {
                    bestIndex = i;
                    bestLayer = layer;
                }
            }
            if (bestIndex < 0) return false;
            var target = _openStack[bestIndex];
            if (CancelOpening(target.GetType())) return true;
            _openStack.RemoveAt(bestIndex);
            ClosePresenterInstance(target);
            RefreshFullscreenCulling();
            return true;
        }

        private void ClosePresenterInstance(IWindowPresenter p, bool discard = false)
        {
            p.BeginClose();
            p.CloseInternal();
            _tracer?.Record(OperationId.Compose("ui", p.GetType().Name), "ui_closed", p.GetType().Name);
            if (discard || !p.CacheOnClose)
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
            if (_openStack.Count == 0) return;

            // Evaluate fullscreen occlusion ordered by UILayer descending, then stack order descending,
            // so a lower-layer fullscreen window NEVER culls a higher-layer Popup/Toast/Overlay.
            var ordered = new List<(IWindowPresenter Presenter, int Layer, int Index)>(_openStack.Count);
            for (var i = 0; i < _openStack.Count; i++)
                ordered.Add((_openStack[i], (int)_openStack[i].Layer, i));
            ordered.Sort((a, b) =>
            {
                var lc = b.Layer.CompareTo(a.Layer);
                return lc != 0 ? lc : b.Index.CompareTo(a.Index);
            });

            var occluded = false;
            for (var i = 0; i < ordered.Count; i++)
            {
                var p = ordered[i].Presenter;
                if (p is IFullscreenCullable cullable)
                    cullable.SetFullscreenCulled(occluded);
                if (p.Fullscreen)
                    occluded = true;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var owned = new List<IWindowPresenter>(_openStack);
            owned.Reverse();
            foreach (var p in _cache.Values)
                if (!owned.Contains(p)) owned.Add(p);
            _openStack.Clear();
            _cache.Clear();
            // Cancellation may complete an await inline and mutate the dictionary.
            foreach (var type in new List<Type>(_openingCts.Keys)) CancelOpening(type);
            foreach (var p in owned) p.Dispose();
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

    [HcgfModule(Id = "hcgf.ui", DisplayName = "HCGF Passive MVP UI", Order = 50, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Runtime)]
    [HcgfProvidesCapability(typeof(IUIService))]
    [HcgfProvidesCapability(typeof(IUI))]
    [HcgfProvidesCapability(typeof(IRedDotService))]
    [HcgfProvidesCapability(typeof(IPopupQueue))]
    internal sealed class UIModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            var settings = context.GetSettingsOrDefault<UIRuntimeSettings>();
            registrar.RegisterInstance(settings);
#if UNITY_5_3_OR_NEWER && HCGF_HAS_PRIMETWEEN
            registrar.RegisterFactory<IViewTransition>(_ => new PrimeTweenViewTransition());
#else
            registrar.RegisterFactory<IViewTransition>(_ => new FadeScaleViewTransition());
#endif
            registrar.RegisterSingletonAsSelfAnd<RedDotService, IRedDotService>();
            registrar.RegisterSingletonAsSelfAnd<PopupQueueService, IPopupQueue>();
            registrar.RegisterFactory<UIService>(r =>
            {
                r.TryResolve<HCGF.Contracts.Assets.IAssets>(out var assets);
                r.TryResolve<IOperationTracer>(out var tracer);
                r.TryResolve<IViewTransition>(out var transition);
                r.TryResolve<IRedDotService>(out var redDots);
                r.TryResolve<IPopupQueue>(out var popups);
                var ui = new UIService(assets, tracer, transition, settings, redDots, popups);
                if (r.TryResolve<IReadOnlyList<RegisteredWindowDescriptor>>(out var descriptors))
                    ui.RegisterWindowDescriptors(descriptors);
                if (r.TryResolve<IEnumerable<WindowFactoryRegistration>>(out var factories) && factories != null)
                {
                    foreach (var reg in factories)
                        if (reg != null) ui.RegisterFactory(reg.PresenterType, reg.Factory);
                }
                return ui;
            });
            registrar.RegisterFactory<IUIService>(r => r.Resolve<UIService>());
            registrar.RegisterFactory<IUI>(r => r.Resolve<UIService>());
        }
    }
}
