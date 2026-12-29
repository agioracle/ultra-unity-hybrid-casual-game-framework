using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Game.Features.Shared.SampleWidgets;

namespace Game.Features.OrbitMerge
{
    public sealed class PrivacyChoiceView : IWindowView
    {
        private readonly RectTransform _mask;
        public event Action Allow;
        public event Action Decline;

        public PrivacyChoiceView(RectTransform parent, TMP_FontAsset font)
        {
            _mask = Box(parent, "PrivacyMask", 0, 0, 0, 0, new Color(.02f, .04f, .08f, .9f));
            _mask.anchorMin = Vector2.zero;
            _mask.anchorMax = Vector2.one;
            var card = Box(_mask, "PrivacyCard", 0, 0, 900, 720, new Color(.09f, .17f, .28f));
            Label(card, "PrivacyText", font, 82, 820, 490).text =
                "<color=#69EBD3>Sample privacy settings</color>\n\n" +
                "Allow non-personalized ads and analytics in this sample?\n" +
                "You can play without them or withdraw consent later.";
            var tint = new Color(.08f, .36f, .40f);
            var no = Box(card, "PrivacyDecline", -207, -226, 376, 138, tint);
            var yes = Box(card, "PrivacyAllow", 207, -226, 376, 138, tint);
            Label(no, "DeclineText", font, 0, 350, 110).text = "Decline";
            Label(yes, "AllowText", font, 0, 350, 110).text = "Allow";
            no.gameObject.AddComponent<Button>().onClick.AddListener(() => Decline?.Invoke());
            yes.gameObject.AddComponent<Button>().onClick.AddListener(() => Allow?.Invoke());
            SetVisible(false);
        }

        public void SetVisible(bool visible) { if (_mask != null) _mask.gameObject.SetActive(visible); }
        public void DestroyView() { if (_mask != null) UnityEngine.Object.Destroy(_mask.gameObject); }
    }

    [HcgfWindow(Layer = UILayer.Popup, Cache = false, CloseOnBack = true)]
    public sealed class PrivacyChoicePresenter : WindowPresenterBase<PrivacyChoiceView, object>
    {
        private readonly IUIService _ui;
        private readonly OrbitMergeUseCase _game;

        public PrivacyChoicePresenter(IUIService ui, OrbitMergeUseCase game)
        {
            _ui = ui;
            _game = game;
        }

        protected override UniTask OnOpenAsync(object args, CancellationToken windowCt)
        {
            View.Allow += Allow;
            View.Decline += Decline;
            return UniTask.CompletedTask;
        }

        protected override void OnBeforeClose()
        {
            View.Allow -= Allow;
            View.Decline -= Decline;
        }

        private void Allow()
        {
            if (_ui.Close<PrivacyChoicePresenter>()) _game.GrantPrivacyConsent(false);
        }

        private void Decline()
        {
            if (_ui.Close<PrivacyChoicePresenter>()) _game.DenyPrivacyConsent();
        }
    }
}
