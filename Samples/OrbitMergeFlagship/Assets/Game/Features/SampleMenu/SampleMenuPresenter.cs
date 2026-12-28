using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;

namespace Game.Features.SampleMenu
{
    [HcgfWindow(Layer = UILayer.Popup, Cache = true, CloseOnBack = true)]
    public sealed class SampleMenuPresenter : WindowPresenterBase<SampleMenuView, object>
    {
        private readonly IUIService _ui;
        private readonly Action<BoardMode> _navigate;
        private readonly Action _expedition;
        private int _page;

        public override bool CacheOnClose => true;

        public SampleMenuPresenter(IUIService ui, Action<BoardMode> navigate, Action expedition)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
            _expedition = expedition ?? throw new ArgumentNullException(nameof(expedition));
        }

        protected override UniTask OnOpenAsync(object args, CancellationToken windowCt)
        {
            View.Tab += ShowPage;
            View.Choose += Choose;
            View.Expedition += OpenExpedition;
            View.Close += Dismiss;
            ShowPage(_page);
            return UniTask.CompletedTask;
        }

        protected override void OnBeforeClose()
        {
            View.Tab -= ShowPage;
            View.Choose -= Choose;
            View.Expedition -= OpenExpedition;
            View.Close -= Dismiss;
        }

        private void ShowPage(int page)
        {
            _page = page;
            View.Render(page);
        }

        private void Dismiss() => _ui.Close<SampleMenuPresenter>();

        private void OpenExpedition()
        {
            if (_ui.Close<SampleMenuPresenter>()) _expedition();
        }

        private void Choose(int row)
        {
            var entries = SampleCatalog.Categories[_page].Entries;
            if ((uint)row >= (uint)entries.Length) return;
            if (_ui.Close<SampleMenuPresenter>()) _navigate(entries[row].Target);
        }
    }
}
