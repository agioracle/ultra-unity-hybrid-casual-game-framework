using System;
using HCGF.Contracts.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Game.Features.Shared.SampleWidgets;

namespace Game.Features.Expedition
{
    public sealed class ExpeditionView : IWindowView
    {
        private readonly RectTransform _mask;
        private readonly TMP_Text _stats, _combat, _notice, _daily;
        private readonly Button[] _buttons = new Button[9];
        internal event Action<int> Press;

        public ExpeditionView(RectTransform parent)
        {
            _mask = Box(parent, "ForgeMask", 0, 0, 0, 0, new Color(.025f, .05f, .1f, .98f));
            _mask.anchorMin = Vector2.zero;
            _mask.anchorMax = Vector2.one;
            var card = Box(_mask, "Expedition", 0, 0, 1010, 1600, new Color(.055f, .115f, .2f));
            TMP_Text Text(RectTransform box, int y, int w, int h, int size, string value)
            {
                var text = Label(box, "Caption", TMP_Settings.defaultFontAsset, y, w, h);
                text.fontSize = size;
                text.text = value;
                return text;
            }
            Text(card, 724, 940, 95, 60, "Forge Expedition");
            Text(card, 645, 940, 62, 33, "Assets/Game/Features/Expedition");
            _stats = Text(card, 526, 955, 151, 42, "");
            var arena = Box(card, "Arena", 0, 329, 945, 205, new Color(.09f, .19f, .29f));
            _combat = Text(arena, 0, 915, 194, 42, "");
            _notice = Text(card, 156, 955, 110, 39, "");
            _notice.color = new Color(1, .78f, .35f);
            _daily = Text(card, -334, 950, 95, 38, "");
            string[] titles = { "Charge +2", "Cut 4 / -1", "Shield +5", "Fire 10 / -3",
                "Fight  /  1 stamina", "Armor  /  20 coins", "Daily chest", "Video  /  +200", "Back to samples" };
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                int x = i < 4 ? (i * 2 - 3) * 120 : i == 8 ? 0 : i % 2 == 0 ? -240 : 240;
                int y = i < 4 ? 26 : i < 6 ? -163 : i < 8 ? -470 : -673;
                int w = i < 4 ? 227 : i == 8 ? 945 : 465;
                var box = Box(card, "Expedition" + i, x, y, w, 140,
                    i == 4 || i == 6 ? new Color(.03f,.47f,.4f) : new Color(.17f,.31f,.47f));
                Text(box, 0, w - 8, 118, i < 4 ? 36 : 41, titles[i]);
                var button = _buttons[i] = box.gameObject.AddComponent<Button>();
                button.targetGraphic = box.GetComponent<Image>();
                button.onClick.AddListener(() => Press?.Invoke(index));
            }
            SetVisible(false);
        }

        internal void Render(string stats, string combat, string daily, string notice,
            bool active, bool canBuy, bool canClaim, bool busy)
        {
            _stats.text = stats;
            _combat.text = combat;
            _daily.text = daily;
            _notice.text = notice;
            for (int i = 0; i < 4; i++) _buttons[i].interactable = active && !busy;
            _buttons[4].interactable = !active && !busy;
            _buttons[5].interactable = canBuy && !busy;
            _buttons[6].interactable = canClaim && !busy;
            _buttons[7].interactable = !busy;
        }

        public void SetVisible(bool visible) { if (_mask != null) _mask.gameObject.SetActive(visible); }
        public void DestroyView() { if (_mask != null) UnityEngine.Object.Destroy(_mask.gameObject); }
    }
}
