using UnityEditor;
using UnityEngine.UIElements;

namespace Game.YooTrail
{
    internal sealed class TrailServerWindow : EditorWindow
    {
        public void CreateGUI()
        {
            var port = new IntegerField("127.0.0.1 port");
            var connect = new Button(() =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                YooTrail.UseServer(port.value);
                Close();
            }) { text = "Use server for Trail" };
            connect.SetEnabled(false);
            port.RegisterValueChangedCallback(e => connect.SetEnabled(e.newValue > 0 && e.newValue <= ushort.MaxValue));
            rootVisualElement.Add(new Label("Enter the port printed by trail-assets. Stop Play before switching."));
            rootVisualElement.Add(port);
            rootVisualElement.Add(connect);
        }
    }
}

