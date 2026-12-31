#if UNITY_5_3_OR_NEWER
using Cysharp.Threading.Tasks;
using Game.Features.TapForge;
using HCGF.Runtime.Assets;
using HCGF.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Bootstrap
{
    // An in-memory template keeps the empty-scene starter independent of prefab and TMP imports.
    internal static class PrototypeUI
    {
        public static void Install(Transform owner, UIService ui, LocalAssetService assets)
        {
            var root = new GameObject("UIRoot", typeof(Canvas), typeof(UIRoot));
            root.transform.SetParent(owner, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            ui.BindUnityHost(root.GetComponent<UIRoot>());
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.referenceResolution = new Vector2(1080, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule))
                    .transform.SetParent(owner, false);

            // Only UIService's clone should be visible. The template itself stays active under an inactive parent.
            var templates = new GameObject("Templates");
            templates.SetActive(false);
            templates.transform.SetParent(owner, false);
            var template = CreateTemplate(templates.transform);
            assets.RegisterLogicalAddress("ui/tapforge", _ => UniTask.FromResult(template));
        }

        private static GameObject CreateTemplate(Transform parent)
        {
            var panel = new GameObject("TapForge", typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            panel.AddComponent<Image>().color = new Color32(23, 31, 52, 255);
            var view = panel.AddComponent<TapForgeView>();
            panel.AddComponent<GraphicRaycaster>();

            Text Row(GameObject item, string label, int y)
            {
                item.name = label;
                item.transform.SetParent(rect, false);
                var row = item.GetComponent<RectTransform>();
                row.sizeDelta = new Vector2(920, 90);
                row.anchoredPosition = new Vector2(0, y);
                var text = item.GetComponentInChildren<Text>(true);
                text.alignment = TextAnchor.MiddleCenter;
                text.fontSize = 40;
                text.text = label;
                text.color = Color.white;
                return text;
            }

            Button ActionButton(string label, int y)
            {
                var button = DefaultControls.CreateButton(default);
                var text = Row(button, label, y);
                text.color = new Color32(23, 31, 52, 255);
                button.GetComponent<Image>().color = new Color32(255, 199, 95, 255);
                return button.GetComponent<Button>();
            }

            view.BindPrototype(Row(DefaultControls.CreateText(default), "Header", 240),
                Row(DefaultControls.CreateText(default), "Status", 120),
                ActionButton("Clear stage", 0), ActionButton("Daily bonus", -120), ActionButton("Upgrade forge", -240));
            return panel;
        }
    }
}
#endif
