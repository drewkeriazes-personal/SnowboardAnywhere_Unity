using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): what the 2D map and the mountain view share: the keyboard and the pad as TS reads them (the pad
    /// dead zone 0.18, the TS Settings default; the triggers as R2 minus L2 past 0.1), the canvas marks in Painter2D, and the
    /// text on top as pooled labels placed so none overlap (TS draws text into the canvas; UI Toolkit can't, so each is a Label).
    /// </summary>
    static class MapDraw
    {
        public static bool Pressed(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        public static bool Held(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;
        public static bool Shift => Held(Key.LeftShift) || Held(Key.RightShift);
        public static Gamepad pad => Gamepad.current;
        public static bool PadPressed(Func<Gamepad, ButtonControl> b) => pad != null && b(pad).wasPressedThisFrame;
        public static float Dz(float v) => Mathf.Abs(v) > 0.18f ? v : 0;
        public static float Trig() { if (pad == null) return 0; float z = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue(); return Mathf.Abs(z) > 0.1f ? z : 0; }

        public static void Dot(Painter2D p, Vector2 at, float r, Color fill, Color? stroke = null, float width = 2)
        {
            p.BeginPath();
            p.Arc(at, r, Angle.Degrees(0), Angle.Degrees(360));
            p.ClosePath();
            p.fillColor = fill;
            p.Fill();
            if (stroke == null) return;
            p.strokeColor = stroke.Value; p.lineWidth = width;
            p.Stroke();
        }

        public static void Ring(Painter2D p, Vector2 at, float r, Color c, float width)
        {
            p.BeginPath();
            p.Arc(at, r, Angle.Degrees(0), Angle.Degrees(360));
            p.strokeColor = c; p.lineWidth = width;
            p.Stroke();
        }

        public static void Line(Painter2D p, Vector2 a, Vector2 b, Color c, float width)
        {
            p.BeginPath(); p.MoveTo(a); p.LineTo(b);
            p.strokeColor = c; p.lineWidth = width; p.lineCap = LineCap.Round;
            p.Stroke();
        }

        /// <summary>a trial start's flag on a pole, the pole's foot at `at` (TS: pole `h` px, flag `w` px)</summary>
        public static void Flag(Painter2D p, Vector2 at, float h, float w)
        {
            Line(p, at, at + new Vector2(0, -h), Color(0x111111), 1.5f);
            p.BeginPath();
            p.MoveTo(at + new Vector2(0, -h)); p.LineTo(at + new Vector2(w, -h + 3.5f * w / 10)); p.LineTo(at + new Vector2(0, -h + 7 * w / 10)); p.ClosePath();
            p.fillColor = Color(0xfacc15);
            p.Fill();
        }

        public static Color Color(int rgb, float a = 1) => MapRaster.Hex(rgb, a);
    }

    /// <summary>the text over a map, a pool of absolute labels reused frame to frame, placed so none overlap</summary>
    sealed class LabelLayer
    {
        public readonly VisualElement el = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly List<Label> pool = new List<Label>();
        readonly List<Rect> placed = new List<Rect>();
        int used;

        public LabelLayer()
        {
            el.style.position = Position.Absolute;
            el.style.left = 0; el.style.top = 0; el.style.right = 0; el.style.bottom = 0;
        }

        public void Begin() { used = 0; placed.Clear(); }

        /// <summary>the width of a line of text, estimated (Barlow averages a little over half its size)</summary>
        public static float Width(string text, float size) => text.Length * size * 0.52f;

        public bool Free(Rect r)
        {
            foreach (var q in placed) if (r.Overlaps(q)) return false;
            return true;
        }

        /// <summary>a label in box `r` (its text from the left edge); `outline` the TS stroke under the fill</summary>
        public void Put(string text, Rect r, float size, Color color, bool bold, Color outline)
        {
            placed.Add(r);
            if (used == pool.Count)
            {
                var n = new Label { pickingMode = PickingMode.Ignore };
                n.AddToClassList("map-label");
                n.style.position = Position.Absolute;
                el.Add(n);
                pool.Add(n);
            }
            var l = pool[used++];
            l.text = text;
            l.style.display = DisplayStyle.Flex;
            l.style.left = r.x; l.style.top = r.y; l.style.height = r.height;
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.unityTextOutlineColor = outline;
        }

        public void End() { for (int i = used; i < pool.Count; i++) pool[i].style.display = DisplayStyle.None; }

        public int count => used;
    }
}
