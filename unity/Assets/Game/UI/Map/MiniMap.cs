using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>What the minimap marks this frame, in pack metres (null or empty: not drawn).</summary>
    public struct MiniMarks
    {
        public double X, Y, Heading;
        /// <summary>the active time trial's course line, its last point the finish</summary>
        public IReadOnlyList<double[]> Route;
        /// <summary>the bottom of the lift the rider can board</summary>
        public double[] Lift;
        /// <summary>Outrun's base and its monsters</summary>
        public double[] Base;
        public IReadOnlyList<MonsterState> Monsters;
        /// <summary>the time trial ghost and its style's colour</summary>
        public double[] Ghost;
        public Color GhostColor;
    }

    /// <summary>
    /// The minimap: a north-up circle of <see cref="Radius"/> m round the rider in the bottom-right corner, on the full
    /// map's base image, with the landmarks' names, the nearest lift names, the trial's route and finish flag, the lift to
    /// board, Outrun's base and monsters, the ghost, the rider's arrow and the N tick. Marks beyond the rim pin to it.
    /// Port of drawMini in game/src/ui/ResortMap.ts.
    /// </summary>
    public sealed class MiniMap
    {
        /// <summary>the drawn circle (px, inside its border) and the ground it covers (m from the rider to the rim)</summary>
        public const float Size = 220;
        public const double Radius = 900;
        /// <summary>it redraws this often (s): TS redraws every 3rd frame at 60 fps</summary>
        public const double RedrawEvery = 0.05;
        /// <summary>below this HUD width it shrinks (TS's 700 px media rule)</summary>
        const float NarrowBelow = 700;

        public readonly VisualElement el = new VisualElement { name = "minimap", pickingMode = PickingMode.Ignore };
        readonly MapRaster _raster;
        readonly Features _features;
        readonly Func<HeightSet, bool> _tilesIn;
        readonly VisualElement _image = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly VisualElement _marks = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly LabelLayer _labels = new LabelLayer(), _landmarkLabels = new LabelLayer();
        MiniMarks _m;
        double _now, _drawnAt = double.NegativeInfinity;

        /// <param name="tilesIn">asks for every tile of a set over the resort; true once they are in (the hillshade waits for it)</param>
        public MiniMap(MapRaster raster, Features features, Func<HeightSet, bool> tilesIn)
        {
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Map")); // the names' style; the HUD's sheet places the circle
            _raster = raster;
            _features = features;
            _tilesIn = tilesIn;
            _image.style.position = Position.Absolute;
            _image.style.backgroundImage = raster.texture;
            _marks.style.position = Position.Absolute;
            _marks.style.left = 0; _marks.style.top = 0; _marks.style.width = Size; _marks.style.height = Size;
            _marks.generateVisualContent += Paint;
            var north = new Label("N") { name = "north", pickingMode = PickingMode.Ignore };
            el.Add(_image); el.Add(_landmarkLabels.el); el.Add(_labels.el); el.Add(_marks); el.Add(north);
            el.style.display = DisplayStyle.None;
        }

        public bool Shown => el.style.display == DisplayStyle.Flex;
        /// <summary>the marks as last drawn</summary>
        public MiniMarks Marks => _m;
        /// <summary>the lift names drawn</summary>
        public int Names => _labels.count;

        /// <summary>once a ride frame at clock <paramref name="now"/> (s): shown, and redrawn every <see cref="RedrawEvery"/> s</summary>
        public void Frame(in MiniMarks m, double now)
        {
            if (!Shown) el.style.display = DisplayStyle.Flex;
            el.EnableInClassList("narrow", el.parent != null && el.parent.layout.width > 0 && el.parent.layout.width < NarrowBelow);
            if (now >= _drawnAt && now - _drawnAt < RedrawEvery) return;
            _drawnAt = now;
            Draw(m, now);
        }

        public void Hide() => el.style.display = DisplayStyle.None;

        /// <summary>the window round <paramref name="m"/>'s rider, its names and marks</summary>
        public void Draw(in MiniMarks m, double now)
        {
            _m = m;
            _now = now;
            _raster.TryShade(_tilesIn);
            var (cx, cy) = _raster.ToPixel(m.X, m.Y);
            double srcW = 2 * Radius / _raster.scale, k = Size / srcW; // the raster px across the circle, and mini px per raster px
            _image.style.left = (float)(-(cx - srcW / 2) * k);
            _image.style.top = (float)(-(cy - srcW / 2) * k);
            _image.style.width = (float)(_raster.width * k);
            _image.style.height = (float)(_raster.height * k);
            bool inCircle(float x, float y) => Vector2.Distance(new Vector2(x, y), Centre) < Size / 2 - 6;
            _landmarkLabels.PlaceLandmarks(_raster.landmarks, ToScreen, k, inCircle);
            _labels.Begin();
            _labels.PlaceNames(_features, ToScreen, 4, 10, false, inCircle, new[] { m.X, m.Y });
            _labels.End();
            _marks.MarkDirtyRepaint();
        }

        static readonly Color Monster = new Color(124 / 255f, 58 / 255f, 237 / 255f, 0.9f);
        static Vector2 Centre => new Vector2(Size / 2, Size / 2);

        /// <summary>a pack point on the minimap (px from its top left) round the rider last drawn</summary>
        public Vector2 ToScreen(double x, double y)
        {
            var (cx, cy) = _raster.ToPixel(_m.X, _m.Y);
            var (bx, by) = _raster.ToPixel(x, y);
            double k = Size / (2 * Radius) * _raster.scale;
            return new Vector2((float)((bx - cx) * k + Size / 2), (float)((by - cy) * k + Size / 2));
        }

        /// <summary>a mark past the rim pinned to it, <paramref name="inset"/> px in, in its direction (TS's monsters)</summary>
        public static Vector2 PinToRim(Vector2 p, float inset = 8)
        {
            var d = p - Centre;
            float lim = Size / 2 - inset, len = d.magnitude;
            return len > lim ? Centre + d * (lim / len) : p;
        }

        void Paint(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            double ms = _now * 1000;
            var white = Color.white;
            if (_m.Route != null && _m.Route.Count > 1) Route(p);
            if (_m.Lift != null)
            {
                var at = ToScreen(_m.Lift[0], _m.Lift[1]);
                var gold = MapRaster.Hex(0xffd166);
                MapDraw.Ring(p, at, (float)(5 + 3 * Math.Sin(ms / 180)), gold, 2.5f);
                MapDraw.Dot(p, at, 2.5f, gold);
            }
            if (_m.Base != null) MapDraw.Ring(p, ToScreen(_m.Base[0], _m.Base[1]), 6, MapRaster.Hex(0x4ade80), 2.5f);
            if (_m.Monsters != null)
                foreach (var mo in _m.Monsters)
                    MapDraw.Dot(p, PinToRim(ToScreen(mo.x, mo.y)), (float)(6 + 2 * Math.Sin(ms / 120)), Monster, white);
            if (_m.Ghost != null) MapDraw.Dot(p, PinToRim(ToScreen(_m.Ghost[0], _m.Ghost[1])), 5, _m.GhostColor, new Color(1, 1, 1, 0.85f));
            Rider(p);
        }

        /// <summary>the course in gold (3.5 px, round joins) and a chequered flag on a pole at the finish</summary>
        void Route(Painter2D p)
        {
            p.strokeColor = new Color(1, 210 / 255f, 63 / 255f, 0.95f);
            p.lineWidth = 3.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            for (int i = 0; i < _m.Route.Count; i++)
            {
                var s = ToScreen(_m.Route[i][0], _m.Route[i][1]);
                if (i == 0) p.MoveTo(s); else p.LineTo(s);
            }
            p.Stroke();
            var last = _m.Route[_m.Route.Count - 1];
            var f = ToScreen(last[0], last[1]);
            var dark = MapRaster.Hex(0x111111);
            Rect(p, f.x - 1, f.y - 16, 2, 16, dark);
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 2; j++) Rect(p, f.x + 1 + i * 4, f.y - 16 + j * 4, 4, 4, (i + j) % 2 == 1 ? Color.white : dark);
        }

        static void Rect(Painter2D p, float x, float y, float w, float h, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>the rider: a red arrowhead with a white edge, turned by the heading (north up, clockwise)</summary>
        void Rider(Painter2D p)
        {
            float c = (float)Math.Cos(_m.Heading), s = (float)Math.Sin(_m.Heading);
            Vector2 R(float x, float y) => Centre + new Vector2(x * c - y * s, x * s + y * c);
            p.fillColor = MapRaster.Hex(0xff3b30);
            p.strokeColor = Color.white;
            p.lineWidth = 2;
            p.lineJoin = LineJoin.Miter;
            p.BeginPath();
            p.MoveTo(R(0, -9)); p.LineTo(R(6, 7)); p.LineTo(R(0, 4)); p.LineTo(R(-6, 7)); p.ClosePath();
            p.Fill();
            p.Stroke();
        }
    }
}
