using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// A Vail village building in real materials: a stone ground floor, stucco over it with pale quoins and window surrounds,
    /// paned casements set back in the wall, sawn-board timber balconies, and a deep-eaved timber roof under its snow. From a
    /// photo of Lionshead Village (docs/research/real-structures.md), so part sizes are estimated. It stands on the same
    /// footprint, to the same eaves and ridge, as <see cref="BuildingMesh"/>'s plain one, whose collider it keeps.
    /// </summary>
    public sealed partial class VillageKit
    {
        const double Storey = 3.2, Bay = 3.1, CornerRoom = 0.75, Reveal = 0.17, WindowHalf = 0.62;
        /// <summary>walls shorter than this (m) are plain; ones longer than BalconyWall get a balcony</summary>
        const double MinWall = 3, BalconyWall = 10;

        static readonly Coat Stucco = Coat.Of(Surface.Stucco, "#cbb084"), Pale = Coat.Of(Surface.Stucco, "#d9d3c5"),
            Stone = Coat.Of(Surface.Stone, "#a99d88"), Cap = Coat.Of(Surface.Concrete, "#bdb6a7"),
            Timber = Coat.Of(Surface.Timber, "#5b4434"), TimberDark = Coat.Of(Surface.Timber, "#463428"),
            Sash = Coat.Of(Surface.Enamel, "#dedad0", true), Boards = Coat.Of(Surface.Siding, "#77593f"),
            Pane = Coat.Of(Surface.Glass, "#1a2228", true), Curtain = Coat.Of(Surface.Glass, "#7d776a", true),
            Door = Coat.Of(Surface.Timber, "#4a3022");

        readonly BuiltMesh _m;
        readonly List<double[]> _pts;
        readonly double _ox, _oy, _ground, _bottom, _top;
        readonly Random _pick;

        static readonly Float3 Up = new Float3(0, 1, 0);

        /// <param name="pts">the footprint, counter-clockwise, pack metres</param>
        /// <param name="bottom">how far down the walls go, `ground` the highest ground round it and `top` its eaves (pack z)</param>
        VillageKit(List<double[]> pts, double bottom, double ground, double top, double finest)
        {
            _m = new BuiltMesh(finest);
            _pts = pts;
            (_ox, _oy, _ground) = (pts[0][0], pts[0][1], ground);
            _bottom = bottom - ground;
            _top = top - ground;
            _pick = new Random((int)Math.Floor(_ox) * 7919 ^ (int)Math.Floor(_oy)); // the same building looks the same every run
        }

        /// <summary>the building about `origin` (pack metres), its first corner at the highest ground</summary>
        public static BuiltMesh Build(List<double[]> pts, double area, double bottom, double ground, double top, double pitch,
            out (double x, double y, double z) origin, double finest = 0)
        {
            var kit = new VillageKit(pts, bottom, ground, top, finest);
            origin = (kit._ox, kit._oy, ground);
            for (int i = 0; i < pts.Count; i++) kit.Wall(pts[i], pts[(i + 1) % pts.Count]);
            kit.Roof(new RoofBox(pts, area), pitch);
            return kit._m;
        }

        Float3 At(double x, double y, double z) => new Float3((float)(x - _ox), (float)z, (float)(y - _oy));

        /// <summary>one wall seen from outside: u m to the right of its left corner, y m over the ground, w m out from it</summary>
        readonly struct Face
        {
            public readonly Float3 Foot, Right, Out;
            public readonly double Long;

            public Face(Float3 foot, Float3 right, Float3 front, double wide) { Foot = foot; Right = right; Out = front; Long = wide; }

            public Float3 At(double u, double y, double w) => Foot + Right * (float)u + Up * (float)y + Out * (float)w;
        }

        void Wall(double[] a, double[] c)
        {
            double ex = c[0] - a[0], ey = c[1] - a[1], len = Geom2D.Length(ex, ey);
            if (len < 1e-3) return;
            var f = new Face(At(a[0], a[1], 0), new Float3((float)(ex / len), 0, (float)(ey / len)), new Float3((float)(ey / len), 0,
                (float)(-ex / len)), len);
            int storeys = Math.Max(1, (int)Math.Floor(_top / Storey + 0.5));
            double high = _top / storeys;
            Sheet(f, 0, len, _bottom, 0, Stone, 0.8);
            int bays = len < MinWall ? 0 : Math.Max(1, (int)Math.Floor((len - 2 * CornerRoom) / Bay));
            if (bays > 0 && !_m.Shows(2 * WindowHalf)) { Blurred(f, len, bays, storeys, high); return; }
            for (int k = 0; k < storeys; k++)
            {
                bool ground = k == 0 && storeys > 1, last = k == storeys - 1;
                var coat = ground ? Stone : Stucco;
                double y0 = k * high;
                if (bays == 0) { Sheet(f, 0, len, y0, y0 + high, coat, 1, last ? 0.72 : 1); continue; }
                var (from, to) = Balcony(len, bays, k, storeys);
                double room = CornerRoom, wide = (len - 2 * room) / bays;
                Sheet(f, 0, room, y0, y0 + high, coat, 1, last ? 0.72 : 1);
                Sheet(f, len - room, len, y0, y0 + high, coat, 1, last ? 0.72 : 1);
                for (int i = 0; i < bays; i++)
                {
                    bool onto = i >= from && i < to, door = ground && len > 14 && i == bays / 2;
                    double half = ground ? door ? 0.85 : 0.95 : onto ? 0.75 : WindowHalf;
                    double sill = door ? 0.02 : ground ? 0.75 : onto ? 0.06 : 0.85, head = ground ? 2.55 : 2.4;
                    Opening(f, room + i * wide, wide, y0, high, half, sill, head, coat, last, door, ground);
                }
                if (to > from) Deck(f, room + from * wide + 0.2, room + to * wide - 0.2, y0, wide);
            }
            if (len < MinWall) return;
            // a stone cap over the ground floor, a pale course at the next one, and quoins up both corners
            if (storeys > 1) Rib(f, 0, len, high - 0.02, 0.17, 0.09, Cap);
            for (int k = 2; k < storeys; k++)
                if (_m.Shows(0.045)) Rib(f, 0, len, k * high - 0.05, 0.14, 0.045, Pale);
                else Sheet(f, 0, len, k * high - 0.05, k * high + 0.09, Pale, 1, 1, 0.045);
            if (!_m.Shows(0.38))
                foreach (double u in new[] { 0, len - 0.44 }) Sheet(f, u, u + 0.44, high + 0.16, _top, Pale, 1, 1, 0.04);
            else for (double y = high + 0.16; y + 0.3 < _top; y += 0.42)
                foreach (bool right in new[] { false, true })
                {
                    double q = ((int)Math.Round(y / 0.42) & 1) == 0 ? 0.52 : 0.36;
                    Slab(f, right ? len - q : 0, right ? len : q, y, y + 0.38, 0.04, Pale);
                }
        }

        /// <summary>
        /// a wall from so far off that its windows are under a pixel: the stone and the stucco, each the mean colour of all
        /// that is on it, behind the balconies
        /// </summary>
        void Blurred(Face f, double len, int bays, int storeys, double high)
        {
            double floor = storeys > 1 ? high : 0, wide = (len - 2 * CornerRoom) / bays;
            for (int k = 1; k < storeys; k++)
            {
                var (from, to) = Balcony(len, bays, k, storeys);
                if (to > from) Deck(f, CornerRoom + from * wide + 0.2, CornerRoom + to * wide - 0.2, k * high, wide);
            }
            // the shares of a wall its windows' surrounds and glass take, by their sizes in Opening
            const double Trim = 0.1, Glass = 0.19;
            var glass = Pane.Mixed(Curtain, 0.28).Mixed(Sash, 0.35);
            if (storeys > 1) Sheet(f, 0, len, 0, floor, Stone.Mixed(Cap, Trim).Mixed(Pane, Glass));
            Sheet(f, 0, len, floor, _top, Stucco.Mixed(Pale, Trim).Mixed(glass, Glass), 1, 0.86);
        }

        /// <summary>the bays of storey `k` a balcony runs across: most of the first floor's, one or two in the middle above</summary>
        static (int from, int to) Balcony(double len, int bays, int k, int storeys)
        {
            if (k == 0 || storeys < 2 || len < BalconyWall) return (0, 0);
            int run = k % 2 == 1 ? Math.Max(1, bays - 2) : 1 + bays % 2;
            int from = (bays - run) / 2;
            return (from, from + run);
        }

        void Sheet(Face f, double u0, double u1, double y0, double y1, Coat c, double shadeLow = 1, double shadeHigh = 1, double w = 0)
        {
            if (u1 - u0 < 1e-4 || y1 - y0 < 1e-4) return;
            _m.Quad(f.At(u0, y0, w), f.At(u1, y0, w), f.At(u1, y1, w), f.At(u0, y1, w), f.Out, f.Right, c, u0, y0, shadeLow, shadeHigh);
        }

        /// <summary>a flat block standing `proud` m off the wall: its face and its four edges, no back</summary>
        void Slab(Face f, double u0, double u1, double y0, double y1, double proud, Coat c, double back = 0)
        {
            if (!_m.Shows(Math.Min(u1 - u0, y1 - y0))) return;
            Sheet(f, u0, u1, y0, y1, c, 1, 1, proud);
            if (!_m.Shows(proud - back)) return;
            void Edge(double ua, double ya, double ub, double yb, Float3 front) =>
                _m.Quad(f.At(ua, ya, back), f.At(ub, yb, back), f.At(ub, yb, proud), f.At(ua, ya, proud), front, ua == ub ? Up : f.Right,
                    c, ua, ya);
            Edge(u0, y1, u1, y1, Up);
            Edge(u0, y0, u1, y0, -Up);
            Edge(u0, y0, u0, y1, -f.Right);
            Edge(u1, y0, u1, y1, f.Right);
        }

        void Rib(Face f, double u0, double u1, double y, double high, double proud, Coat c) => Slab(f, u0, u1, y, y + high, proud, c);

        /// <summary>one bay of wall with its window or door set back in it</summary>
        void Opening(Face f, double left, double wide, double y0, double high, double half, double sill, double head, Coat wall,
            bool last, bool door, bool ground)
        {
            double mid = left + wide / 2, u0 = mid - half, u1 = mid + half, lo = y0 + sill, hi = y0 + head, over = last ? 0.72 : 1;
            const double T = 0.15;
            var trim = ground ? Cap : Pale;
            var sash = ground ? Timber.Clear() : Sash;
            if (!_m.Shows(Reveal))
            {
                // too far off to see it is set back: the wall whole, the surround and the glass laid on it
                Sheet(f, left, left + wide, y0, y0 + high, wall, 1, over);
                Sheet(f, u0 - T, u1 + T, lo - (door ? 0 : 0.11), hi + 0.2, trim, 1, 1, 0.04);
                if (door) Sheet(f, u0, u1, lo, hi, Door.Clear(), 1, 1, 0.08);
                else Casement(f, u0, u1, lo, hi, 0.08, sash);
                return;
            }
            Sheet(f, left, left + wide, y0, lo, wall);
            Sheet(f, left, u0, lo, hi, wall);
            Sheet(f, u1, left + wide, lo, hi, wall);
            Sheet(f, left, left + wide, hi, y0 + high, wall, 1, over);
            // the reveal: dark at the back, as a deep opening is
            void Side(double ua, double ya, double ub, double yb, Float3 front) =>
                _m.Quad(f.At(ua, ya, 0), f.At(ub, yb, 0), f.At(ub, yb, -Reveal), f.At(ua, ya, -Reveal), front, f.Out, trim.Clear(), 0, 0,
                    0.9, 0.5);
            Side(u0, lo, u0, hi, f.Right);
            Side(u1, lo, u1, hi, -f.Right);
            Side(u0, hi, u1, hi, -Up);
            Side(u0, lo, u1, lo, Up);
            Slab(f, u0 - T, u0, lo, hi, 0.05, trim);
            Slab(f, u1, u1 + T, lo, hi, 0.05, trim);
            Slab(f, u0 - T - 0.04, u1 + T + 0.04, hi, hi + 0.2, 0.075, trim);
            if (!door && sill > 0.2) Slab(f, u0 - T - 0.05, u1 + T + 0.05, lo - 0.11, lo, 0.15, trim);
            if (door) { Leaves(f, u0, u1, lo, hi); return; }
            Casement(f, u0, u1, lo, hi, -Reveal, sash);
        }

        /// <summary>glass behind a paned sash: a pair of leaves, each three panes high</summary>
        void Casement(Face f, double u0, double u1, double lo, double hi, double back, Coat sash)
        {
            bool drawn = _pick.NextDouble() < 0.28;
            double k = 0.75 + 0.5 * _pick.NextDouble();
            const double R = 0.075, B = 0.032;
            if (!_m.Shows(Math.Min(u1 - u0, hi - lo))) return;
            // bars too fine for this level leave their share of colour in the glass, so the window keeps its brightness
            double wide = u1 - u0, tall = hi - lo, frame = 1 - (wide - 3.4 * R) * (tall - 2 * R) / (wide * tall);
            if (!_m.Shows(R) && _m.Shows(0.2))
            {
                // a light frame round two dark panes
                var pane = (drawn ? Curtain : Pane).Times(k);
                double post = (u0 + u1) / 2;
                Sheet(f, u0, u1, lo, hi, sash, 1, 1, back);
                foreach (var (a, b) in new[] { (u0 + R, post - 0.7 * R), (post + 0.7 * R, u1 - R) })
                    Sheet(f, a, b, lo + R, hi - R, pane, 1, drawn ? 0.75 : 1, back + 0.045);
                return;
            }
            double lost = !_m.Shows(R) ? frame + 2 * B / tall : !_m.Shows(B) ? 2 * B / tall : 0;
            Sheet(f, u0, u1, lo, hi, (drawn ? Curtain : Pane).Times(k).Mixed(sash, lost), 1, drawn ? 0.75 : 1, back);
            if (!_m.Shows(R)) return;
            double w = back + 0.045;
            Sheet(f, u0, u0 + R, lo, hi, sash, 1, 1, w);
            Sheet(f, u1 - R, u1, lo, hi, sash, 1, 1, w);
            Sheet(f, u0 + R, u1 - R, lo, lo + R, sash, 1, 1, w);
            Sheet(f, u0 + R, u1 - R, hi - R, hi, sash, 1, 1, w);
            double mid = (u0 + u1) / 2;
            Sheet(f, mid - R * 0.7, mid + R * 0.7, lo + R, hi - R, sash, 1, 1, w + 0.006);
            if (_m.Shows(B)) foreach (double t in new[] { 1 / 3.0, 2 / 3.0 })
            {
                double y = lo + (hi - lo) * t;
                Sheet(f, u0 + R, mid - R * 0.7, y - B / 2, y + B / 2, sash, 1, 1, w - 0.01);
                Sheet(f, mid + R * 0.7, u1 - R, y - B / 2, y + B / 2, sash, 1, 1, w - 0.01);
            }
        }

        /// <summary>a pair of plank doors, glazed in their upper half</summary>
        void Leaves(Face f, double u0, double u1, double lo, double hi)
        {
            double mid = (u0 + u1) / 2, w = -Reveal + 0.02;
            foreach (var (a, b) in new[] { (u0, mid - 0.01), (mid + 0.01, u1) })
            {
                Slab(f, a, b, lo, hi, w, Door.Clear(), -Reveal);
                Sheet(f, a + 0.14, b - 0.14, lo + 1.15, hi - 0.18, Pane, 1, 1, w + 0.008);
            }
            _m.Box(f.At(mid + 0.09, lo + 1.02, w + 0.05), f.Right * 0.03f, Up * 0.3f, f.Out * 0.05f, Coat.Of(Surface.Galvanized,
                "#b0a48c", true));
        }

        /// <summary>a timber balcony from u0 to u1 at floor height y: carved brackets, plank deck, sawn-board front and rails</summary>
        void Deck(Face f, double u0, double u1, double y, double bay)
        {
            const double Out = 1.25, High = 1.02;
            double floor = y + 0.02, mid = (u0 + u1) / 2, wide = u1 - u0;
            _m.Box(f.At(mid, floor - 0.06, Out / 2), f.Right * (float)wide, f.Out * (float)Out, Up * 0.1f, Timber);
            _m.Box(f.At(mid, floor - 0.13, Out - 0.04), f.Right * (float)(wide + 0.06), Up * 0.26f, f.Out * 0.09f, Timber, 0.015);
            int brackets = Math.Max(1, (int)Math.Round(wide / bay));
            for (int i = 0; i <= brackets; i++)
            {
                double u = u0 + 0.12 + i * (wide - 0.24) / brackets;
                _m.Box(f.At(u, floor - 0.22, Out / 2 - 0.05), f.Right * 0.16f, Up * 0.22f, f.Out * (float)(Out - 0.02), TimberDark, 0.02);
                _m.Beam(f.At(u, floor - 1.0, 0.04), f.At(u, floor - 0.3, Out - 0.42), 0.14, 0.16, Up, TimberDark, 0.02);
                _m.Box(f.At(u, floor + High / 2, Out - 0.06), f.Right * 0.11f, Up * (float)(High + 0.08), f.Out * 0.11f, Timber, 0.012);
            }
            void Rail(double ua, double wa, double ub, double wb)
            {
                Float3 a = f.At(ua, 0, wa), b = f.At(ub, 0, wb), along = (b - a).Normalized, front = BuiltMesh.Cross(along, Up);
                double l = (b - a).Magnitude;
                foreach (var (h, deep, thick) in new[] { (High, 0.08, 0.14), (High - 0.17, 0.07, 0.06), (0.14, 0.07, 0.06) })
                    _m.Beam(a + Up * (float)(floor + h), b + Up * (float)(floor + h), thick, deep, Up, Timber, h == High ? 0.012 : 0);
                if (!_m.Shows(0.11))
                {
                    // far off, the boards, their gaps between them and the wall behind are one colour
                    foreach (int s in new[] { -1, 1 })
                    {
                        Float3 o = front * (0.02f * s), lo = Up * (float)(floor - 0.05), hi = Up * (float)(floor + High + 0.04);
                        _m.Quad(a + lo + o, b + lo + o, b + hi + o, a + hi + o, front * s, Up, Boards.Clear().Mixed(Stucco,
                            0.15).Times(0.68));
                    }
                    return;
                }
                int n = Math.Max(1, (int)(l / 0.17));
                for (int i = 0; i < n; i++)
                {
                    var foot = a + along * (float)((i + 0.5) * l / n);
                    Float3 r = along * 0.055f, lo = foot + Up * (float)(floor + 0.1), hi = foot + Up * (float)(floor + High - 0.1);
                    foreach (int s in new[] { -1, 1 })
                    {
                        var o = front * (0.012f * s);
                        _m.Quad(lo - r + o, lo + r + o, hi + r + o, hi - r + o, front * s, Up, Boards.Clear(), i * 0.37, 0);
                    }
                }
            }
            Rail(u0 + 0.06, Out - 0.06, u1 - 0.06, Out - 0.06);
            Rail(u0 + 0.06, 0, u0 + 0.06, Out - 0.06);
            Rail(u1 - 0.06, 0, u1 - 0.06, Out - 0.06);
        }
    }
}
