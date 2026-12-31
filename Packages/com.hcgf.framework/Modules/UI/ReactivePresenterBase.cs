using HCGF.Contracts.UI;
#if HCGF_HAS_R3
using R3;
#endif

namespace HCGF.UI
{
    /// <summary>
    /// Compatibility alias over unified WindowPresenter&lt;TView, TArgs&gt;.
    /// Prefer inheriting WindowPresenter&lt;TView&gt; or WindowPresenter&lt;TView, TArgs&gt; in v2 code.
    /// </summary>
    public abstract class ReactivePresenterBase<TView, TArgs> : WindowPresenter<TView, TArgs>
        where TView : class, IWindowView
    {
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
