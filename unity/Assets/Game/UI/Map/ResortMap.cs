using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): the full resort map (TS ui/ResortMap.ts, M): the base image (<see cref="MapRaster"/>) fitted to the
    /// screen, zoomed about the cursor (scroll, + / -, 0.5x to 8x), dragged to pan, Home or 0 to reset; a click (no drag, under
    /// 0.4 s) drops in there. With a pad (FEAT-137) a crosshair sits in the middle: the left stick pans under it, R2 / L2
    /// zoom, Cross drops in. Over it: the lift names (and the run names from 2x), the time trial start flags, the drop-in
    /// start (green), you (red), the point under the cursor and the info line; the landmarks' names beside their diamonds.
    /// FEAT-816: the terrain parks (<see cref="ParkLayer"/>, painted by <see cref="ParkPaint"/>): a badge each zoomed out,
    /// every feature from <see cref="ParkLayer.DetailPxPerMetre"/>; P or R1 (Shift P or L1 back) frames the next park.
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
        /// <summary>the time trial starts (pack metres), each with its course's best time in s (null: none yet)</summary>
        public readonly List<(double x, double y, string name, double? best)> courseStarts = new List<(double, double, string, double?)>();
        public bool metric;
        /// <summary>the pack point under the cursor (or the crosshair), or null</summary>
        public double[] hover;
        /// <summary>the pad drives the crosshair in the middle</summary>
        public bool padActive => controls.PadActive;

        readonly PackReader pack;
        readonly MapViewport view;
        readonly FlatMapControls controls;
        readonly Func<double, double, double> ground;
        readonly Func<HeightSet, bool> tilesIn;
        readonly VisualElement image, marks, parkMarks;
        readonly ParkLayer parks;
        /// <summary>the parks' names, which the run labels leave to the park layer</summary>
        readonly HashSet<string> parkNames;
        int park = -1;
        readonly LabelLayer labels = new LabelLayer(), landmarkLabels = new LabelLayer();
        readonly Label info;
        bool opened;

        /// <param name="ground">pack height at x, y (the info line)</param>
        /// <param name="tilesIn">asks for every tile of a set over the resort; true once they are in (the hillshade waits for it)</param>
        public ResortMap(PackReader pack, Func<double, double, double> ground, Func<HeightSet, bool> tilesIn)
        {
            this.pack = pack; this.ground = ground; this.tilesIn = tilesIn;
            raster = new MapRaster(pack, RunOptions.Current.DebugHud); // TS map.setDebug(debugHud), once per session
            view = new MapViewport(raster.grid);
            controls = new FlatMapControls(view, pack.Meta.Bounds);
            el = new VisualElement { name = "map-full", focusable = true };
            el.AddToClassList("map-full");
            image = new VisualElement { pickingMode = PickingMode.Ignore };
            image.AddToClassList("map-image");
            image.style.backgroundImage = raster.texture;
            marks = new VisualElement { pickingMode = PickingMode.Ignore };
            marks.AddToClassList("map-fill");
            marks.generateVisualContent += Paint;
            parks = new ParkLayer(pack.Features.Parks);
            parkNames = new HashSet<string>(parks.Spots.Select(s => s.Name).Where(n => n != null));
            parkMarks = new VisualElement { pickingMode = PickingMode.Ignore };
            parkMarks.AddToClassList("map-fill");
            parkMarks.generateVisualContent += mgc => ParkPaint.Paint(mgc.painter2D, parks, ToScreen, ParkDetail, PxPerMetre);
            info = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            info.AddToClassList("map-info");
            to3d = new MapViewToggle("to3d", "3D MOUNTAIN VIEW", () => onToggle3d?.Invoke());
            el.Add(image); el.Add(landmarkLabels.el); el.Add(parkMarks); el.Add(labels.el); el.Add(marks); el.Add(info); el.Add(to3d.El);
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
                controls.PointerDown(e.localPosition.x, e.localPosition.y, Time.realtimeSinceStartupAsDouble);
                el.CapturePointer(e.pointerId);
            });
            el.RegisterCallback<PointerMoveEvent>(e =>
            {
                var S = Size;
                controls.PointerMove(e.localPosition.x, e.localPosition.y, S.x, S.y);
                hover = ToPack(e.localPosition); Draw();
            });
            el.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!controls.Pressed) return;
                var S = Size;
                var p = controls.PointerUp(e.localPosition.x, e.localPosition.y, Time.realtimeSinceStartupAsDouble, S.x, S.y);
                if (p != null) onPick?.Invoke(p[0], p[1]);
                el.ReleasePointer(e.pointerId);
            });
            el.RegisterCallback<PointerLeaveEvent>(e => { if (!controls.Pressed) { hover = null; Draw(); } });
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

        double PxPerMetre { get { var S = Size; return view.PxPerMetre(S.x, S.y); } }

        /// <summary>zoomed in far enough for the parks' features</summary>
        public bool ParkDetail => ParkLayer.Detail(PxPerMetre);

        /// <summary>the terrain parks on this map</summary>
        public ParkLayer Parks => parks;

        /// <summary>frame the park <paramref name="step"/> on from the last one framed (P, R1); nothing on a resort with none</summary>
        public void StepPark(int step)
        {
            park = parks.Step(park, step);
            if (park < 0) return;
            var S = Size;
            view.Frame(parks.Spots[park].Frame, S.x, S.y);
        }

        public void Open()
        {
            fullOpen = true; raster.TryShade(tilesIn);
            if (!opened) { opened = true; controls.Reset(); }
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
            fullOpen = false; in3d = false; hover = null;
            controls.Close();
            el.style.display = DisplayStyle.None;
        }

        /// <summary>once a frame while open in 2D: the zoom keys, the pad, the hillshade once its tiles are in</summary>
        public void Update(in MapInput input, float dt)
        {
            if (!fullOpen || in3d) return;
            if (!raster.shaded && raster.TryShade(tilesIn)) Draw();
            var S = Size;
            var f = controls.Frame(input, dt, S.x, S.y);
            if (f.Crosshair) hover = ToPack(S / 2);
            if (f.Pick != null) onPick?.Invoke(f.Pick[0], f.Pick[1]);
            if (f.ParkStep != 0 && !parks.IsEmpty) { StepPark(f.ParkStep); f.Redraw = true; }
            if (f.Redraw && fullOpen) Draw();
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
            parkMarks.MarkDirtyRepaint();
            string line = MapText.Title(pack.Meta.Name, MapText.Help(padActive, zoom, !parks.IsEmpty));
            if (hover != null)
            {
                double x = hover[0], y = hover[1];
                line += "\n" + MapText.HoverLine(x, y, ground(x, y), metric, MapText.NearestRun(pack.Features.Runs, x, y));
                var near = ParkDetail ? parks.Nearest(x, y, HoverPx / PxPerMetre) : null;
                if (near != null) line += "\n" + MapText.ParkMark(near, metric);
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
            PlaceParkLabels(Inside);
            labels.PlaceNames(pack.Features, ToScreen, 200, (float)font, runs, Inside, taken: parkNames);
            // the trial flags' labels from 1.5x (TS draws them over the rest, unchecked)
            if (zoom >= 1.5)
                foreach (var cs in courseStarts)
                {
                    var q = ToScreen(cs.x, cs.y);
                    string text = MapText.CourseFlag(cs.name, cs.best);
                    var box = new Rect(q.x + 12, q.y - 16, LabelLayer.Width(text, 11) + 4, 14);
                    labels.Put(text, box, 11, MapRaster.Hex(0x111111), false, Color.clear);
                }
            labels.End();
        }

        /// <summary>a park feature under the cursor within this many panel px names itself on the info line</summary>
        const double HoverPx = 10;


        /// <summary>
        /// The parks' words, placed before the lift and run names so those keep clear of them (a park's own run is not named
        /// again): zoomed out each badge's size letter and the park's name beside it; zoomed in the name at the top of
        /// its line and each jump's S / M / L on its oval.
        /// </summary>
        void PlaceParkLabels(Func<float, float, bool> inside)
        {
            if (parks.IsEmpty && parks.Marks.Count == 0) return;
            bool detail = ParkDetail;
            var ink = (Color)ParkPaint.Ink;
            var halo = new Color(1, 1, 1, 0.85f);
            foreach (var s in parks.Spots)
            {
                var at = detail ? ToScreen(s.TopX, s.TopY) : ToScreen(s.BadgeX, s.BadgeY);
                if (!inside(at.x, at.y)) continue;
                if (!detail) Letter(ParkLayer.Letter(s.Size), at, ParkPaint.Badge, 12, ink);
                if (string.IsNullOrEmpty(s.Name)) continue;
                float gap = detail ? 8 : ParkPaint.Badge.x / 2 + 4;
                var box = new Rect(at.x + gap, at.y - 8, LabelLayer.Width(s.Name, 13) + 4, 16);
                if (labels.Free(box)) labels.Put(s.Name, box, 13, MapRaster.Hex(0x7c2d12), true, halo);
            }
            if (!detail) return;
            foreach (var m in parks.Marks)
            {
                if (m.Kind != ParkMarkKind.Jump) continue;
                var at = ToScreen(m.X, m.Y);
                if (inside(at.x, at.y)) Letter(ParkLayer.Letter(m.Size), at, ParkPaint.JumpOval, 11, ink);
            }
        }

        /// <summary>a size letter centred on an oval of <paramref name="oval"/> px</summary>
        void Letter(string text, Vector2 at, Vector2 oval, float size, Color ink)
        {
            if (text == null) return;
            float w = LabelLayer.Width(text, size) + 4; // the label's own 2 px padding each side
            labels.Put(text, new Rect(at.x - w / 2, at.y - oval.y / 2, w, oval.y), size, ink, true, Color.clear);
        }

        void Paint(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            foreach (var cs in courseStarts) MapDraw.Flag(p, ToScreen(cs.x, cs.y), 14, 10);
            var white = Color.white;
            if (spawnPos != null) MapDraw.Dot(p, ToScreen(spawnPos[0], spawnPos[1]), 6, MapRaster.Hex(0x22c55e), white);
            if (ghost != null) MapDraw.Dot(p, ToScreen(ghost[0], ghost[1]), 6, ghostColor, new Color(1, 1, 1, 0.85f));
            MapDraw.Dot(p, ToScreen(riderX, riderY), 7, MapRaster.Hex(0xff3b30), white);
            if (padActive)
            {
                var c = Size / 2; var gold = MapRaster.Hex(0xffd166);
                MapDraw.Line(p, c + new Vector2(-14, 0), c + new Vector2(-4, 0), gold, 2); MapDraw.Line(p, c + new Vector2(4, 0), c + new Vector2(14, 0), gold, 2);
                MapDraw.Line(p, c + new Vector2(0, -14), c + new Vector2(0, -4), gold, 2); MapDraw.Line(p, c + new Vector2(0, 4), c + new Vector2(0, 14), gold, 2);
            }
            if (hover != null) MapDraw.Dot(p, ToScreen(hover[0], hover[1]), 5, new Color(1, 1, 1, 0.5f), white);
        }
    }
}
