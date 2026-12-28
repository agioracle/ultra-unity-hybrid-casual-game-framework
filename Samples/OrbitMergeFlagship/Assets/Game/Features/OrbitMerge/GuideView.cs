using static Game.Features.Shared.SampleWidgets;
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.OrbitMerge
{
    // One cached, runtime-built view. No prefab or Resources lookup is required.
    public sealed class GuideView : IWindowView
    {
        private readonly RectTransform _mask;
        private readonly TMP_Text _body;
        public event Action Next;
        public event Action Skip;

        public GuideView(RectTransform parent, TMP_FontAsset font)
        {
            _mask = Box(parent, "GuideMask", 0, 0, 0, 0, new Color(.02f, .04f, .08f, .86f));
            _mask.anchorMin = Vector2.zero;
            _mask.anchorMax = Vector2.one;
            var panel = Box(_mask, "GuideCard", 0, 0, 910, 650, new Color(.09f, .17f, .28f));
            _body = Label(panel, "GuideText", font, 80, 810, 410);
            var skip = Box(panel, "GuideSkip", -204, -205, 370, 132, new Color(.22f, .31f, .44f));
            var next = Box(panel, "GuideNext", 204, -205, 370, 132, new Color(.03f, .43f, .41f));
            Label(skip, "SkipText", font, 0, 350, 110).text = "Skip tour";
            Label(next, "NextText", font, 0, 350, 110).text = "Got it";
            skip.gameObject.AddComponent<Button>().onClick.AddListener(() => Skip?.Invoke());
            next.gameObject.AddComponent<Button>().onClick.AddListener(() => Next?.Invoke());
            SetVisible(false);
        }

        public void Render(string body) => _body.text = body;
        public void SetVisible(bool visible) { if (_mask != null) _mask.gameObject.SetActive(visible); }
        public void DestroyView() { if (_mask != null) UnityEngine.Object.Destroy(_mask.gameObject); }
    }

    public readonly struct GuidePage
    {
        public readonly string Text;
        public readonly bool Pending;
        public GuidePage(string text, bool pending = false) { Text = text; Pending = pending; }
    }

    [HcgfWindow(Layer = UILayer.Popup, Cache = true, CloseOnBack = true)]
    public sealed class GuidePresenter : WindowPresenterBase<GuideView, GuidePage>
    {
        private readonly IUIService _ui;
        public override bool CacheOnClose => true;
        public bool Skipped { get; private set; }

        public GuidePresenter(IUIService ui) => _ui = ui;

        protected override UniTask OnOpenAsync(GuidePage page, CancellationToken windowCt)
        {
            Skipped = false;
            View.Render(page.Text);
            View.Next += Dismiss;
            View.Skip += Skip;
            // Deliberately model an operation that returns late, without throwing on cancellation.
            return page.Pending ? UniTask.WaitUntil(() => windowCt.IsCancellationRequested) : UniTask.CompletedTask;
        }

        protected override void OnBeforeClose()
        {
            View.Next -= Dismiss;
            View.Skip -= Skip;
        }

        private void Dismiss() => _ui.HandleBackPressed();
        private void Skip()
        {
            Skipped = true;
            _ui.Close<GuidePresenter>();
        }
    }

    public sealed class GuideTour
    {
        private readonly IPopupQueue _queue;
        private readonly IUIService _ui;
        public GuideTour(IPopupQueue queue, IUIService ui) { _queue = queue; _ui = ui; }

        public void Probe(CancellationToken hudToken)
        {
            bool rejected = false, canceled = false;
            bool Alive() => !hudToken.IsCancellationRequested;
            _queue.Enqueue(50, Alive, async token =>
            {
                using var scope = CancellationTokenSource.CreateLinkedTokenSource(token, hudToken);
                var page = new GuidePage("<color=#69EBD3>Opening...</color>\n\nGot it sends Back. Skip tour sends Close. Either should cancel this pending open.", true);
                var opening = _ui.OpenAsync<GuidePresenter, GuidePage>(page, scope.Token);
                try
                {
                    await _ui.OpenAsync<GuidePresenter, GuidePage>(new GuidePage("Unexpected duplicate"), scope.Token);
                }
                catch (InvalidOperationException) { rejected = true; }
                try { await opening; }
                catch (OperationCanceledException) when (!scope.IsCancellationRequested) { canceled = true; }
            });
            _queue.Enqueue(10, Alive, async token =>
            {
                using var scope = CancellationTokenSource.CreateLinkedTokenSource(token, hudToken);
                var status = rejected && canceled ? "Duplicate blocked. Open canceled." : "Unexpected open result.";
                var page = new GuidePage("<color=#69EBD3>Queue resumed</color>\n\n" + status + " Close this page to return to Debug Lab.");
                var popup = await _ui.OpenAsync<GuidePresenter, GuidePage>(page, scope.Token);
                try { await UniTask.WaitUntil(() => !popup.IsOpen, cancellationToken: scope.Token); }
                finally { if (popup.IsOpen) _ui.Close<GuidePresenter>(); }
            });
        }

        public void Start(CancellationToken hudToken)
        {
            bool skipped = false;
            bool CanShow() => !skipped && !hudToken.IsCancellationRequested;

            async UniTask Show(string text, CancellationToken token)
            {
                using var scope = CancellationTokenSource.CreateLinkedTokenSource(token, hudToken);
                var popup = await _ui.OpenAsync<GuidePresenter, GuidePage>(new GuidePage(text), scope.Token);
                try
                {
                    await UniTask.WaitUntil(() => !popup.IsOpen, cancellationToken: scope.Token);
                    skipped = popup.Skipped;
                }
                finally
                {
                    if (popup.IsOpen) _ui.Close<GuidePresenter>();
                }
            }

            _queue.Pause();
            try
            {
                _queue.Enqueue(10, CanShow, ct => Show("<color=#69EBD3>02   /   Config Lab</color>\n\nTry an experiment, then launch Meteor to see how often rocks fall.", ct));
                _queue.Enqueue(10, CanShow, ct => Show("<color=#69EBD3>03   /   Sound Lab</color>\n\nWarm the audio clips, play a loop, then release the assets with Drop.", ct));
                _queue.Enqueue(50, CanShow, ct => Show("<color=#69EBD3>01   /   Live Ops</color>\n\nWin twice, then tap Quest to claim your local reward. Try again to check duplicate protection.", ct));
            }
            finally { _queue.Resume(); }
        }
    }
}
