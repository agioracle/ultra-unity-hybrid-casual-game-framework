using System;
using HCGF.Contracts.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Game.Features.Shared.SampleWidgets;

namespace Game.Features.SampleMenu
{
    public sealed class SampleMenuView : IWindowView
    {
        private readonly RectTransform _mask;
        // Seven rows fit between the tabs and footer on the reference canvas.
        private const int TabCapacity = 5;
        private const int RowCapacity = 7;
        private readonly TMP_Text _hint;
        private readonly Image[] _tabs = new Image[SampleCatalog.Categories.Length];
        private readonly RectTransform[] _rows = new RectTransform[RowCapacity];
        private readonly TMP_Text[] _titles = new TMP_Text[RowCapacity], _sources = new TMP_Text[RowCapacity];
        private static readonly Color Selected = new Color(.025f, .44f, .39f);
        private static readonly Color Idle = new Color(.13f, .23f, .35f);

        public event Action<int> Tab;
        public event Action<int> Choose;
        public event Action Close, Expedition;

        public static void ValidateCapacity(int categoryCount, string categoryName, int entryCount)
        {
            if (categoryCount > TabCapacity)
                throw new InvalidOperationException($"SampleCatalog: {categoryCount} categories (limit {TabCapacity}). Update the tab layout.");
            if (entryCount > RowCapacity)
                throw new InvalidOperationException($"SampleCatalog: {categoryName} has {entryCount} entries (limit {RowCapacity}). Update the row layout.");
        }

        public SampleMenuView(RectTransform parent)
        {
            // Fail before allocating any Unity objects, so a rejected menu leaves no input mask.
            foreach (var category in SampleCatalog.Categories)
                ValidateCapacity(SampleCatalog.Categories.Length, category.Name, category.Entries.Length);

            var font = TMP_Settings.defaultFontAsset;
            _mask = Box(parent, "SamplesMask", 0, 0, 0, 0, new Color(.015f, .035f, .07f, .96f));
            _mask.anchorMin = Vector2.zero;
            _mask.anchorMax = Vector2.one;
            var card = Box(_mask, "SamplesCard", 0, 0, 1010, 1600, new Color(.055f, .115f, .20f));

            TMP_Text Text(RectTransform box, string name, int y, int width, int height, int size, string value)
            {
                var label = Label(box, name, font, y, width, height);
                label.fontSize = size;
                label.text = value;
                return label;
            }

            Text(card, "SamplesHeading", 723, 950, 88, 55, "Sample Library");
            _hint = Text(card, "SamplesHint", 649, 950, 64, 33, "");
            for (var i = 0; i < _tabs.Length; i++)
            {
                var page = i;
                var tab = Box(card, "SamplesTab" + i, (i - TabCapacity / 2) * 194, 550, 183, 104, Idle);
                _tabs[i] = tab.GetComponent<Image>();
                Text(tab, "TabLabel", 0, 181, 96, 35, SampleCatalog.Categories[i].Name);
                tab.gameObject.AddComponent<Button>().onClick.AddListener(() => Tab?.Invoke(page));
            }
            for (var i = 0; i < _rows.Length; i++)
            {
                var index = i;
                var row = _rows[i] = Box(card, "SamplesItem" + i, 0, 403 - i * 158, 960, 143, Idle);
                _titles[i] = Text(row, "SamplesTitle" + i, 28, 892, 76, 41, "");
                _sources[i] = Text(row, "SamplesSource" + i, -31, 892, 60, 34, "");
                _titles[i].alignment = _sources[i].alignment = TextAlignmentOptions.Left;
                _sources[i].color = new Color(.49f, .90f, .86f);
                row.gameObject.AddComponent<Button>().onClick.AddListener(() => Choose?.Invoke(index));
            }
            var play = Box(card, "PlayExpedition", -175, -705, 610, 112, Selected);
            Text(play, "PlayLabel", 0, 595, 96, 42, "Play Forge Expedition");
            play.gameObject.AddComponent<Button>().onClick.AddListener(() => Expedition?.Invoke());
            var close = Box(card, "SamplesClose", 315, -705, 330, 112, Idle);
            Text(close, "CloseLabel", 0, 310, 96, 41, "Back");
            close.gameObject.AddComponent<Button>().onClick.AddListener(() => Close?.Invoke());
            SetVisible(false);
        }

        internal void Render(int page)
        {
            var category = SampleCatalog.Categories[page];
            _hint.text = category.Hint;
            var entries = category.Entries;
            for (var i = 0; i < _tabs.Length; i++) _tabs[i].color = i == page ? Selected : Idle;
            for (var i = 0; i < _rows.Length; i++)
            {
                _rows[i].gameObject.SetActive(i < entries.Length);
                if (i >= entries.Length) continue;
                _titles[i].text = entries[i].Title;
                _sources[i].text = entries[i].Source;
            }
        }

        public void SetVisible(bool visible) { if (_mask != null) _mask.gameObject.SetActive(visible); }
        public void DestroyView() { if (_mask != null) UnityEngine.Object.Destroy(_mask.gameObject); }
    }
}
