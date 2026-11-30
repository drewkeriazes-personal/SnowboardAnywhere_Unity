using UnityEditor;

namespace SnowboardAnywhere.Game.DualSense.EditorTools
{
    /// <summary>U-79: the DualSense hardware test in edit mode (the same panel as the player's -dualsenseTest). Opens the controller only while the window is open.</summary>
    public sealed class DualSenseTestWindow : EditorWindow
    {
        [MenuItem("SnowboardAnywhere/DualSense hardware test")]
        static void Open() => GetWindow<DualSenseTestWindow>("DualSense test");

        void OnEnable() { EditorApplication.update += Tick; AssemblyReloadEvents.beforeAssemblyReload += Close; }
        void OnDisable()
        {
            EditorApplication.update -= Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= Close;
            if (!EditorApplication.isPlaying) DualSenseService.Shutdown();
        }
        void Tick() { if (!EditorApplication.isPlaying) DualSenseService.Poll(); Repaint(); }
        void OnGUI() => DualSenseTestGui.Draw();
    }
}
