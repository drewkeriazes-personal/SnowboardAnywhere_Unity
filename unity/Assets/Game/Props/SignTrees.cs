using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a drawn tree as a sign meets it: how far out it takes the room of posts and panels, and how far out it hides them
    /// (m)</summary>
    public readonly struct SignTree
    {
        public readonly double X, Y, Room, Hides;

        public SignTree(double x, double y, double room, double hides) { X = x; Y = y; Room = room; Hides = hides; }
    }

    /// <summary>
    /// The trees the game draws where signs may stand. The mask's canopy says where forest is, over a glade and a cut trail too
    /// (from 10 m data where a resort has no lidar); these say what is really in the way.
    /// </summary>
    public sealed class SignTrees
    {
        /// <summary>a crown that starts this far up is over the sign, and one over this is over the line it is read along (m)</summary>
        const double OverSign = 4, OverSight = 3;
        /// <summary>between the eye's height and the panels' (m)</summary>
        const double SightHigh = 2.4;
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
                        trees.Add(Tree(TreeSpecies.All[c.Species[i]], c.Records[o], c.Records[o + 1], c.Records[o + 3], c.Crown[i]));
                }
            }
            return new SignTrees(trees);
        }

        public static SignTree Tree(Species species, double x, double y, double high, double crown)
        {
            double trunk = Math.Max(LeastTrunk, species.Trunk * high), foot = species.CrownBase * high;
            // twigs with no leaves hide nothing
            bool hides = foot < OverSight && high > SightHigh && !TreeSpecies.LeafOff(species.Form);
            double at = crown * Math.Min(1, (high - SightHigh) / Math.Max(0.1, high - foot));
            return new SignTree(x, y, foot < OverSign ? Math.Max(trunk, crown) : trunk, hides ? Math.Max(trunk, at) : trunk);
        }

        IEnumerable<SignTree> Along(double ax, double ay, double bx, double by, double room)
        {
            for (int j = At(Math.Min(ay, by) - room); j <= At(Math.Max(ay, by) + room); j++)
                for (int i = At(Math.Min(ax, bx) - room); i <= At(Math.Max(ax, bx) + room); i++)
                    if (_bins.TryGetValue((i, j), out var bin)) foreach (var t in bin) yield return t;
        }

        /// <summary>does a tree stand in a sign between these two ends, or nearer it than `gap` m?</summary>
        public bool InTheWay((double x, double y) a, (double x, double y) b, double gap) =>
            Along(a.x, a.y, b.x, b.y, Widest).Any(t => Geom2D.SegDist(t.X, t.Y, a.x, a.y, b.x, b.y) < t.Room + gap);

        /// <summary>the share of a sign a rider at `from` sees past the trees, by five places across it</summary>
        public double Seen((double x, double y) from, TrailSignSpot spot, double half)
        {
            const int Across = 5;
            var trees = Along(from.x, from.y, spot.X, spot.Y, Widest).ToList();
            int seen = 0;
            for (int i = 0; i < Across; i++)
            {
                var (x, y) = spot.Across((i - (Across - 1) / 2.0) * 2 * half / Across);
                if (!trees.Any(t => Geom2D.SegDist(t.X, t.Y, from.x, from.y, x, y) < t.Hides)) seen++;
            }
            return seen / (double)Across;
        }
    }
}
