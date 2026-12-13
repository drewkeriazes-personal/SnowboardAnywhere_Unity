using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// `-debug pad`: what every connected controller reports, bottom left over the menus and the ride (TS ui/PadNav.ts
    /// debug, `?debug=pad`). Each Input System pad's name, layout, held buttons and axes; the native DualSense link, its
    /// gyro and touch; the rumble sent and where it went; and the pad the game reads.
    /// </summary>
    public sealed class PadDebugOverlay : MonoBehaviour
    {
        GUIStyle _style;
        readonly DsInput _input = new DsInput();

        void OnGUI()
        {
            _style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 11, richText = false, wordWrap = false };
            var text = Text(_input);
            var size = _style.CalcSize(new GUIContent(text));
            GUI.Box(new Rect(8, Screen.height - size.y - 8, Mathf.Min(size.x, Screen.width - 16), size.y), text, _style);
        }

        /// <summary>the overlay's lines now (<paramref name="scratch"/> takes the DualSense's report)</summary>
        public static string Text(DsInput scratch)
        {
            var b = new StringBuilder();
            foreach (var p in Gamepad.all)
            {
                var held = p.allControls.OfType<UnityEngine.InputSystem.Controls.ButtonControl>()
                    .Where(c => c.isPressed || c.ReadValue() > 0.05f)
                    .Select(c => c.ReadValue() < 1 ? $"{c.name}={c.ReadValue():F2}" : c.name);
                var sticks = new[] { p.leftStick.ReadValue(), p.rightStick.ReadValue() };
                b.AppendLine($"[{p.deviceId}] {p.displayName} ({p.layout})");
                b.AppendLine($"    pressed: {Or(string.Join(" ", held))}");
                b.AppendLine($"    axes: {string.Join(" ", sticks.Select(v => $"{v.x:F2} {-v.y:F2}"))}");
            }
            if (Gamepad.all.Count == 0) b.AppendLine("no gamepad seen yet (press a button)");
            var d = DualSenseService.Device;
            if (d == null) b.AppendLine($"Native HID: not connected ({DualSenseService.Status})");
            else
            {
                d.ReadInput(scratch);
                string err = d.SendError != "" ? $", write error: {d.SendError}" : "";
                string link = d.Bluetooth ? "Bluetooth" : "USB", state = d.Live ? "live" : "silent";
                b.AppendLine($"Native HID: {link}, {state}, {d.Reports} reports, battery {scratch.battery}%{err}");
                string touch = scratch.touchActive ? $"{scratch.touchX}, {scratch.touchY}" : "none";
                b.AppendLine($"    gyro {string.Join(" ", scratch.gyro.Select(v => v.ToString("F0").PadLeft(5)))} deg/s · touch {touch}");
            }
            var fx = DualSenseService.Feedback;
            b.AppendLine($"rumble: {fx.RumbleStatus} · now strong {fx.StrongNow:F2} weak {fx.WeakNow:F2}");
            var cur = Gamepad.current;
            b.Append(cur == null ? "reading: none" : $"reading: {cur.displayName} ({cur.layout})");
            return b.ToString();
        }

        static string Or(string s) => s.Length > 0 ? s : "-";
    }
}
