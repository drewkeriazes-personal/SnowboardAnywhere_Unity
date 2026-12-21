using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// U-79: the hardware test (the player's `-dualsenseTest` flag, or SnowboardAnywhere > DualSense hardware test in the
    /// Editor). Buttons for each motor, lightbar colours and every trigger effect the game uses, and a readout of what the
    /// controller sends (transport, gyro, accelerometer, touch, sticks, buttons, battery). Writes only to a DualSense.
    /// </summary>
    public sealed class DualSenseTestPanel : MonoBehaviour
    {
        void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 560, Screen.height - 20), GUI.skin.box);
            DualSenseTestGui.Draw();
            GUILayout.EndArea();
        }
    }

    /// <summary>the panel's GUILayout body, shared with the Editor window</summary>
    public static class DualSenseTestGui
    {
        static readonly string[] EffectNames = { "Off", "Feedback light (1, 2)", "Feedback full (1, 8)", "Feedback from the middle (5, 8)", "Weapon click (2, 4, 3)", "Weapon hard (4, 8, 8)" };
        static readonly byte[][] Effects =
        {
            DualSenseReports.TriggerOff(), DualSenseReports.TriggerFeedback(1, 2), DualSenseReports.TriggerFeedback(1, 8),
            DualSenseReports.TriggerFeedback(5, 8), DualSenseReports.TriggerWeapon(2, 4, 3), DualSenseReports.TriggerWeapon(4, 8, 8),
        };
        static readonly string[] Names = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "L2", "R2", "Create", "Options", "L3", "R3", "Up", "Down", "Left", "Right", "PS", "Touchpad" };
        static int left, right;
        static float rumbleUntil;
        static readonly DsInput input = new DsInput();

        public static void Draw()
        {
            var d = DualSenseService.Device;
            GUILayout.Label($"DualSense: {DualSenseService.Status}");
            if (d == null)
            {
                GUILayout.Label("Plug it in by USB, or pair it over Bluetooth (Settings > Bluetooth on Windows, "
                    + "System Settings > Bluetooth on a Mac), then wait a moment.");
                return;
            }
            GUILayout.Label($"{(d.Bluetooth ? "Bluetooth" : "USB")}, rumble {(d.VibrationV2 ? "v2 (firmware 2.21+)" : "compatible")}, {d.Reports} reports, {(d.Live ? "live" : "SILENT")}{(d.SendError != "" ? $", write error: {d.SendError}" : "")}");

            GUILayout.Label("Rumble (1 s)");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Strong (left)")) Rumble(d, 1, 0);
            if (GUILayout.Button("Weak (right)")) Rumble(d, 0, 1);
            if (GUILayout.Button("Both")) Rumble(d, 1, 1);
            if (GUILayout.Button("Stop")) Rumble(d, 0, 0);
            GUILayout.EndHorizontal();
            if (rumbleUntil > 0 && Time.realtimeSinceStartup > rumbleUntil) Rumble(d, 0, 0);

            GUILayout.Label("Lightbar");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Red")) d.SetLight(new byte[] { 255, 0, 0 });
            if (GUILayout.Button("Green")) d.SetLight(new byte[] { 0, 255, 0 });
            if (GUILayout.Button("Blue")) d.SetLight(new byte[] { 0, 0, 255 });
            if (GUILayout.Button("White")) d.SetLight(new byte[] { 255, 255, 255 });
            if (GUILayout.Button("Off")) d.SetLight(new byte[] { 0, 0, 0 });
            GUILayout.EndHorizontal();

            GUILayout.Label("L2 (the game: Feedback 1, 1..8 by how hard the edge digs)");
            left = GUILayout.SelectionGrid(left, EffectNames, 3);
            GUILayout.Label("R2 (the game: Weapon click 2, 4, 3)");
            right = GUILayout.SelectionGrid(right, EffectNames, 3);
            d.SetTriggers(Effects[left], Effects[right]);
            d.Flush();

            d.ReadInput(input);
            GUILayout.Label($"Gyro deg/s  x {input.gyro[0],7:F1}  y {input.gyro[1],7:F1}  z {input.gyro[2],7:F1}");
            GUILayout.Label($"Accel g     x {input.accel[0],6:F2}  y {input.accel[1],6:F2}  z {input.accel[2],6:F2}");
            GUILayout.Label($"Touch {(input.touchActive ? $"{input.touchX}, {input.touchY}" : "none")}   battery {input.battery}%");
            GUILayout.Label($"Sticks {input.axes[0]:F2} {input.axes[1]:F2}  {input.axes[2]:F2} {input.axes[3]:F2}   L2 {input.value[Pad.LT]:F2}  R2 {input.value[Pad.RT]:F2}");
            GUILayout.Label("Held: " + string.Join(" ", Enumerable.Range(0, Pad.COUNT).Where(i => input.pressed[i]).Select(i => Names[i])));
        }

        static void Rumble(DualSenseDevice d, double strong, double weak)
        {
            d.SetRumble(strong, weak);
            rumbleUntil = strong > 0 || weak > 0 ? Time.realtimeSinceStartup + 1 : 0;
        }
    }
}
