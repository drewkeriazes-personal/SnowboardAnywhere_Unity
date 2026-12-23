using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>the village building's roof: rafters and boards under deep eaves, shakes, the winter's snow, dormers and
    /// chimneys</summary>
    public sealed partial class VillageKit
    {
        const double Eaves = 1.3, Verge = 1.15, SnowDeep = 0.42, DormerEvery = 7.5;

        static readonly Coat Shakes = Coat.Of(Surface.Shingle, "#6a5d52"), Soffit = Coat.Of(Surface.Siding, "#7a5d44", true),
            Snow = Coat.Of(Surface.Snow, "#eef2f7");

        void Roof(RoofBox box, double pitch)
        {
            double rise = box.Rise(pitch), slope = rise / box.Half, ridge = _top + rise;
            Float3 On(double u, double v, double y) { var p = box.At(u, v); return At(p[0], p[1], y); }
            var along = new Float3((float)box.Along.x, 0, (float)box.Along.y);
            var across = new Float3((float)box.Across.x, 0, (float)box.Across.y);
            double u0 = box.U0 - Verge, u1 = box.U1 + Verge, len = u1 - u0, mid = (u0 + u1) / 2;
            float cos = (float)(1 / Math.Sqrt(1 + slope * slope)), sin = (float)(slope * cos);
            double run = (box.Half + Eaves) / cos;
            foreach (int s in new[] { -1, 1 })
            {
                // down the slope from the ridge, and square out of it
                Float3 down = across * (s * cos) - Up * sin, face = across * (s * sin) + Up * cos;
                Float3 top = On(mid, box.Mid, ridge), half = top + down * (float)(run / 2);
                if (_m.Shows(Verge)) _m.Box(half + face * -0.06f, along * (float)len, down * (float)run, face * 0.12f, Soffit);
                _m.Keep = _m.Finest < 0.3; // its edge is the thin pale line along the eaves
                _m.Box(half + face * 0.04f, along * (float)(len + 0.1), down * (float)(run + 0.06), face * 0.08f, Shakes);
                _m.Keep = false;
                double held = run - 0.22;
                _m.Extrude(top - along * (float)(len / 2 - 0.12) + down * (float)(held / 2 - 0.1) + face * (float)(0.08 + SnowDeep / 2),
                    along * (float)(len - 0.24),
                    down, face, BuiltMesh.Rounded(0, 0, held + 0.2, SnowDeep, 0.2, 4), Snow);
                int rafters = (int)Math.Round((len - 0.4) / 1.25);
                for (int i = 0; i <= rafters; i++)
                {
                    var at = On(u0 + 0.2 + i * (len - 0.4) / rafters, box.Mid, ridge) + face * -0.22f;
                    _m.Beam(at + down * (float)((box.Half - 0.1) / cos), at + down * (float)(run - 0.1), 0.13, 0.22, face, TimberDark,
                        0.015);
                }
                _m.Box(top + down * (float)(run + 0.03) + face * -0.07f, along * (float)len, face * 0.24f, down * 0.05f, Timber);
                foreach (double u in new[] { u0, u1 })
                {
                    var end = On(u, box.Mid, ridge) + along * (u == u0 ? 0.03f : -0.03f);
                    _m.Beam(end + face * -0.14f, end + down * (float)run + face * -0.14f, 0.09, 0.42, face, Timber, 0.015);
                }
                Dormers(box, On, s, slope, ridge, along, across * s);
            }
            foreach (int e in new[] { -1, 1 }) Gable(box, On, e, ridge, along * e, across);
            // the boards closing the roof's foot where the walls stand in from its rectangle
            _m.Quad(On(box.U0, box.V0, _top), On(box.U1, box.V0, _top), On(box.U1, box.V1, _top), On(box.U0, box.V1, _top), -Up, along,
                Soffit);
            Chimney(On, box.U0 + 0.27 * (box.U1 - box.U0), box.Mid + 0.22 * box.Half, _top, ridge + 1.5, along, across);
            if (box.U1 - box.U0 > 28) Chimney(On, box.U0 + 0.74 * (box.U1 - box.U0), box.Mid - 0.22 * box.Half, _top, ridge + 1.3, along,
                across);
        }

        /// <summary>a gable end: board-clad above the eaves, a window pair, and an open timber truss out at the verge</summary>
        void Gable(RoofBox box, Func<double, double, double, Float3> on, int end, double ridge, Float3 front, Float3 across)
        {
            double u = end < 0 ? box.U0 : box.U1, high = ridge - _top;
            Float3 l = on(u, box.V0, _top), r = on(u, box.V1, _top), top = on(u, box.Mid, ridge);
            int a = _m.Vert(l, front, 0, 0, Boards), b = _m.Vert(r, front, 2 * box.Half, 0, Boards), c = _m.Vert(top, front, box.Half,
                high, Boards, 0.6);
            _m.Face(a, b, c);
            // seen from outside, right is across for one end and against it for the other
            var right = BuiltMesh.Cross(Up, -front);
            var f = new Face(on(u, box.Mid, 0) - right * (float)box.Half, right, front, 2 * box.Half);
            double y = _top + 0.9;
            foreach (double at in box.Half > 5 ? new[] { -1.15, 1.15 } : new[] { 0.0 })
            {
                double mid = box.Half + at, w = 0.6, h = Math.Min(1.7, high * 0.36);
                Casement(f, mid - w, mid + w, y, y + h, 0.02, Sash);
                foreach (int s in new[] { -1, 1 }) Slab(f, mid + s * (w + 0.07) - 0.07, mid + s * (w + 0.07) + 0.07, y, y + h, 0.08,
                    Timber);
                Slab(f, mid - w - 0.18, mid + w + 0.18, y + h, y + h + 0.16, 0.1, Timber);
                Slab(f, mid - w - 0.18, mid + w + 0.18, y - 0.1, y, 0.14, Timber);
            }
            Rib(f, 0, f.Long, _top - 0.16, 0.3, 0.1, Timber);
            // the truss under the verge
            Float3 Out(double v, double over) => on(u, box.Mid + v, _top + over) + front * (float)(Verge - 0.12);
            double tie = high * 0.58, reach = box.Half * (1 - 0.58);
            _m.Beam(Out(-reach, tie), Out(reach, tie), 0.16, 0.26, Up, Timber, 0.02);
            _m.Beam(Out(0, tie - 0.35), Out(0, high - 0.1), 0.2, 0.2, across, Timber, 0.02);
            foreach (int s in new[] { -1, 1 }) _m.Beam(Out(0, tie + 0.05), Out(s * reach * 0.52, tie + (high - tie) * 0.46), 0.14, 0.16,
                Up, Timber, 0.015);
        }

        /// <summary>small gabled windows standing out of the slope, evenly along it</summary>
        void Dormers(RoofBox box, Func<double, double, double, Float3> on, int side, double slope, double ridge, Float3 along,
            Float3 front)
        {
            double room = box.U1 - box.U0 - 5;
            int n = (int)Math.Floor(room / DormerEvery);
            if (n < 1 || box.Half < 6) return;
            const double Half = 1.05, Wall = 1.75, Peak = 0.95, Lip = 0.45;
            double v = box.Half * 0.68, foot = ridge - v * slope;
            for (int i = 0; i < n; i++)
            {
                double u = box.U0 + 2.5 + room * (i + 0.5) / n;
                var right = BuiltMesh.Cross(Up, -front);
                var f = new Face(on(u, box.Mid + side * v, 0) - right * (float)Half, right, front, 2 * Half);
                Slab(f, 0, 2 * Half, foot - 0.1, foot + Wall, 0, Boards, -(Wall + 0.1) / slope);
                int a = _m.Vert(f.At(0, foot + Wall, 0), front, 0, 0, Boards), b = _m.Vert(f.At(2 * Half, foot + Wall, 0), front,
                    2 * Half, 0, Boards);
                _m.Face(a, b, _m.Vert(f.At(Half, foot + Wall + Peak, 0), front, Half, Peak, Boards, 0.7));
                double lo = foot + SnowDeep + 0.2;
                Casement(f, Half - 0.55, Half + 0.55, lo, foot + Wall - 0.12, 0.02, Sash);
                foreach (int s in new[] { -1, 1 }) Slab(f, Half + s * 0.62 - 0.07, Half + s * 0.62 + 0.07, lo - 0.08, foot + Wall - 0.05,
                    0.07, Timber);
                double back = (Wall + Peak) / slope + 0.3, deep = back + Lip;
                float c = (float)(Half / Math.Sqrt(Half * Half + Peak * Peak)), sn = (float)(Peak / Math.Sqrt(Half * Half + Peak * Peak));
                double wide = (Half + 0.32) / c;
                foreach (int s in new[] { -1, 1 })
                {
                    Float3 down = right * (s * c) - Up * sn, face = right * (s * sn) + Up * c;
                    var mid = f.At(Half, foot + Wall + Peak, Lip - deep / 2) + down * (float)(wide / 2);
                    if (_m.Shows(0.09)) _m.Box(mid, front * (float)deep, down * (float)wide, face * 0.09f, Soffit);
                    _m.Extrude(mid - front * (float)(deep / 2) + face * 0.19f - down * 0.03f, front * (float)(deep - 0.06), down, face,
                        BuiltMesh.Rounded(0, 0, wide + 0.02, 0.28, 0.13, 3), Snow);
                    var tip = f.At(Half, foot + Wall + Peak, Lip + 0.02) - face * 0.05f;
                    _m.Beam(tip, tip + down * (float)wide, 0.05, 0.2, face, Timber);
                }
            }
        }

        void Chimney(Func<double, double, double, Float3> on, double u, double v, double from, double to, Float3 along, Float3 across)
        {
            _m.Box(on(u, v, (from + to) / 2), Up * (float)(to - from), along * 1.7f, across * 1.1f, Stone);
            _m.Box(on(u, v, to + 0.07), Up * 0.14f, along * 1.98f, across * 1.38f, Cap, 0.03);
            foreach (double at in new[] { -0.42, 0.42 })
                _m.Turned(on(u + at, v, to + 0.12), Up, new[] { (0.17, 0.0), (0.15, 0.42), (0.19, 0.44), (0.19, 0.5), (0.0, 0.5) }, 12,
                    Coat.Of(Surface.Enamel, "#4b4642"));
            _m.Extrude(on(u - 0.94, v, to + 0.22), along * 1.88f, across, Up, BuiltMesh.Rounded(0, 0, 1.28, 0.2, 0.1, 3), Snow);
        }
    }
}
