using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>roofs: a gable under its snow, a flat deck with a sloped skirt round it, and roofs on posts</summary>
    public sealed partial class BuildingKit
    {
        /// <summary>the lowest anything hangs over the highest ground (m), so a rider can pass under the eaves</summary>
        public const double Headroom = 2.2;
        const double Board = 0.3, SkirtPitch = 0.45, SkirtSnow = 0.16, CanopyEdge = 0.6, DormerEvery = 9;
        const double DormerHalf = 1.05, DormerWall = 1.75, DormerPeak = 0.95;

        /// <summary>a gable's slopes: where the ridge is and how a point on one is found</summary>
        readonly struct Slopes
        {
            readonly BuildingKit _kit;
            readonly RoofBox _box;
            public readonly Float3 Along, Across;
            public readonly double Rise, Slope, Ridge, Eaves;

            public Slopes(BuildingKit kit)
            {
                (_kit, _box) = (kit, kit._p.Box);
                Along = new Float3((float)_box.Along.x, 0, (float)_box.Along.y);
                Across = new Float3((float)_box.Across.x, 0, (float)_box.Across.y);
                Rise = _box.Rise(kit._p.Pitch);
                Slope = Rise / _box.Half;
                Ridge = kit._height + Rise;
                double room = (kit._height - Headroom - Board) / Math.Max(Slope, 0.05);
                Eaves = Math.Max(0.15, Math.Min(kit._dress.Eaves, room));
            }

            /// <summary>u along the ridge and v across it from its middle (m), `y` over the ground</summary>
            public Float3 On(double u, double v, double y)
            {
                var p = _box.At(u, _box.Mid + v);
                return _kit.At(p[0], p[1], y);
            }

            /// <summary>on the boards under the snow, `lift` straight up from them</summary>
            public Float3 Roof(double u, double v, double lift = 0) => On(u, v, Ridge - Math.Abs(v) * Slope + lift);
        }

        void Gabled()
        {
            var r = new Slopes(this);
            var box = _p.Box;
            double e = r.Eaves, u0 = box.U0 - e, u1 = box.U1 + e, out_ = box.Half + e, snow = _dress.Snow;
            // the snow stops a hand short of the boards' edge and rounds down to it
            const double Back = 0.1, Round = 0.35;
            foreach (int s in new[] { -1, 1 })
            {
                Float3 side = r.Across * s, up = (side * (float)r.Slope + Up).Normalized;
                double lip = out_ - Back, bend = lip - Math.Min(Round, box.Half / 2);
                Float3 a = r.Roof(u0 + Back, 0, snow), b = r.Roof(u1 - Back, 0, snow), c = r.Roof(u1 - Back, s * bend, snow),
                    d = r.Roof(u0 + Back, s * bend, snow);
                Float3 e0 = r.Roof(u0 + Back, s * lip, snow * 0.5), e1 = r.Roof(u1 - Back, s * lip, snow * 0.5);
                _m.Quad(a, b, c, d, up, r.Along, Snow);
                _m.Quad(d, c, e1, e0, up + side, r.Along, Snow);
                Float3 f0 = r.Roof(u0 + Back, s * lip), f1 = r.Roof(u1 - Back, s * lip);
                _m.Quad(e0, e1, f1, f0, side, r.Along, Snow);
                // the boards' edge along the eaves, and their underside
                Float3 g0 = r.Roof(u0, s * out_), g1 = r.Roof(u1, s * out_), down = Up * (float)-Board;
                _m.Quad(g0, g1, g1 + down, g0 + down, side, r.Along, _dress.Timber);
                Float3 t0 = r.Roof(u0, 0), t1 = r.Roof(u1, 0);
                _m.Quad(t0 + down, t1 + down, g1 + down, g0 + down, -up, side, _dress.Soffit, 0, 0, 0.75, 0.9);
                foreach (int end in new[] { -1, 1 })
                {
                    var front = r.Along * end;
                    Float3 top = end < 0 ? t0 : t1, low = end < 0 ? g0 : g1;
                    _m.Quad(top, low, low + down, top + down, front, side, _dress.Timber);
                    double u = end < 0 ? u0 + Back : u1 - Back;
                    _m.Quad(r.Roof(u, 0), r.Roof(u, s * bend), r.Roof(u, s * bend, snow), r.Roof(u, 0, snow), front, side, Snow);
                    int n = _m.Vert(r.Roof(u, s * bend), front, 0, 0, Snow);
                    _m.Vert(r.Roof(u, s * lip), front, 0, 0, Snow);
                    _m.Vert(r.Roof(u, s * lip, snow * 0.5), front, 0, 0, Snow);
                    _m.Vert(r.Roof(u, s * bend, snow), front, 0, 0, Snow);
                    _m.Face(n, n + 1, n + 2);
                    _m.Face(n, n + 2, n + 3);
                }
            }
            foreach (int end in new[] { -1, 1 }) GableWall(r, end);
            // a ceiling at the eaves, where the walls stand in from the roof's rectangle or there are none
            if (box.Fill > 0.98 && !_p.Canopy) return;
            _m.Quad(r.On(box.U0, -box.Half, _height), r.On(box.U1, -box.Half, _height), r.On(box.U1, box.Half, _height),
                r.On(box.U0, box.Half, _height), -Up, r.Along, _dress.Soffit, 0, 0, 0.8, 0.8);
        }

        void GableWall(Slopes r, int end)
        {
            var box = _p.Box;
            double u = end < 0 ? box.U0 : box.U1;
            var front = r.Along * end;
            int a = _m.Vert(r.On(u, -box.Half, _height), front, 0, 0, _dress.Gable);
            _m.Vert(r.On(u, box.Half, _height), front, 2 * box.Half, 0, _dress.Gable);
            _m.Vert(r.Roof(u, 0), front, box.Half, r.Rise, _dress.Gable, 0.7);
            _m.Face(a, a + 1, a + 2);
            if (_p.Canopy || r.Rise < 3.2) return;
            // its window: a patch of the same boards with one bay on it, uv'd as the wall round it
            var right = BuiltMesh.Cross(front, Up);
            var f = new Face(r.On(u, 0, _height + 0.1) - right * 0.95f, right, front, 1.9);
            var kind = _dress.Upper == FacadeKind.WindowWall ? FacadeKind.Casement : _dress.Upper;
            Pane(f, 0, 1.9, 0, 2.9, _dress.Gable, new Facade(kind, 1.9, 2.9, 1, _dress.Paint, Corners.None, _dress.Seed + end), 0.02);
        }

        /// <summary>
        /// a level deck of snow, where the rider's own floor is, and round it a skirt of roof falling away over the walls. Nothing
        /// stands on it: it would have no collider
        /// </summary>
        void FlatRoof()
        {
            Lid(_p.Points, 0, Up, Snow, _ => _height);
            double reach = _p.Style == BuildingStyle.Utility ? 0.25 : Math.Min(_dress.Eaves,
                Math.Max(0.15, (_height - Headroom - Board) / SkirtPitch));
            double drop = reach * SkirtPitch;
            var rim = Offset(_p.Points, reach);
            int n = rim.Count;
            for (int i = 0; i < n; i++)
            {
                double[] a = _p.Points[i], c = _p.Points[(i + 1) % n];
                var (ax, ay) = rim[i];
                var (cx, cy) = rim[(i + 1) % n];
                Float3 a0 = At(a[0], a[1], _height), c0 = At(c[0], c[1], _height);
                Float3 a1 = At(ax, ay, _height - drop), c1 = At(cx, cy, _height - drop), along = (c0 - a0).Normalized;
                if ((c0 - a0).Magnitude < 1e-3f) continue;
                Float3 side = BuiltMesh.Cross(Up, along), up = (side * (float)SkirtPitch + Up).Normalized;
                Float3 lip = Up * (float)-SkirtSnow, low = Up * (float)-(SkirtSnow + Board);
                _m.Quad(a0, c0, c1, a1, up, along, Snow);
                _m.Quad(a1, c1, c1 + lip, a1 + lip, side, along, Snow);
                _m.Quad(a1 + lip, c1 + lip, c1 + low, a1 + low, side, along, _dress.Timber);
                _m.Quad(a0 + low, c0 + low, c1 + low, a1 + low, -up, side, _dress.Soffit, 0, 0, 0.7, 0.9);
            }
        }

        /// <summary>a closed counter-clockwise outline moved out by d (m), its corners mitred, a sharp one cut short</summary>
        static List<(double x, double y)> Offset(IReadOnlyList<double[]> pts, double d)
        {
            int n = pts.Count;
            var rim = new List<(double, double)>(n);
            (double x, double y) Out(int i)
            {
                double[] a = pts[i], c = pts[(i + 1) % n];
                double ex = c[0] - a[0], ey = c[1] - a[1], l = Sim.Geom2D.Length(ex, ey);
                return l < 1e-6 ? (0, 0) : (ey / l, -ex / l);
            }
            for (int i = 0; i < n; i++)
            {
                var (px, py) = Out((i + n - 1) % n);
                var (qx, qy) = Out(i);
                double k = d / Math.Max(0.4, 1 + px * qx + py * qy);
                rim.Add((pts[i][0] + (px + qx) * k, pts[i][1] + (py + qy) * k));
            }
            return rim;
        }

        /// <summary>the footprint as one sheet, `lift` m over `height` (m over the ground) at each corner</summary>
        void Lid(List<double[]> pts, double lift, Float3 up, Coat c, Func<double[], double> height)
        {
            int first = _m.Pos.Count;
            foreach (var p in pts) _m.Vert(At(p[0], p[1], height(p) + lift), up, p[0] - _ox, p[1] - _oy, c);
            var tris = Earcut.Triangulate(pts);
            for (int t = 0; t < tris.Count; t += 3) _m.Face(first + tris[t], first + tris[t + 1], first + tris[t + 2]);
        }

        /// <summary>a roof on posts: a lift station's pavilion or lean-to, or a canopy</summary>
        void Canopy()
        {
            foreach (var (x, y, top) in _p.Posts)
            {
                Float3 foot = At(x, y, _low), l = Up * (float)(top - _p.Bottom), w = new Float3((float)BuildingPlan.Post, 0, 0),
                    d = new Float3(0, 0, (float)BuildingPlan.Post);
                foreach (var (n, half) in new[] { (w, d), (d, w), (-w, d), (-d, w) })
                    _m.Quad(foot + n * 0.5f - half * 0.5f, foot + n * 0.5f + half * 0.5f, foot + n * 0.5f + half * 0.5f + l,
                        foot + n * 0.5f - half * 0.5f + l, n, Up, _dress.Timber);
            }
            double At0(double[] p) => _p.RoofAt(p[0], p[1]) - _p.Ground;
            var pts = _p.Points;
            for (int i = 0; i < pts.Count; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % pts.Count];
                Float3 a1 = At(a[0], a[1], At0(a)), c1 = At(c[0], c[1], At0(c)), along = (c1 - a1).Normalized;
                if ((c1 - a1).Magnitude < 1e-3f) continue;
                Float3 lip = Up * (float)-SkirtSnow, low = Up * (float)-CanopyEdge, side = BuiltMesh.Cross(Up, along);
                if (_p.Flat) _m.Quad(a1, c1, c1 + lip, a1 + lip, side, along, Snow);
                _m.Quad(a1 + (_p.Flat ? lip : default), c1 + (_p.Flat ? lip : default), c1 + low, a1 + low, side, along, _dress.Timber);
            }
            if (!_p.Flat) { Gabled(); return; }
            var (x0, y0, z0) = _p.RoofUp();
            var up = new Float3((float)x0, (float)z0, (float)y0);
            Lid(pts, 0, up, Snow, At0);
            Lid(pts, -CanopyEdge, -up, _dress.Soffit, At0);
        }

        /// <summary>what stands on a gable: dormers and chimneys</summary>
        void OnTheRoof()
        {
            var r = new Slopes(this);
            var box = _p.Box;
            foreach (var (u, side) in DormerSpots(r)) Dormer(r, u, side);
            foreach (var (u, v, top) in Chimneys(r))
            {
                Float3 foot = r.On(u, v, _height), wide = r.Along * 0.75f, deep = r.Across * 0.5f;
                Block(foot, wide, deep, top - _height, _dress.Base);
                Block(r.On(u, v, top), wide * 1.15f, deep * 1.2f, 0.14, Cap, true);
                Block(r.On(u, v, top + 0.14), wide * 1.1f, deep * 1.12f, 0.16, Snow);
            }
        }

        List<(double u, double v, double top)> Chimneys(Slopes r)
        {
            var box = _p.Box;
            double len = box.U1 - box.U0;
            var at = new List<(double, double, double)>();
            if (!_dress.Chimney || box.Half < 2.5) return at;
            at.Add((box.U0 + 0.27 * len, 0.22 * box.Half, r.Ridge + 1.2));
            if (len > 28) at.Add((box.U0 + 0.74 * len, -0.22 * box.Half, r.Ridge + 1.0));
            return at;
        }

        /// <summary>four sides and a top on `foot`, `wide` and `deep` half its size; its underside too if asked</summary>
        void Block(Float3 foot, Float3 wide, Float3 deep, double high, Coat c, bool under = false)
        {
            var h = Up * (float)high;
            // the photographed stones stand on end
            bool laid = c.Surface == Surface.Stone;
            foreach (var (n, half) in new[] { (wide, deep), (deep, wide), (-wide, deep), (-deep, wide) })
                _m.Quad(foot + n - half, foot + n + half, foot + n + half + h, foot + n - half + h, n, laid ? Up : half, c);
            _m.Quad(foot + h - wide - deep, foot + h + wide - deep, foot + h + wide + deep, foot + h - wide + deep, Up, wide, c);
            if (under) _m.Quad(foot - wide - deep, foot + wide - deep, foot + wide + deep, foot - wide + deep, -Up, wide, c);
        }

        List<(double u, int side)> DormerSpots(Slopes r)
        {
            var box = _p.Box;
            var at = new List<(double, int)>();
            double room = box.U1 - box.U0 - 4;
            int n = Math.Min(3, (int)Math.Floor(room / DormerEvery));
            if (!_dress.Dormers || box.Half < 5.5 || r.Slope < 0.5) return at;
            for (int i = 0; i < n; i++) foreach (int s in new[] { -1, 1 }) at.Add((box.U0 + 2 + room * (i + 0.5) / n, s));
            return at;
        }

        /// <summary>a dormer's front, over the slope at 0.68 of the way down it, and how far back its ridge runs into it</summary>
        (Face front, double back) DormerFace(Slopes r, double u, int side)
        {
            Float3 front = r.Across * side, right = BuiltMesh.Cross(front, Up);
            return (new Face(r.Roof(u, side * _p.Box.Half * 0.68) - right * (float)DormerHalf, right, front, 2 * DormerHalf),
                (DormerWall + DormerPeak) / r.Slope + 0.2);
        }

        /// <summary>a small gabled window standing out of the slope</summary>
        void Dormer(Slopes r, double u, int side)
        {
            const double Lip = 0.4, Over = 0.3, Deep = 0.24;
            var (f, back) = DormerFace(r, u, side);
            double half = DormerHalf, wall = DormerWall;
            // the window's foot clears the snow on the slope below it
            var windows = new Facade(FacadeKind.Cabin, 2 * half, 2.45, 1, _dress.Paint, Corners.None, _dress.Seed + (int)u);
            Pane(f, 0, 2 * half, -0.3, wall, _dress.Gable, windows);
            int a = _m.Vert(f.At(0, wall, 0), f.Out, 0, wall, _dress.Gable);
            _m.Vert(f.At(2 * half, wall, 0), f.Out, 2 * half, wall, _dress.Gable);
            _m.Vert(f.At(half, wall + DormerPeak, 0), f.Out, half, wall + DormerPeak, _dress.Gable);
            _m.Face(a, a + 1, a + 2);
            double slope = DormerPeak / half, wide = half + Over;
            foreach (int s in new[] { -1, 1 })
            {
                Float3 out_ = f.Right * s, up = (out_ * (float)slope + Up).Normalized;
                double at = s < 0 ? 0 : 2 * half, foot = wall / r.Slope;
                int c = _m.Vert(f.At(at, 0, 0), out_, 0, 0, _dress.Gable);
                _m.Vert(f.At(at, wall, 0), out_, 0, wall, _dress.Gable);
                _m.Vert(f.At(at, wall, -foot), out_, foot, wall, _dress.Gable);
                _m.Face(c, c + 1, c + 2);
                Float3 P(double v, double w, double lift) => f.At(half + s * v, wall + DormerPeak - v * slope + lift, w);
                _m.Quad(P(0, Lip, Deep), P(wide, Lip, Deep), P(wide, -back, Deep), P(0, -back, Deep), up, out_, Snow);
                _m.Quad(P(wide, Lip, Deep), P(wide, -back, Deep), P(wide, -back, -0.08), P(wide, Lip, -0.08), out_, f.Out, Snow);
                _m.Quad(P(0, Lip, Deep), P(wide, Lip, Deep), P(wide, Lip, 0), P(0, Lip, 0), f.Out, out_, Snow);
                _m.Quad(P(0, Lip + 0.02, 0), P(wide, Lip + 0.02, 0), P(wide, Lip + 0.02, -0.18), P(0, Lip + 0.02, -0.18), f.Out, out_,
                    _dress.Timber);
            }
        }
    }
}
