using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): the full resort map (TS ui/ResortMap.ts, M): the base image (<see cref="MapRaster"/>) fitted to the
    /// screen, zoomed about the cursor (scroll, + / -, 0.5x to 8x), dragged to pan, Home or 0 to reset; a click (no drag, under
    /// 0.4 s) drops in there. With a pad (FEAT-137) a crosshair sits in the middle: the left stick pans under it, R2 / L2
    /// zoom, Cross drops in. Over it: the lift names (and the run names from 2x), the time trial start flags, the drop-in
    /// start (green), you (red), the point under the cursor and the info line. The minimap is not ported here (U-73's HUD).
    /// </summary>
    public sealed class ResortMap
    {
        public readonly VisualElement el;
        public readonly MapRaster raster;
        public readonly Button to3d;
        public bool fullOpen { get; private set; }
        public bool in3d { get; private set; }
        /// <summary>zoom over fit-to-screen, and the pack point at the screen centre</summary>
        public double zoom = 1;
        public double cx, cy;
        /// <summary>a click (or Cross) on the map: pack x, y; null while drop-ins are off (Outrun)</summary>
        public Action<double, double> onPick;
        public Action onToggle3d;
        /// <summary>the rider (red) and the drop-in start (green), pack metres</summary>
        public double riderX, riderY;
        public double[] spawnPos;
        public readonly List<(double x, double y, string name)> courseStarts = new List<(double, double, string)>();
        public bool metric;
        /// <summary>the pack point under the cursor (or the crosshair), or null</summary>
        public double[] hover;
        public string padHelp;

        readonly PackReader pack;
        readonly Func<double, double, double> ground;
        readonly Func<HeightSet, bool> tilesIn;
        readonly VisualElement image, marks;
        readonly LabelLayer labels = new LabelLayer();
        readonly Label info;
        bool opened;
        (Vector2 at, float t, double cx, double cy)? down;
        bool dragged;

        /// <param name="ground">pack height at x, y (the info line)</param>
        /// <param name="tilesIn">asks for every tile of a set over the resort; true once they are in (the hillshade waits for it)</param>
        public ResortMap(PackReader pack, Func<double, double, double> ground, Func<HeightSet, bool> tilesIn)
        {
            this.pack = pack; this.ground = ground; this.tilesIn = tilesIn;
            raster = new MapRaster(pack);
            el = new VisualElement { name = "map-full", focusable = true };
            el.AddToClassList("map-full");
            image = new VisualElement { pickingMode = PickingMode.Ignore };
            image.AddToClassList("map-image");
            image.style.backgroundImage = raster.texture;
            marks = new VisualElement { pickingMode = PickingMode.Ignore };
            marks.AddToClassList("map-fill");
            marks.generateVisualContent += Paint;
            info = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            info.AddToClassList("map-info");
            to3d = new Button(() => onToggle3d?.Invoke()) { text = "3D VIEW", name = "to3d" };
            to3d.AddToClassList("map-view-toggle");
            el.Add(image); el.Add(labels.el); el.Add(marks); el.Add(info); el.Add(to3d);
            el.style.display = DisplayStyle.None;

            el.RegisterCallback<WheelEvent>(e =>
            {
                ZoomAt(e.localMousePosition, Math.Exp(-Math.Sign(e.delta.y) * 0.15)); // one notch as TS's 100 px of wheel
                hover = ToPack(e.localMousePosition); Draw();
                e.StopPropagation();
            });
            el.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != el || e.button != 0) return;
                down = (e.localPosition, Time.realtimeSinceStartup, cx, cy); dragged = false;
                el.CapturePointer(e.pointerId);
            });
            el.RegisterCallback<PointerMoveEvent>(e =>
            {
                Vector2 at = e.localPosition;
                if (down != null && (dragged || (at - down.Value.at).magnitude > 4))
                {
                    var d = down.Value;
                    dragged = true;
                    double s = View().s;
                    cx = d.cx - (at.x - d.at.x) / s * raster.scale; cy = d.cy + (at.y - d.at.y) / s * raster.scale;
                }
                padHelp = null;
                hover = ToPack(at); Draw();
            });
            el.RegisterCallback<PointerUpEvent>(e =>
            {
                if (down == null) return;
                if (!dragged && Time.realtimeSinceStartup - down.Value.t < 0.4f) { var p = ToPack(e.localPosition); if (p != null) onPick?.Invoke(p[0], p[1]); }
                down = null; dragged = false;
                el.ReleasePointer(e.pointerId);
            });
            el.RegisterCallback<PointerLeaveEvent>(e => { if (down == null) { hover = null; Draw(); } });
            el.RegisterCallback<GeometryChangedEvent>(e => { if (fullOpen) Draw(); });
        }

        Vector2 Size => new Vector2(el.layout.width > 0 ? el.layout.width : Screen.width, el.layout.height > 0 ? el.layout.height : Screen.height);

        public (double x, double y) ToPixel(double x, double y) => raster.ToPixel(x, y);

        /// <summary>screen = o + basePx * s</summary>
        (double ox, double oy, double s) View()
        {
            var S = Size;
            double fit = Math.Min(S.x / raster.width, S.y / raster.height) * 0.96, s = fit * zoom;
            var (bx, by) = ToPixel(cx, cy);
            return (S.x / 2 - bx * s, S.y / 2 - by * s, s);
        }

        /// <summary>the screen point of a pack point (panel px)</summary>
        public Vector2 ToScreen(double x, double y)
        {
            var (ox, oy, s) = View();
            var (bx, by) = ToPixel(x, y);
            return new Vector2((float)(ox + bx * s), (float)(oy + by * s));
        }

        /// <summary>zoom by `factor` keeping the pack point under screen point `at` fixed</summary>
        public void ZoomAt(Vector2 at, double factor)
        {
            var (ox, oy, s0) = View();
            double bx = (at.x - ox) / s0, by = (at.y - oy) / s0;
            double fit = s0 / zoom;
            zoom = Math.Min(8, Math.Max(0.5, zoom * factor));
            double s = fit * zoom;
            var S = Size;
            double cbx = (S.x / 2 - (at.x - bx * s)) / s, cby = (S.y / 2 - (at.y - by * s)) / s;
            cx = raster.minX + cbx * raster.scale; cy = raster.maxY - cby * raster.scale;
        }

        public double[] ToPack(Vector2 at)
        {
            var (ox, oy, s) = View();
            double px = (at.x - ox) / s, py = (at.y - oy) / s;
            if (px < 0 || py < 0 || px >= raster.width || py >= raster.height) return null;
            return new[] { raster.minX + px * raster.scale, raster.maxY - py * raster.scale };
        }

        void Reset()
        {
            var b = pack.Meta.Bounds;
            zoom = 1; cx = (b.MinX + b.MaxX) / 2; cy = (b.MinY + b.MaxY) / 2;
        }

        public void Open()
        {
            fullOpen = true; raster.TryShade(tilesIn);
            if (!opened) { opened = true; Reset(); }
            el.style.display = DisplayStyle.Flex;
            el.Focus();
            Draw();
        }

        /// <summary>FEAT-054: the 3D mode on (the 2D map hides under it) or off (it shows again)</summary>
        public void Set3d(bool on)
        {
            in3d = on;
            el.style.display = on || !fullOpen ? DisplayStyle.None : DisplayStyle.Flex;
            if (!on && fullOpen) Draw();
        }

        public void Close()
        {
            fullOpen = false; in3d = false; padHelp = null; hover = null; down = null;
            el.style.display = DisplayStyle.None;
        }

        /// <summary>once a frame while open in 2D: the zoom keys, the pad, the hillshade once its tiles are in</summary>
        public void Update(float dt)
        {
            if (!fullOpen || in3d) return;
            if (!raster.shaded && raster.TryShade(tilesIn)) Draw();
            var mid = Size / 2;
            if (MapDraw.Pressed(Key.Equals) || MapDraw.Pressed(Key.NumpadPlus)) { ZoomAt(mid, 1.5); Draw(); }
            else if (MapDraw.Pressed(Key.Minus) || MapDraw.Pressed(Key.NumpadMinus)) { ZoomAt(mid, 1 / 1.5); Draw(); }
            else if (MapDraw.Pressed(Key.Home) || MapDraw.Pressed(Key.Digit0) || MapDraw.Pressed(Key.Numpad0)) { Reset(); Draw(); }
            var pad = MapDraw.pad;
            if (pad == null) return;
            var stick = pad.leftStick.ReadValue();
            float sx = MapDraw.Dz(stick.x), sy = -MapDraw.Dz(stick.y), z = MapDraw.Trig();
            bool pick = pad.buttonSouth.wasPressedThisFrame;
            // TS padDrive: the crosshair takes over once the pad is used (a stick, a trigger or Cross)
            if (padHelp == null && sx == 0 && sy == 0 && z == 0 && !pick) return;
            bool first = padHelp == null;
            double s = View().s, speed = 700 * dt;
            if (sx != 0 || sy != 0)
            {
                // the crosshair stays on the map, so Cross always has a spot under it (TS lets it run off, where Cross does nothing)
                cx = Math.Max(raster.minX, Math.Min(raster.minX + (raster.width - 0.5) * raster.scale, cx + sx * speed / s * raster.scale));
                cy = Math.Max(raster.maxY - (raster.height - 0.5) * raster.scale, Math.Min(raster.maxY, cy - sy * speed / s * raster.scale));
            }
            if (z != 0) ZoomAt(mid, Math.Exp(z * dt * 1.6));
            padHelp = $"L stick move · R2 L2 zoom ({zoom:F1}x) · Cross drop in · Triangle 3D view · Circle close";
            hover = ToPack(mid);
            if (pick && hover != null) onPick?.Invoke(hover[0], hover[1]);
            if (fullOpen && (first || sx != 0 || sy != 0 || z != 0)) Draw();
        }

        /// <summary>redraw: the image placed, the labels, the marks and the info line</summary>
        public void Draw()
        {
            if (in3d || !fullOpen) return;
            var (ox, oy, s) = View();
            image.style.left = (float)ox; image.style.top = (float)oy;
            image.style.width = (float)(raster.width * s); image.style.height = (float)(raster.height * s);
            DrawLabels(Math.Min(16, 11 + 2 * zoom), zoom >= 2);
            marks.MarkDirtyRepaint();
            string help = padHelp ?? $"click to drop in · scroll to zoom ({zoom:F1}x) · drag to pan · Home resets · V 3D view · M or Esc to close";
            string line = $"<b>{pack.Meta.Name}</b> · {help}";
            if (hover != null)
            {
                double h = ground(hover[0], hover[1]);
                var near = NearestRun(hover[0], hover[1]);
                line += $"\n{hover[0]:F0}, {hover[1]:F0} m · {(metric ? $"{h:F0} m" : $"{h * 3.28084:F0} ft")}" + (near != null ? $" · {near.Name}" : "")
                    + (near != null && (near.MogulScore ?? 0) > 0 ? $" · moguls {near.MogulScore:F2}" : "");
            }
            info.text = line;
        }

        /// <summary>TS drawLabels: lift names (long lifts first) and, zoomed in, run names; each tries right, left, above, below</summary>
        void DrawLabels(double font, bool runs)
        {
            var f = pack.Features;
            var cands = new List<(string name, double x, double y, double prio, bool lift)>();
            foreach (var l in f.Lifts)
            {
                if (string.IsNullOrEmpty(l.Name) || l.Stations == null || l.Stations.Length < 2 || l.Type == "magic_carpet") continue;
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                cands.Add((l.Name, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1])), true));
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
            var S = Size;
            bool Inside(float x, float y) => x >= 0 && y >= 0 && x <= S.x && y <= S.y;
            labels.Begin();
            float size = (float)font, h = size + 2, pad = 2;
            foreach (var c in cands)
            {
                if (labels.count >= 200) break;
                var p = ToScreen(c.x, c.y);
                if (!Inside(p.x, p.y)) continue;
                float w = LabelLayer.Width(c.name, size) + pad * 2;
                foreach (var (ax, ay, align) in new[] { (p.x + 6, p.y, 0), (p.x - 6, p.y, 1), (p.x, p.y - h, 2), (p.x, p.y + h, 2) })
                {
                    float x0 = align == 0 ? ax : align == 1 ? ax - w : ax - w / 2;
                    var box = new Rect(x0, ay - h / 2, w, h);
                    if (!labels.Free(box) || !Inside(box.xMin, box.yMin) || !Inside(box.xMax, box.yMax)) continue;
                    labels.Put(c.name, box, size, MapRaster.Hex(c.lift ? 0x5a0a14 : 0x1f2937), false, new Color(1, 1, 1, 0.85f));
                    break;
                }
            }
            // the trial flags' names from 1.5x (TS draws them over the rest, unchecked)
            if (zoom >= 1.5)
                foreach (var cs in courseStarts) { var q = ToScreen(cs.x, cs.y); labels.Put(cs.name, new Rect(q.x + 12, q.y - 16, LabelLayer.Width(cs.name, 11) + 4, 14), 11, MapRaster.Hex(0x111111), false, Color.clear); }
            labels.End();
        }

        void Paint(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            foreach (var cs in courseStarts) MapDraw.Flag(p, ToScreen(cs.x, cs.y), 14, 10);
            var white = Color.white;
            if (spawnPos != null) MapDraw.Dot(p, ToScreen(spawnPos[0], spawnPos[1]), 6, MapRaster.Hex(0x22c55e), white);
            MapDraw.Dot(p, ToScreen(riderX, riderY), 7, MapRaster.Hex(0xff3b30), white);
            if (padHelp != null)
            {
                var c = Size / 2; var gold = MapRaster.Hex(0xffd166);
                MapDraw.Line(p, c + new Vector2(-14, 0), c + new Vector2(-4, 0), gold, 2); MapDraw.Line(p, c + new Vector2(4, 0), c + new Vector2(14, 0), gold, 2);
                MapDraw.Line(p, c + new Vector2(0, -14), c + new Vector2(0, -4), gold, 2); MapDraw.Line(p, c + new Vector2(0, 4), c + new Vector2(0, 14), gold, 2);
            }
            if (hover != null) MapDraw.Dot(p, ToScreen(hover[0], hover[1]), 5, new Color(1, 1, 1, 0.5f), white);
        }

        RunFeature NearestRun(double x, double y)
        {
            double best = 60; RunFeature run = null;
            foreach (var r in pack.Features.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || r.Points == null) continue;
                for (int i = 0; i < r.Points.Length; i += 2)
                {
                    double d = Math.Sqrt((r.Points[i][0] - x) * (r.Points[i][0] - x) + (r.Points[i][1] - y) * (r.Points[i][1] - y));
                    if (d < best) { best = d; run = r; }
                }
            }
            return run;
        }
    }
}
