using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The lifts' cut lines: which trees would reach a chair, a cabin or a rider on a tow, on either rope. It reads trees on
    /// the bare ground, so they do not come and go with the snowpack, and ropes built from the pack alone, so a cell comes
    /// out the same whatever terrain has loaded.
    /// </summary>
    public sealed class LiftCut
    {
        /// <summary>
        /// kept clear of a swinging carrier, to each side and below it (m), and the least it swings to a side (rad): the French
        /// ropeway authority's guide RM2 v3, A3-7.4.1.1 and A3-7.4
        /// </summary>
        const double Clearance = 1.5, Swing = 0.2;
        /// <summary>half a cabin's width with its ski racks, half a T-bar's, and half a carpet's with its rails (m, LiftKit)</summary>
        const double CabinHalf = 1.27, TowHalf = 0.6, CarpetHalf = 0.88;
        /// <summary>a cabin's bottom below its floor, and a seated rider's skis below the seat (m; the skis RM2 A3-7.2.1.1)</summary>
        const double FloorThick = 0.05, SkisBelowSeat = 0.5;
        /// <summary>half a carrier's length: it hangs level, so on a slope its uphill end is as low as the rope this far down (m)</summary>
        const double HalfLong = LiftRuntime.CABIN_D / 2;

        readonly List<Rope> _ropes = new List<Rope>();
        readonly SpeciesRule _species;
        readonly bool _drawn, _legacy;

        /// <param name="drawnCrowns">the records hold the crown to draw (the pack has crown widths)</param>
        /// <param name="legacy">the pack is from before the tree species (<see cref="TreeGenerator.Legacy"/>)</param>
        public LiftCut(IEnumerable<LiftFeature> lifts, PackContract contract, bool drawnCrowns, bool legacy)
        {
            (_species, _drawn, _legacy) = (contract.Species, drawnCrowns, legacy);
            foreach (var f in lifts)
            {
                if (f.Stations == null || f.Stations.Length < 2) continue;
                var line = LiftRuntime.Build(f, (x, y) => double.NaN, contract.LiftTowers);
                var (half, drop) = Carrier(line);
                // a rider on the snow meets a tree of any height; without the pack's towers the cable's height is a guess
                bool anyHeight = drop == 0 || !(f.Towers?.Length > 0);
                double side = half + Swing * drop + Clearance, under = anyHeight ? double.PositiveInfinity : drop + Clearance;
                _ropes.Add(new Rope(line, 1, side, under));
                if (line.gauge > 0) _ropes.Add(new Rope(line, -1, side, under));
            }
        }

        public static LiftCut Of(PackReader pack, PackContract contract) =>
            new LiftCut(pack.Features.Lifts, contract, CrownWidths.Of(pack.Meta, contract.WidthStep) != null, !pack.Meta.HasTreeSpecies);

        /// <summary>half a carrier's width, and how far it hangs below the rope (m; 0: it runs on the snow)</summary>
        static (double half, double drop) Carrier(LiftRuntime line) => line.kind switch
        {
            LiftKind.gondola => (CabinHalf, FloorThick - LiftRuntime.CABIN_FLOOR_Y),
            LiftKind.chair => (LiftRuntime.ChairWidth(line.seats) / 2, LiftRuntime.SEAT_DROP + SkisBelowSeat),
            LiftKind.surface => (TowHalf, 0),
            _ => (CarpetHalf, 0),
        };

        /// <summary>
        /// The tree records (<see cref="PackReader.RecordFloats"/> each, not yet sunk into the snow) that stand clear of every
        /// lift, in their order; <paramref name="records"/> itself when all do
        /// </summary>
        public float[] Clear(float[] records)
        {
            const int k = PackReader.RecordFloats;
            float[] kept = null;
            int n = 0;
            for (int o = 0; o < records.Length; o += k)
            {
                if (Stands(records, o)) { kept ??= Before(records, o); continue; }
                if (kept != null) Array.Copy(records, o, kept, n, k);
                n += k;
            }
            if (kept == null) return records;
            Array.Resize(ref kept, n);
            return kept;
        }

        static float[] Before(float[] records, int end)
        {
            var kept = new float[records.Length];
            Array.Copy(records, kept, end);
            return kept;
        }

        /// <summary>record o stands in the way of a lift</summary>
        bool Stands(float[] d, int o)
        {
            double x = d[o], y = d[o + 1], h = d[o + 3];
            int species = TreeSpecies.SpeciesFor(d[o + 5], x, y, _legacy);
            return Reaches(x, y, d[o + 2] + h, TreeSpecies.CrownRadius(_species, species, h, d[o + 4], _drawn));
        }

        /// <summary>a tree at (x, y) whose top is at this height, its boughs `crown` m out, comes too near what hangs on a rope</summary>
        public bool Reaches(double x, double y, double top, double crown)
        {
            foreach (var rope in _ropes) if (rope.Meets(x, y, top, crown)) return true;
            return false;
        }

        /// <summary>one rope on the map, its straight pieces found by 32 m bins</summary>
        sealed class Rope
        {
            const double Bin = 32;

            readonly (double x, double y, double z)[] _at;
            /// <summary>the first and last piece that touch a bin</summary>
            readonly Dictionary<(int, int), (int first, int last)> _bins = new Dictionary<(int, int), (int, int)>();
            readonly double _side, _under;
            readonly double _minX = double.MaxValue, _minY = double.MaxValue, _maxX = double.MinValue, _maxY = double.MinValue;

            /// <param name="side">how near the rope a crown may come on the map (m)</param>
            /// <param name="under">how far below the rope a tree's top must stay (m)</param>
            public Rope(LiftRuntime line, int which, double side, double under)
            {
                (_side, _under) = (side, under);
                _at = new (double, double, double)[line.curve.Length];
                for (int i = 0; i < _at.Length; i++)
                {
                    var p = _at[i] = line.Beside(i, line.RopeAt(which));
                    (_minX, _maxX) = (Math.Min(_minX, p.x), Math.Max(_maxX, p.x));
                    (_minY, _maxY) = (Math.Min(_minY, p.y), Math.Max(_maxY, p.y));
                }
                for (int i = 0; i + 1 < _at.Length; i++)
                {
                    var (p, q) = (_at[i], _at[i + 1]);
                    for (int by = At(Math.Min(p.y, q.y)); by <= At(Math.Max(p.y, q.y)); by++)
                        for (int bx = At(Math.Min(p.x, q.x)); bx <= At(Math.Max(p.x, q.x)); bx++)
                            _bins[(bx, by)] = _bins.TryGetValue((bx, by), out var had) ? (had.first, i) : (i, i);
                }
            }

            static int At(double v) => (int)Math.Floor(v / Bin);

            /// <summary>the rope's height is read at its point nearest the trunk, where the tree is tallest</summary>
            public bool Meets(double x, double y, double top, double crown)
            {
                double r = _side + crown;
                if (x < _minX - r || x > _maxX + r || y < _minY - r || y > _maxY + r) return false;
                int first = int.MaxValue, last = -1;
                for (int by = At(y - r); by <= At(y + r); by++)
                    for (int bx = At(x - r); bx <= At(x + r); bx++)
                        if (_bins.TryGetValue((bx, by), out var b)) (first, last) = (Math.Min(first, b.first), Math.Max(last, b.last));
                double nearest = r * r, z = double.PositiveInfinity;
                for (int i = first; i <= last; i++)
                {
                    var (p, q) = (_at[i], _at[i + 1]);
                    double ex = q.x - p.x, ey = q.y - p.y, l2 = ex * ex + ey * ey;
                    double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((x - p.x) * ex + (y - p.y) * ey) / l2)) : 0;
                    double dx = x - p.x - ex * t, dy = y - p.y - ey * t, d2 = dx * dx + dy * dy;
                    if (d2 < nearest)
                        (nearest, z) = (d2, p.z + (q.z - p.z) * t - HalfLong * Math.Abs(q.z - p.z) / Math.Max(1e-6, Math.Sqrt(l2)));
                }
                return nearest < r * r && top > z - _under;
            }
        }
    }
}
