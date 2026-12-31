using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.Shared
{
    internal static class SampleWidgets
    {
        internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color tint)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            rect.GetComponent<Image>().color = tint;
            return rect;
        }

        internal static TMP_Text Label(Transform parent, string name, TMP_FontAsset font, float y, float w, float h)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            text.transform.SetParent(parent, false);
            text.rectTransform.anchoredPosition = new Vector2(0, y);
            text.rectTransform.sizeDelta = new Vector2(w, h);
            text.font = font;
            text.fontSize = 45;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }
    }
}
