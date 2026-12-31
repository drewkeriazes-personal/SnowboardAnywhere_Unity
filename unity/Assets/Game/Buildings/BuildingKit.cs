using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// Draws one building as its <see cref="BuildingPlan"/> stands. <see cref="Whole"/> is all of it with few triangles, for any
    /// distance: its windows, corners and railings are the shader's (<see cref="Facade"/>). <see cref="Near"/> is the woodwork
    /// that stands on it close by, and never moves its outline.
    /// </summary>
    public sealed partial class BuildingKit
    {
        const double Storey = 3.2, Plinth = 0.45;
        /// <summary>walls shorter than this (m) have no windows; ones longer than BalconyWall can have a balcony</summary>
        const double MinWall = 3, BalconyWall = 8;
        const int MostBalconies = 3;
        /// <summary>a balcony's reach and its railing's height, m</summary>
        const double Reach = 1.25, Rail = 1.05;

        static readonly Float3 Up = new Float3(0, 1, 0);
        static readonly Coat Snow = Coat.Of(Surface.Snow, "#eef2f7"), Cap = Coat.Of(Surface.Concrete, "#bdb6a7"),
            Pot = Coat.Of(Surface.Enamel, "#4b4642");

        readonly BuildingPlan _p;
        readonly BuildingDress _dress;
        readonly BuiltMesh _m;
        readonly double _ox, _oy, _oz, _height, _low;
        readonly int _storeys;
        readonly List<Face> _faces = new List<Face>();
        /// <summary>a storey's height, the last one's ceiling at the eaves</summary>
        readonly double _high;

        /// <param name="origin">the mesh's own zero, pack metres</param>
        public BuildingKit(BuildingPlan plan, BuiltMesh mesh, (double x, double y, double z) origin)
        {
            (_p, _dress, _m) = (plan, plan.Dress, mesh);
            (_ox, _oy, _oz) = (origin.x, origin.y, origin.z);
            (_height, _low) = (plan.Height, plan.Bottom - plan.Ground);
            _storeys = Math.Max(1, (int)Math.Floor(_height / Storey + 0.5));
            _high = _height / _storeys;
            var pts = plan.Points;
            for (int i = 0; i < pts.Count; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % pts.Count];
                double ex = c[0] - a[0], ey = c[1] - a[1], len = Geom2D.Length(ex, ey);
                if (len < 1e-3) continue;
                ex /= len; ey /= len;
                _faces.Add(new Face(At(a[0], a[1], 0), new Float3((float)ex, 0, (float)ey), new Float3((float)ey, 0, (float)-ex), len));
            }
        }

        /// <summary>a pack point at `y` m over the building's own ground, in the mesh</summary>
        Float3 At(double x, double y, double over) => new Float3((float)(x - _ox), (float)(_p.Ground - _oz + over), (float)(y - _oy));

        /// <summary>one wall seen from outside: u m to the right of its left corner, y m over the ground, w m out from it</summary>
        readonly struct Face
        {
            public readonly Float3 Foot, Right, Out;
            public readonly double Long;

            public Face(Float3 foot, Float3 right, Float3 front, double wide) { Foot = foot; Right = right; Out = front; Long = wide; }

            public Float3 At(double u, double y, double w) => Foot + Right * (float)u + Up * (float)y + Out * (float)w;
        }

        /// <param name="shapes">where the pieces Low leaves out go: chimneys, dormers and balconies</param>
        public void Whole(BuiltMesh shapes)
        {
            if (_p.Canopy) { Canopy(); return; }
            if (_p.Round) { Yurt(); return; }
            foreach (var f in _faces) Wall(f);
            if (_p.Flat) FlatRoof(); else Gabled();
            var extra = new BuildingKit(_p, shapes, (_ox, _oy, _oz));
            foreach (var (f, storey, from, to) in Balconies()) extra.Balcony(f, storey, from, to);
            if (!_p.Flat) extra.OnTheRoof();
        }

        /// <summary>the grid of a wall's lower part (a ground floor of its own) or the rest</summary>
        Facade Grid(Face f, bool lower)
        {
            var kind = lower && _dress.OwnFloor || _storeys == 1 ? _dress.Ground : _dress.Upper;
            if (f.Long < MinWall) return new Facade(FacadeKind.None, f.Long, _high, 1, _dress.Paint,
                f.Long < 1.2 ? Corners.None : _dress.Corners);
            int bays = Math.Max(1, Math.Min(Facade.MostBays, (int)Math.Floor(f.Long / _dress.Bay)));
            return new Facade(kind, f.Long / bays, _high, bays, _dress.Paint, _dress.Corners, _dress.Seed);
        }

        double FloorTop => _dress.OwnFloor && _storeys > 1 ? _high : Plinth;

        void Wall(Face f)
        {
            double cut = FloorTop;
            Pane(f, 0, f.Long, _low, cut, _dress.OwnFloor ? _dress.Floor : _dress.Base, Grid(f, true));
            // darker toward the eaves, which no light but the sky's reaches under
            Pane(f, 0, f.Long, cut, _height, _dress.Wall, Grid(f, false), 0, 0.84);
        }

        /// <summary>a flat piece of a wall with its windows, its uv in metres from the wall's foot at its left end</summary>
        void Pane(Face f, double u0, double u1, double y0, double y1, Coat c, Facade windows, double w = 0, double shadeHigh = 1)
        {
            if (u1 - u0 < 1e-4 || y1 - y0 < 1e-4) return;
            int from = _m.Pos.Count;
            _m.Quad(f.At(u0, y0, w), f.At(u1, y0, w), f.At(u1, y1, w), f.At(u0, y1, w), f.Out, f.Right, c, u0, y0, 1, shadeHigh);
            _m.Windows(from, windows);
        }

        /// <summary>the balconies, on the longest walls: most of the first floor's bays, one or two in the middle above</summary>
        List<(Face face, int storey, double from, double to)> Balconies()
        {
            var all = new List<(Face, int, double, double)>();
            if (!_dress.Balconies || _storeys < 2) return all;
            foreach (var f in _faces.Where(f => f.Long >= BalconyWall).OrderByDescending(f => f.Long).Take(2))
            {
                var g = Grid(f, false);
                for (int k = 1; k < _storeys && all.Count < MostBalconies; k++)
                {
                    int run = k % 2 == 1 ? Math.Max(1, Math.Min(g.Bays - 2, 7)) : 1 + g.Bays % 2, first = (g.Bays - run) / 2;
                    all.Add((f, k, first * g.Bay + 0.15, (first + run) * g.Bay - 0.15));
                }
            }
            return all;
        }

        /// <summary>a floor and three sides of boards the shader cuts the gaps between, seen from both sides</summary>
        void Balcony(Face f, int storey, double u0, double u1)
        {
            double y = storey * _high, foot = y - 0.12, high = Rail + 0.12;
            Float3 a = f.At(u0, foot, 0), b = f.At(u1, foot, 0), o = f.Out * (float)Reach;
            _m.Quad(a, b, b + o, a + o, -Up, f.Right, _dress.Soffit, 0, 0, 0.6, 1);
            float deck = 0.14f;
            _m.Quad(a + Up * deck, b + Up * deck, b + o + Up * deck, a + o + Up * deck, Up, f.Right, _dress.Timber);
            Boards(new Face(a + o, f.Right, f.Out, u1 - u0), high);
            Boards(new Face(a, f.Out, -f.Right, Reach), high);
            Boards(new Face(b, f.Out, f.Right, Reach), high);
        }

        void Boards(Face f, double high)
        {
            var grid = new Facade(FacadeKind.Railing, f.Long, high);
            Pane(f, 0, f.Long, 0, high, _dress.Railing, grid);
            // its back, a board's thickness behind
            Pane(new Face(f.Foot, f.Right, -f.Out, f.Long), 0, f.Long, 0, high, _dress.Railing.Times(0.8), grid, 0.02);
        }

        /// <summary>
        /// a board standing `proud` m off the wall: its face and its two long edges, no back and no ends. `against`: the side, -1
        /// left or 1 right, where an upright one meets another as proud, so that edge is not drawn
        /// </summary>
        void Slab(Face f, double u0, double u1, double y0, double y1, double proud, Coat c, int against = 0)
        {
            void Side(Float3 a, Float3 b, Float3 front, Float3 along) =>
                _m.Quad(a, b, b + f.Out * (float)proud, a + f.Out * (float)proud, front, along, c);
            Float3 A(double u, double y) => f.At(u, y, 0);
            _m.Quad(f.At(u0, y0, proud), f.At(u1, y0, proud), f.At(u1, y1, proud), f.At(u0, y1, proud), f.Out, f.Right, c, u0, y0);
            if (u1 - u0 > y1 - y0)
            {
                Side(A(u0, y1), A(u1, y1), Up, f.Right);
                Side(A(u0, y0), A(u1, y0), -Up, f.Right);
                return;
            }
            if (against != -1) Side(A(u0, y0), A(u0, y1), -f.Right, Up);
            if (against != 1) Side(A(u1, y0), A(u1, y1), f.Right, Up);
        }
    }
}
