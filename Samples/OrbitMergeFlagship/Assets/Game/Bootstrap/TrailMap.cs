using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Assets;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Bootstrap
{
    // Shared by additive Trail and standalone Slide. Only immutable board data crosses into Game.Core.
    public sealed class TrailMap : MonoBehaviour
    {
        public int StartCell;
        public int ExitCell;
        public int[] Walls;
        internal const string Home = "Assets/Game/Scenes/OrbitMergeFlagship.unity";
        private bool _returning;

        internal void OpenSlide(ISceneService home)
        {
            if (!EventSystem.current)
                new GameObject("SlideInput", typeof(EventSystem), typeof(StandaloneInputModule));
            var screen = new GameObject("SlideCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            screen.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = screen.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            new SlideView((RectTransform)screen.transform, new SlideRound(), () => ReturnAsync(home).Forget());
        }

        private async UniTask ReturnAsync(ISceneService home)
        {
            if (_returning) return;
            _returning = true;
            try { await home.LoadSceneAsync(Home, SceneLoadMode.Single); }
            finally { _returning = false; }
        }
    }
}
