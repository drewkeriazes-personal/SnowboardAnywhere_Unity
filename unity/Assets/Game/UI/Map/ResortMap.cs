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
    /// start (green), you (red), the point under the cursor and the info line; the landmarks' names beside their diamonds.
    /// The minimap is <see cref="MiniMap"/>.
    /// </summary>
    public sealed class ResortMap
    {
        public readonly VisualElement el;
        public readonly MapRaster raster;
        public readonly MapViewToggle to3d;
        public bool fullOpen { get; private set; }
        public bool in3d { get; private set; }
        /// <summary>zoom over fit-to-screen, and the pack point at the screen centre</summary>
        public double zoom { get => view.Zoom; set => view.Zoom = value; }
        public double cx { get => view.CenterX; set => view.CenterX = value; }
        public double cy { get => view.CenterY; set => view.CenterY = value; }
        /// <summary>a click (or Cross) on the map: pack x, y; null while drop-ins are off (Outrun)</summary>
        public Action<double, double> onPick;
        public Action onToggle3d;
        /// <summary>the rider (red) and the drop-in start (green), pack metres</summary>
        public double riderX, riderY;
        public double[] spawnPos;
        /// <summary>the time trial ghost while a run is paused under the map (pack x, y), and its style's colour; null: none</summary>
        public double[] ghost;
        public Color ghostColor;
        public readonly List<(double x, double y, string name)> courseStarts = new List<(double, double, string)>();
        public bool metric;
        /// <summary>the pack point under the cursor (or the crosshair), or null</summary>
        public double[] hover;
        public string padHelp;

        readonly PackReader pack;
        readonly MapViewport view;
        readonly Func<double, double, double> ground;
        readonly Func<HeightSet, bool> tilesIn;
        readonly VisualElement image, marks;
        readonly LabelLayer labels = new LabelLayer(), landmarkLabels = new LabelLayer();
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
            view = new MapViewport(raster.grid);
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
            to3d = new MapViewToggle("to3d", "3D MOUNTAIN VIEW", () => onToggle3d?.Invoke());
            el.Add(image); el.Add(landmarkLabels.el); el.Add(labels.el); el.Add(marks); el.Add(info); el.Add(to3d.El);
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
                    var S = Size;
                    view.Drag(d.cx, d.cy, at.x - d.at.x, at.y - d.at.y, S.x, S.y);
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

        /// <summary>the screen point of a pack point (panel px)</summary>
        public Vector2 ToScreen(double x, double y)
        {
            var S = Size;
            var (sx, sy) = view.ToScreen(x, y, S.x, S.y);
            return new Vector2((float)sx, (float)sy);
        }

        /// <summary>zoom by `factor` keeping the pack point under screen point `at` fixed</summary>
        public void ZoomAt(Vector2 at, double factor) { var S = Size; view.ZoomAt(at.x, at.y, factor, S.x, S.y); }

        public double[] ToPack(Vector2 at) { var S = Size; return view.ToPack(at.x, at.y, S.x, S.y); }

        void Reset() => view.Reset(pack.Meta.Bounds);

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
            if (sx != 0 || sy != 0)
            {
                // the crosshair stays on the map, so Cross always has a spot under it
                var S = Size;
                view.PadMove(sx, sy, dt, S.x, S.y);
            }
            if (z != 0) ZoomAt(mid, Math.Exp(z * dt * 1.6));
            padHelp = $"L stick move · R2 L2 zoom ({zoom:F1}x) · Cross drop in · Triangle 3D mountain view · Circle close";
            hover = ToPack(mid);
            if (pick && hover != null) onPick?.Invoke(hover[0], hover[1]);
            if (fullOpen && (first || sx != 0 || sy != 0 || z != 0)) Draw();
        }

        /// <summary>redraw: the image placed, the labels, the marks and the info line</summary>
        public void Draw()
        {
            if (in3d || !fullOpen) return;
            var S = Size;
            var (ox, oy, s) = view.View(S.x, S.y);
            image.style.left = (float)ox; image.style.top = (float)oy;
            image.style.width = (float)(raster.width * s); image.style.height = (float)(raster.height * s);
            DrawLabels(Math.Min(16, 11 + 2 * zoom), zoom >= 2, s);
            marks.MarkDirtyRepaint();
            string help = padHelp
                ?? $"click to drop in · scroll to zoom ({zoom:F1}x) · drag to pan · Home resets · V 3D mountain view · M or Esc to close";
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

        /// <summary>
        /// TS drawLabels: lift names (long lifts first) and, zoomed in, run names (<see cref="LabelLayer.PlaceNames"/>); under
        /// them the landmarks' names at the image's <paramref name="scale"/> (panel px per base px)
        /// </summary>
        void DrawLabels(double font, bool runs, double scale)
        {
            var S = Size;
            bool Inside(float x, float y) => x >= 0 && y >= 0 && x <= S.x && y <= S.y;
            landmarkLabels.PlaceLandmarks(raster.landmarks, ToScreen, scale, Inside);
            labels.Begin();
            labels.PlaceNames(pack.Features, ToScreen, 200, (float)font, runs, Inside);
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
            if (ghost != null) MapDraw.Dot(p, ToScreen(ghost[0], ghost[1]), 6, ghostColor, new Color(1, 1, 1, 0.85f));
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
