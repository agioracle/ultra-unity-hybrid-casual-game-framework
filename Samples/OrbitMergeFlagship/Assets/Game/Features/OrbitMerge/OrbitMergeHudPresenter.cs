using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;
using R3;

namespace Game.Features.OrbitMerge
{
    public interface IOrbitMergeHudView : IWindowView
    {
        event Action MergeClicked;
        event Action UndoClicked;
        event Action ConsentClicked;
        event Action RewardedAdClicked;
        event Action InterstitialClicked;
        event Action BuyNoAdsClicked;
        event Action CloudSyncClicked;
        event Action ToggleLangClicked;
        void Render(in OrbitMergeHudState state);
    }

    /// <summary>
    /// Passive MVP presenter binding R3 ReadOnlyReactiveProperty&lt;OrbitMergeHudState&gt;
    /// strictly inside WindowScope so closing deterministically disposes all subscriptions.
    /// </summary>
    [HcgfWindow(Layer = UILayer.Main, Cache = true, Fullscreen = true, CloseOnBack = false, Address = "ui/orbit_merge_hud")]
    public sealed class OrbitMergeHudPresenter : ReactivePresenterBase<IOrbitMergeHudView, object>
    {
        private readonly OrbitMergeUseCase _useCase;

        public override UILayer Layer => UILayer.Main;
        public override bool CacheOnClose => true;
        public override bool Fullscreen => true;
        public override bool CloseOnBack => false;

        public OrbitMergeHudPresenter(OrbitMergeUseCase useCase)
        {
            _useCase = useCase ?? throw new ArgumentNullException(nameof(useCase));
        }

        protected override UniTask OnOpenAsync(object args, CancellationToken windowCt)
        {
            var bag = new CompositeDisposable();
            BindDisposable(bag);

            _useCase.HudState.Subscribe(state => View?.Render(in state)).AddTo(bag);

            if (View != null)
            {
                Action onMerge = () => _useCase.MergePair();
                Action onUndo = () => _useCase.UndoLastMerge();
                Action onConsent = () => _useCase.GrantPrivacyConsent(personalized: false);
                Action onRv = () => _useCase.WatchRewardedDoubleCoinsAsync(windowCt).Forget();
                Action onInter = () => _useCase.TryInterstitialAsync(windowCt).Forget();
                Action onBuy = () => _useCase.BuyNoAdsPackAsync(windowCt).Forget();
                Action onCloud = () => _useCase.SyncCloudAsync(windowCt).Forget();
                Action onLang = () => _useCase.ToggleLanguage();

                View.MergeClicked += onMerge;
                View.UndoClicked += onUndo;
                View.ConsentClicked += onConsent;
                View.RewardedAdClicked += onRv;
                View.InterstitialClicked += onInter;
                View.BuyNoAdsClicked += onBuy;
                View.CloudSyncClicked += onCloud;
                View.ToggleLangClicked += onLang;

                BindDisposable(new UnsubscribeAction(() =>
                {
                    if (View == null) return;
                    View.MergeClicked -= onMerge;
                    View.UndoClicked -= onUndo;
                    View.ConsentClicked -= onConsent;
                    View.RewardedAdClicked -= onRv;
                    View.InterstitialClicked -= onInter;
                    View.BuyNoAdsClicked -= onBuy;
                    View.CloudSyncClicked -= onCloud;
                    View.ToggleLangClicked -= onLang;
                }));
            }

            return UniTask.CompletedTask;
        }

        private sealed class UnsubscribeAction : IDisposable
        {
            private Action _act;
            public UnsubscribeAction(Action act) => _act = act;
            public void Dispose() { _act?.Invoke(); _act = null; }
        }
    }
}
