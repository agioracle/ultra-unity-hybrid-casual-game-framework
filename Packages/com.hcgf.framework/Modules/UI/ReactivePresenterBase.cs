using System;
using HCGF.Contracts.UI;
#if HCGF_HAS_R3
using R3;
#endif

namespace HCGF.UI
{
    /// <summary>
    /// Scope-restricted Passive MVP presenter base (Ch 14.2 / Ch 23):
    /// ties all reactive UI subscriptions strictly to WindowScope so closing a window
    /// deterministically disposes every binding with zero memory leaks.
    /// R3 reactive helpers activate automatically when com.cysharp.r3 (HCGF_HAS_R3) is installed.
    /// </summary>
    public abstract class ReactivePresenterBase<TView, TArgs> : WindowPresenterBase<TView, TArgs>
        where TView : class, IWindowView
    {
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

        protected void BindDisposable(IDisposable subscription)
        {
            if (subscription != null)
                Scope.Track(subscription);
        }

        protected override void OnClosed()
        {
#if HCGF_HAS_R3
            _openBag = null;
#endif
            base.OnClosed();
        }
    }

#if HCGF_HAS_R3
    public static class RedDotR3Extensions
    {
        /// <summary>
        /// Projects an IRedDotService path into a live R3 ReadOnlyReactiveProperty&lt;int&gt;
        /// tied to the provided CompositeDisposable (e.g. WindowScope OpenDisposables).
        /// </summary>
        public static ReadOnlyReactiveProperty<int> ObserveCount(
            this IRedDotService redDots,
            string path,
            CompositeDisposable disposables)
        {
            var prop = new ReactiveProperty<int>(redDots != null ? redDots.GetCount(path) : 0);
            if (disposables != null)
                prop.AddTo(disposables);
            if (redDots != null && !string.IsNullOrWhiteSpace(path))
            {
                var sub = redDots.Subscribe(path, count => prop.Value = count);
                if (disposables != null)
                    sub.AddTo(disposables);
            }
            return prop;
        }
    }
#endif
}
