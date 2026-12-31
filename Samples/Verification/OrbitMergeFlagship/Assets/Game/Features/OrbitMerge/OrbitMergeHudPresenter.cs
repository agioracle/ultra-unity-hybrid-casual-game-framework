using Game.Features.Stages.Contracts;
using Game.Features.Duel.Contracts;
using Game.Core;
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;
using R3;

namespace Game.Features.OrbitMerge
{
    public interface IOrbitMergeHudView : IWindowView, IDuelView, IStageView
    {
        event Action<PreferenceAction> PreferenceClicked;
        event Action<BoardMode> ModeClicked;
        event Action<int> CellClicked;
        event Action SamplesClicked;
        event Action GuideClicked;
        event Action ProbeClicked;
        event Action MergeClicked;
        event Action UndoClicked;
        event Action RedoClicked;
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

        private readonly Action<CancellationToken> _openSamples;
        private readonly GuideTour _tour;
        private readonly IUIService _ui;
        private readonly IStagePresenter _stages;
        private readonly IDuelPresenter _duel;

        public OrbitMergeHudPresenter(OrbitMergeUseCase useCase, GuideTour tour, IDuelPresenter duel, IStagePresenter stages,
            Action<CancellationToken> openSamples, IUIService ui)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _tour = tour;
            _openSamples = openSamples ?? throw new ArgumentNullException(nameof(openSamples));
            _stages = stages ?? throw new ArgumentNullException(nameof(stages));
            _duel = duel ?? throw new ArgumentNullException(nameof(duel));
            _useCase = useCase ?? throw new ArgumentNullException(nameof(useCase));
        }

        protected override UniTask OnOpenAsync(object args, CancellationToken windowCt)
        {
            var bag = new CompositeDisposable();
            BindDisposable(bag);

            _useCase.HudState.Subscribe(state =>
            {
                var view = View;
                if (view == null) return;
                view.Render(in state);
                if (state.Mode == BoardMode.Duel) _duel.Render(view, state.Cells, state.Finished);
                if (state.StageNumber > 0)
                    _stages.Render(view, state.Mode, state.StageNumber, state.RoundStats, state.Cells, state.Finished, state.StageWon);
            }).AddTo(bag);

            if (View != null)
            {
                Action<int> onCell = i => _useCase.TapAsync(i, windowCt).Forget();
                void OnSamples()
                {
                    _useCase.PrepareSampleMenu();
                    _openSamples(windowCt);
                }
                Action onGuide = () => _tour.Start(windowCt);
                Action onProbe = () => _tour.Probe(windowCt);
                Action onMerge = _useCase.PrimaryAction;
                Action onUndo = _useCase.UndoAction;
                void OnConsent()
                {
                    if (_useCase.ConsentGranted) _useCase.DenyPrivacyConsent();
                    else _ui.OpenAsync<PrivacyChoicePresenter>(windowCt).Forget();
                }
                Action onRv = () => _useCase.WatchRewardedDoubleCoinsAsync(windowCt).Forget();
                Action onInter = () => _useCase.TryInterstitialAsync(windowCt).Forget();
                Action onBuy = () => _useCase.BuyNoAdsPackAsync(windowCt).Forget();
                Action onCloud = () => _useCase.SyncCloudAsync(windowCt).Forget();
                Action onLang = () => _useCase.ToggleLanguage();

                View.PreferenceClicked += _useCase.ChangePreference;
                View.ModeClicked += _useCase.SelectMode;
                View.CellClicked += onCell;
                View.SamplesClicked += OnSamples;
                View.GuideClicked += onGuide;
                View.ProbeClicked += onProbe;
                View.MergeClicked += onMerge;
                View.UndoClicked += onUndo;
                View.RedoClicked += _useCase.RedoAction;
                View.ConsentClicked += OnConsent;
                View.RewardedAdClicked += onRv;
                View.InterstitialClicked += onInter;
                View.BuyNoAdsClicked += onBuy;
                View.CloudSyncClicked += onCloud;
                View.ToggleLangClicked += onLang;

                BindDisposable(new UnsubscribeAction(() =>
                {
                    if (View == null) return;
                    View.PreferenceClicked -= _useCase.ChangePreference;
                    View.ModeClicked -= _useCase.SelectMode;
                    View.CellClicked -= onCell;
                    View.SamplesClicked -= OnSamples;
                    View.GuideClicked -= onGuide;
                    View.ProbeClicked -= onProbe;
                    View.MergeClicked -= onMerge;
                    View.UndoClicked -= onUndo;
                    View.RedoClicked -= _useCase.RedoAction;
                    View.ConsentClicked -= OnConsent;
                    _ui.Close<PrivacyChoicePresenter>();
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
