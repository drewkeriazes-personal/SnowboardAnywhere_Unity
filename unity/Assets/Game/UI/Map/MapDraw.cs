using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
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
            Line(p, at, at + new Vector2(0, -h), MapRaster.Hex(0x111111), 1.5f);
            p.BeginPath();
            p.MoveTo(at + new Vector2(0, -h)); p.LineTo(at + new Vector2(w, -h + 3.5f * w / 10)); p.LineTo(at + new Vector2(0, -h + 7 * w / 10)); p.ClosePath();
            p.fillColor = MapRaster.Hex(0xfacc15);
            p.Fill();
        }

    }

    /// <summary>the text over a map, a pool of absolute labels reused frame to frame, placed so none overlap</summary>
    sealed class LabelLayer
    {
        /// <summary>a landmark name's size and its gap from the point, base px (TS draws it into the base image)</summary>
        const double LandmarkFont = 11, LandmarkGap = 8;
        static readonly Color LandmarkInk = MapRaster.Hex(0x3a2b20);

        public readonly VisualElement el = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly List<Label> pool = new List<Label>();
        readonly LabelBoxes placed = new LabelBoxes();
        int used;

        public LabelLayer()
        {
            el.style.position = Position.Absolute;
            el.style.left = 0; el.style.top = 0; el.style.right = 0; el.style.bottom = 0;
        }

        public void Begin() { used = 0; placed.Clear(); }

        public static float Width(string text, float size) => LabelBoxes.Width(text, size);

        public bool Free(Rect r) => placed.Free(Box(r));

        static LabelBox Box(Rect r) => new LabelBox(r.x, r.y, r.width, r.height);

        /// <summary>a label in box `r` (its text from the left edge); `outline` the TS stroke under the fill</summary>
        public void Put(string text, Rect r, float size, Color color, bool bold, Color outline)
        {
            placed.Add(Box(r));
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

        /// <summary>
        /// TS ResortMap.drawLabels: lift names, and with <paramref name="runs"/> run names, placed so none overlap, each trying
        /// right, left, above and below its point. Long lifts go first, or with <paramref name="near"/> (the minimap) the
        /// nearest; at most <paramref name="max"/>, each point and box <paramref name="inside"/> the view.
        /// </summary>
        public void PlaceNames(Features f, Func<double, double, Vector2> toScreen, int max, float size, bool runs,
            Func<float, float, bool> inside, double[] near = null)
        {
            var cands = new List<(string name, double x, double y, double prio, bool lift)>();
            foreach (var l in f.Lifts)
            {
                if (string.IsNullOrEmpty(l.Name) || l.Stations == null || l.Stations.Length < 2 || l.Type == "magic_carpet") continue;
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                double mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2;
                double prio = near != null ? -Math.Sqrt((mx - near[0]) * (mx - near[0]) + (my - near[1]) * (my - near[1]))
                    : Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
                cands.Add((l.Name, mx, my, prio, true));
            }
            if (runs)
            {
                var seen = new HashSet<string>();
                foreach (var r in f.Runs)
                {
                    if (string.IsNullOrEmpty(r.Name) || r.Points == null || r.Points.Length < 2 || !seen.Add(r.Name)) continue;
                    var m = r.Points[r.Points.Length / 2];
                    cands.Add((r.Name, m[0], m[1], r.Points.Length * 0.01, false));
                }
            }
            cands = cands.OrderByDescending(c => c.prio).ToList(); // stable, as JS sort: equal-priority labels keep pack order
            float h = size + 2, pad = 2;
            foreach (var c in cands)
            {
                if (count >= max) break;
                var p = toScreen(c.x, c.y);
                if (!inside(p.x, p.y)) continue;
                float w = Width(c.name, size) + pad * 2;
                foreach (var (ax, ay, align) in new[] { (p.x + 6, p.y, 0), (p.x - 6, p.y, 1), (p.x, p.y - h, 2), (p.x, p.y + h, 2) })
                {
                    float x0 = align == 0 ? ax : align == 1 ? ax - w : ax - w / 2;
                    var box = new Rect(x0, ay - h / 2, w, h);
                    if (!Free(box) || !inside(box.xMin, box.yMin) || !inside(box.xMax, box.yMax)) continue;
                    Put(c.name, box, size, MapRaster.Hex(c.lift ? 0x5a0a14 : 0x1f2937), false, new Color(1, 1, 1, 0.85f));
                    break;
                }
            }
        }

        /// <summary>
        /// The landmarks' names beside their diamonds, as TS ResortMap draws them into the base image: 11 base px, 8 base px
        /// right of the point, so <paramref name="scale"/> (panel px per base px) sizes them with the image. Not checked for
        /// overlap, as in TS; a point not <paramref name="inside"/> the view gets no label.
        /// </summary>
        public void PlaceLandmarks(IReadOnlyList<Landmark> list, Func<double, double, Vector2> toScreen, double scale,
            Func<float, float, bool> inside)
        {
            Begin();
            float size = (float)(LandmarkFont * scale), h = size + 2, gap = (float)(LandmarkGap * scale);
            foreach (var l in list)
            {
                var p = toScreen(l.x, l.y);
                if (!inside(p.x, p.y)) continue;
                // the label's own 2 px padding puts the text where TS's starts
                Put(l.name, new Rect(p.x + gap - 2, p.y - h / 2, Width(l.name, size) + 4, h), size, LandmarkInk, false,
                    new Color(1, 1, 1, 0.85f));
            }
            End();
        }
    }
}
