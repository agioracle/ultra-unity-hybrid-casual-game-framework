using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.UI;
#if HCGF_HAS_R3
using R3;
#endif

namespace HCGF.UI
{
    /// <summary>
    /// Unified v2 window presenter base combining Passive MVP lifecycle scoping,
    /// per-button async re-entrancy protection, commercial click isolation, and optional R3 reactivity.
    /// Every subscription registered via BindClick / BindClickAsync / Bind / BindDisposable is
    /// deterministically disposed when the window closes or refreshes.
    /// </summary>
    public abstract class WindowPresenter<TView, TArgs> : WindowPresenterBase<TView, TArgs>
        where TView : class, IWindowView
    {
        private static readonly object DefaultBusyKey = new object();
        private readonly HashSet<object> _busyKeys = new HashSet<object>();
#if HCGF_HAS_R3
        private CompositeDisposable _openBag;

        protected CompositeDisposable OpenDisposables
        {
            get
            {
                if (_openBag == null)
                {
                    _openBag = new CompositeDisposable();
                    Scope.Track(_openBag);
                }
                return _openBag;
            }
        }

        protected void Bind<T>(ReadOnlyReactiveProperty<T> property, Action<T> onNext)
        {
            if (property == null || onNext == null) return;
            property.Subscribe(onNext).AddTo(OpenDisposables);
        }

        protected void Bind<T>(Observable<T> source, Action<T> onNext)
        {
            if (source == null || onNext == null) return;
            source.Subscribe(onNext).AddTo(OpenDisposables);
        }
#endif

        protected bool IsBusy => _busyKeys.Count > 0;
        protected bool IsKeyBusy(object key) => key != null && _busyKeys.Contains(key);

        protected void BindDisposable(IDisposable subscription)
        {
            if (subscription != null)
                Scope.Track(subscription);
        }

#if UNITY_5_3_OR_NEWER
        /// <summary>
        /// Binds a uGUI Button click for the active window open lifecycle and automatically removes
        /// the listener when the window closes or refreshes.
        /// </summary>
        protected void BindClick(UnityEngine.UI.Button button, Action onClick)
        {
            if (button == null || onClick == null) return;
            UnityEngine.Events.UnityAction handler = () => onClick();
            button.onClick.AddListener(handler);
            Scope.Track(new ButtonListenerLease(button, handler));
        }

        /// <summary>
        /// Binds an async uGUI Button click with per-button re-entrancy protection and cancellation
        /// tied to the active WindowScope.
        /// </summary>
        protected void BindClickAsync(UnityEngine.UI.Button button, Func<CancellationToken, UniTask> onClickAsync)
        {
            if (button == null || onClickAsync == null) return;
            UnityEngine.Events.UnityAction handler = () => RunBusyAsync(button, onClickAsync, Scope.OpenToken).Forget();
            button.onClick.AddListener(handler);
            Scope.Track(new ButtonListenerLease(button, handler));
        }

        /// <summary>
        /// Binds a commercial uGUI Button click (IAP / Rewarded Ad) whose underlying transaction runs
        /// decoupled from WindowScope so closing the window never aborts payment/reward fulfillment;
        /// onComplete runs only if the window is still open when the transaction finishes.
        /// </summary>
        protected void BindCommercialClickAsync<TResult>(
            UnityEngine.UI.Button button,
            Func<UniTask<TResult>> transactionWork,
            Action<TResult> onCompleteWhileOpen = null)
        {
            if (button == null || transactionWork == null) return;
            UnityEngine.Events.UnityAction handler = () => RunCommercialBusyAsync(button, transactionWork, onCompleteWhileOpen).Forget();
            button.onClick.AddListener(handler);
            Scope.Track(new ButtonListenerLease(button, handler));
        }

        private sealed class ButtonListenerLease : IDisposable
        {
            private UnityEngine.UI.Button _button;
            private UnityEngine.Events.UnityAction _handler;

            public ButtonListenerLease(UnityEngine.UI.Button button, UnityEngine.Events.UnityAction handler)
            {
                _button = button;
                _handler = handler;
            }

            public void Dispose()
            {
                if (_button != null && _handler != null)
                    _button.onClick.RemoveListener(_handler);
                _button = null;
                _handler = null;
            }
        }
#endif

        protected UniTask RunBusyAsync(Func<CancellationToken, UniTask> work, CancellationToken ct)
            => RunBusyAsync(DefaultBusyKey, work, ct);

        protected async UniTask RunBusyAsync(object busyKey, Func<CancellationToken, UniTask> work, CancellationToken ct)
        {
            var key = busyKey ?? DefaultBusyKey;
            if (work == null || ct.IsCancellationRequested || !_busyKeys.Add(key)) return;
            try
            {
                await work(ct);
            }
            catch (OperationCanceledException) { }
            finally
            {
                _busyKeys.Remove(key);
            }
        }

        protected async UniTask RunCommercialBusyAsync<TResult>(
            object busyKey,
            Func<UniTask<TResult>> transactionWork,
            Action<TResult> onCompleteWhileOpen = null)
        {
            var key = busyKey ?? DefaultBusyKey;
            if (transactionWork == null || !_busyKeys.Add(key)) return;
            var openToken = Scope.OpenToken;
            try
            {
                var result = await transactionWork();
                if (IsOpen && !openToken.IsCancellationRequested)
                    onCompleteWhileOpen?.Invoke(result);
            }
            catch (OperationCanceledException) { }
            finally
            {
                _busyKeys.Remove(key);
            }
        }

        protected override void OnClosed()
        {
            _busyKeys.Clear();
#if HCGF_HAS_R3
            _openBag = null;
#endif
            base.OnClosed();
        }
    }

    /// <summary>
    /// Parameterless WindowPresenter for windows that do not require launch arguments.
    /// </summary>
    public abstract class WindowPresenter<TView> : WindowPresenter<TView, object>
        where TView : class, IWindowView
    {
        protected sealed override UniTask OnOpenAsync(object args, CancellationToken windowCt)
            => OnOpenAsync(windowCt);

        protected virtual UniTask OnOpenAsync(CancellationToken windowCt)
            => UniTask.CompletedTask;
    }
}
