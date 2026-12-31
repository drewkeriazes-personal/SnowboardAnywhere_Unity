using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>the woodwork close by: window surrounds, brackets and rails, rafters, trusses and chimney pots</summary>
    public sealed partial class BuildingKit
    {
        const double RafterEvery = 1.4;

        public void Near()
        {
            if (_p.Canopy || _p.Round) return;
            foreach (var f in _faces)
            {
                if (f.Long < MinWall) continue;
                Facade low = Grid(f, true), up = Grid(f, false);
                for (int k = 0; k < _storeys; k++)
                    for (int i = 0; i < up.Bays; i++)
                        Surround(f, k == 0 ? low : up, i, k, k == 0 && _dress.OwnFloor);
                if (_dress.OwnFloor && _storeys > 1) Slab(f, 0, f.Long, _high - 0.02, _high + 0.15, 0.08, Cap);
            }
            foreach (var (f, storey, from, to) in Balconies()) Brackets(f, storey, from, to);
            if (_p.Flat) { Corbels(); return; }
            var r = new Slopes(this);
            Rafters(r);
            if (_dress.Truss && r.Rise > 3 && r.Eaves > 0.6) foreach (int end in new[] { -1, 1 }) Truss(r, end);
            foreach (var (u, v, top) in Chimneys(r))
                foreach (double at in new[] { -0.36, 0.36 })
                    _m.Turned(r.On(u + at, v, top + 0.2), Up, new[] { (0.15, 0.0), (0.13, 0.42), (0.17, 0.44), (0.17, 0.5), (0.0, 0.5) },
                        10, Pot);
        }

        /// <summary>the lintel, the sill and the jambs the shader paints, standing out of the wall, or a pair of shutters</summary>
        void Surround(Face f, Facade g, int bay, int storey, bool onStone)
        {
            if (g.Kind == FacadeKind.None) return;
            var (half, foot, head, around) = g.Opening(bay, storey);
            double mid = (bay + 0.5) * g.Bay, y = storey * g.High, lo = y + foot, hi = y + head;
            const double Proud = 0.045;
            bool shutters = g.Kind == FacadeKind.Shuttered, door = g.Door(bay, storey);
            var paint = Facade.Paints[g.Paint];
            double side = shutters ? around * 0.4 : around;
            Slab(f, mid - half - side - 0.03, mid + half + side + 0.03, hi, hi + 0.2, 0.07, paint.Trim);
            if (!door) Slab(f, mid - half - side - 0.04, mid + half + side + 0.04, lo - 0.1, lo, onStone ? 0.16 : 0.12, paint.Trim);
            foreach (int s in new[] { -1, 1 })
            {
                double a = mid + s * half, b = mid + s * (half + side);
                Slab(f, Math.Min(a, b), Math.Max(a, b), lo, hi, Proud, paint.Trim, shutters ? s : 0);
                if (!shutters) continue;
                (a, b) = (mid + s * (half + side), mid + s * (half + 0.58));
                Slab(f, Math.Min(a, b), Math.Max(a, b), lo - 0.05, hi + 0.05, Proud, paint.Leaf, -s);
            }
        }

        void Brackets(Face f, int storey, double u0, double u1)
        {
            double y = storey * _high, wide = u1 - u0;
            int n = Math.Max(1, (int)Math.Round(wide / 2.6));
            var timber = _dress.Timber;
            for (int i = 0; i <= n; i++)
            {
                double u = u0 + 0.12 + i * (wide - 0.24) / n;
                _m.Box(f.At(u, y - 0.23, Reach / 2 - 0.05), f.Right * 0.16f, Up * 0.22f, f.Out * (float)(Reach - 0.02), timber);
                _m.Beam(f.At(u, y - 1.0, 0.04), f.At(u, y - 0.3, Reach - 0.42), 0.14, 0.16, Up, timber);
                _m.Box(f.At(u, y + Rail / 2, Reach - 0.08), f.Right * 0.11f, Up * (float)(Rail + 0.06), f.Out * 0.11f, timber);
            }
            _m.Box(f.At((u0 + u1) / 2, y + Rail + 0.02, Reach), f.Right * (float)(wide + 0.14), Up * 0.08f, f.Out * 0.16f, timber);
            foreach (double u in new[] { u0, u1 })
                _m.Box(f.At(u, y + Rail + 0.02, Reach / 2), f.Out * (float)Reach, Up * 0.08f, f.Right * 0.14f, timber);
        }

        /// <summary>rafter tails under a gable's eaves</summary>
        void Rafters(Slopes r)
        {
            var box = _p.Box;
            double len = box.U1 - box.U0;
            if (r.Eaves < 0.5) return;
            int n = Math.Max(1, (int)Math.Round(len / RafterEvery));
            for (int i = 0; i <= n; i++)
                foreach (int s in new[] { -1, 1 })
                {
                    double u = box.U0 + 0.1 + i * (len - 0.2) / n;
                    _m.Beam(r.Roof(u, s * (box.Half - 0.05), -Board - 0.08), r.Roof(u, s * (box.Half + r.Eaves - 0.12), -Board - 0.08),
                        0.12, 0.18, Up, _dress.Timber);
                }
        }

        /// <summary>beam ends under a flat roof's skirt</summary>
        void Corbels()
        {
            if (_p.Style == BuildingStyle.Utility) return;
            double y = _height - SkirtSnow - Board - 0.3;
            foreach (var f in _faces)
            {
                if (f.Long < MinWall) continue;
                int n = Math.Max(1, (int)Math.Round(f.Long / RafterEvery));
                for (int i = 0; i <= n; i++)
                    _m.Box(f.At(0.15 + i * (f.Long - 0.3) / n, y, 0.25), f.Right * 0.13f, Up * 0.2f, f.Out * 0.5f, _dress.Timber);
            }
        }

        /// <summary>an open timber truss out at the gable's edge</summary>
        void Truss(Slopes r, int end)
        {
            var box = _p.Box;
            double high = r.Rise - Board, tie = high * 0.55, reach = box.Half * (1 - 0.55) - 0.1;
            double u = end < 0 ? box.U0 - r.Eaves + 0.15 : box.U1 + r.Eaves - 0.15;
            Float3 P(double v, double y) => r.On(u, v, _height + y);
            _m.Beam(P(-reach, tie), P(reach, tie), 0.16, 0.26, Up, _dress.Timber);
            _m.Beam(P(0, tie - 0.35), P(0, high - 0.05), 0.2, 0.2, r.Across, _dress.Timber);
            foreach (int s in new[] { -1, 1 })
                _m.Beam(P(0, tie + 0.05), P(s * reach * 0.52, tie + (high - tie) * 0.44), 0.14, 0.16, Up, _dress.Timber);
        }
    }
}
