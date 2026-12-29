using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a drawn tree over the snow: its trunk's and its crown's radius, and where the crown starts and ends (m)</summary>
    public readonly struct SignTree
    {
        public readonly double X, Y, Trunk, Crown, Foot, High;
        /// <summary>the ground it stands on (m; NaN: taken to be on the line it is looked at along)</summary>
        public readonly double Z;
        /// <summary>twigs with no leaves: they cover a sign only from close before it</summary>
        public readonly bool Bare;

        public SignTree(double x, double y, double trunk, double crown = 0, double foot = 0, double high = 20, bool bare = false,
            double z = double.NaN)
        {
            (X, Y, Z, Trunk, Crown, Foot, High, Bare) = (x, y, z, trunk, crown, foot, high, bare);
        }

        /// <summary>how far out it reaches between these heights over the snow: a cone, but for a bare crown</summary>
        public double Reach(double low, double top)
        {
            if (High <= low) return 0;
            double from = Math.Max(Foot, low);
            return from >= top ? Trunk : Math.Max(Trunk, Bare ? Crown : Crown * (High - from) / (High - Foot));
        }
    }

    /// <summary>
    /// The trees the game draws where signs may stand. The mask's canopy says where forest is, over a glade and a cut trail too
    /// (from 10 m data where a resort has no lidar); these say what is really in the way.
    /// </summary>
    public sealed class SignTrees
    {
        /// <summary>the rider's eye, and the lowest panel's foot (m over the snow)</summary>
        const double Eye = 1.7, Panels = 1.45;
        /// <summary>a settled winter's snow round the trunks (m): crowns start that much nearer to it</summary>
        const double Snow = 1.2;
        /// <summary>nothing grows this far before the panels (m): from there on he reads them</summary>
        const double Strip = 9;
        /// <summary>a trunk with its bark and the wire round it (m)</summary>
        const double LeastTrunk = 0.25;
        const double Bin = 8, Widest = 6;
        /// <summary>trees are kept this near the places and the lines they are read along (m)</summary>
        const double Kept = 24;

        readonly Dictionary<(int, int), List<SignTree>> _bins = new Dictionary<(int, int), List<SignTree>>();

        public SignTrees(IEnumerable<SignTree> trees)
        {
            foreach (var t in trees)
            {
                var key = (At(t.X), At(t.Y));
                if (!_bins.TryGetValue(key, out var bin)) _bins[key] = bin = new List<SignTree>();
                bin.Add(t);
            }
        }

        static int At(double v) => (int)Math.Floor(v / Bin);

        /// <summary>the pack's trees near these signs at the full Forest setting (less of it draws some of the same); slow, so
        /// for a worker. Null when the pack has none: then the mask is all there is</summary>
        public static SignTrees Near(PackReader pack, PackContract contract, IEnumerable<TrailSignSite> sites)
        {
            var inst = pack.Meta.Instances;
            if (inst == null || !(inst.CellSize > 0)) return null;
            var generator = new TreeGenerator(pack, contract);
            var cells = new HashSet<(int, int)>(generator.Cells());
            if (cells.Count == 0) return null;
            var near = new HashSet<(int, int)>();
            var asked = new HashSet<(int, int)>();
            int reach = (int)Math.Ceiling(Kept / Bin);
            foreach (var at in sites.SelectMany(s => s.Stations.Concat(s.Else)))
                foreach (double t in new[] { 0, 0.5, 1 })
                {
                    double x = at.X + (at.Eye.x - at.X) * t, y = at.Y + (at.Eye.y - at.Y) * t;
                    if (!asked.Add((At(x), At(y)))) continue;
                    for (int j = -reach; j <= reach; j++)
                        for (int i = -reach; i <= reach; i++) near.Add((At(x) + i, At(y) + j));
                }
            int Cell(double v, double min) => (int)Math.Floor((v - min) / inst.CellSize);
            cells.IntersectWith(near.SelectMany(b => new[] { 0, Bin }.SelectMany(i => new[] { 0, Bin }.Select(j =>
                (Cell(b.Item1 * Bin + i, inst.MinX), Cell(b.Item2 * Bin + j, inst.MinY))))));
            var trees = new List<SignTree>();
            foreach (var (cx, cy) in cells.OrderBy(c => c))
            {
                var c = generator.Build(cx, cy, 1, false);
                for (int i = 0; i < c.Count; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    if (near.Contains((At(c.Records[o]), At(c.Records[o + 1]))))
                        trees.Add(Tree(TreeSpecies.All[c.Species[i]], c.Records[o], c.Records[o + 1], c.Records[o + 3], c.Crown[i],
                            c.Records[o + 2]));
                }
            }
            return new SignTrees(trees);
        }

        public static SignTree Tree(Species species, double x, double y, double high, double crown,
            double z = double.NaN) =>
            new SignTree(x, y, Math.Max(LeastTrunk, species.Trunk * high), crown, species.CrownBase * high - Snow, high - Snow,
                TreeSpecies.LeafOff(species.Form), z);

        IEnumerable<SignTree> Along(double ax, double ay, double bx, double by, double room)
        {
            for (int j = At(Math.Min(ay, by) - room); j <= At(Math.Max(ay, by) + room); j++)
                for (int i = At(Math.Min(ax, bx) - room); i <= At(Math.Max(ax, bx) + room); i++)
                    if (_bins.TryGetValue((i, j), out var bin)) foreach (var t in bin) yield return t;
        }

        /// <summary>does a tree stand in a sign `top` m high between these two ends, or nearer it than `gap` m?</summary>
        public bool InTheWay((double x, double y) a, (double x, double y) b, double top, double gap) =>
            Along(a.x, a.y, b.x, b.y, Widest).Any(t => t.High > 0
                && Geom2D.SegDist(t.X, t.Y, a.x, a.y, b.x, b.y) < t.Reach(0, top) + gap);

        /// <summary>does a trunk, a bough or a twig reach the panels' height in the strip before a sign, as wide as it is?</summary>
        public bool Before(TrailSignSpot spot, double half, double top)
        {
            double sin = Math.Sin(spot.Heading), cos = Math.Cos(spot.Heading);
            return Along(spot.X, spot.Y, spot.X - sin * Strip, spot.Y - cos * Strip, Widest + half).Any(t =>
            {
                double dx = t.X - spot.X, dy = t.Y - spot.Y, before = -(dx * sin + dy * cos), aside = Math.Abs(dx * cos - dy * sin);
                return before > 0 && Geom2D.Length(Math.Max(0, aside - half), Math.Max(0, before - Strip)) < t.Reach(Panels, top);
            });
        }

        /// <summary>what of a sign a rider at `from` sees past the trees: the share of seven places across it, and whether that is
        /// all of its names (the five between its ends, where arrow and symbol are)</summary>
        /// <param name="z">the ground at a place (m); null: level</param>
        public (double share, bool names) Seen((double x, double y) from, TrailSignSpot spot, double half, double top,
            Func<double, double, double> z = null)
        {
            const int Places = 7;
            double away = Geom2D.Length(spot.X - from.x, spot.Y - from.y);
            double here = z?.Invoke(from.x, from.y) ?? 0, there = z?.Invoke(spot.X, spot.Y) ?? 0;
            var trees = Along(from.x, from.y, spot.X, spot.Y, Widest).Select(t =>
            {
                double near = Geom2D.Length(spot.X - t.X, spot.Y - t.Y), on = Math.Max(0, 1 - near / Math.Max(1, away));
                // how far the straight line there is over the snow at the tree: over a dip it goes through the crowns
                double over = here + (there - here) * on - t.Z;
                if (double.IsNaN(over)) over = 0;
                double low = over + Eye + (Panels - Eye) * on, high = over + Eye + (top - Eye) * on;
                return (t.X, t.Y, reach: t.Bare && near > Strip ? t.High > low ? t.Trunk : 0 : t.Reach(low, high));
            }).ToList();
            int seen = 0;
            bool names = true;
            for (int i = 0; i < Places; i++)
            {
                var (x, y) = spot.Across((i - Places / 2) * 2 * half / Places);
                if (!trees.Any(t => Geom2D.SegDist(t.X, t.Y, from.x, from.y, x, y) < t.reach)) seen++;
                else if (i > 0 && i < Places - 1) names = false;
            }
            return (seen / (double)Places, names);
        }
    }
}
