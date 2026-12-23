using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>
    /// The triangles a view would draw with the look on a whole lift and on every building in the pack, by level at each
    /// one's distance. All round the eye, so more than any one picture holds.
    /// </summary>
    static class Cost
    {
        /// <summary>a 60 degree view</summary>
        static readonly double TanHalf = Math.Tan(Math.PI / 6);

        /// <summary>every building of a pack, and the woodwork round the busiest spot in it</summary>
        public static void Village(string slug, Features f)
        {
            var town = new BuildingMesh(f.Buildings, Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts)), new BigLodgeRule(),
                BuildingDress.RegionOf(slug));
            var cells = town.Cells();
            const double Size = BuildingMesh.TileSize;
            var tiles = town.Binned(Size).Select(b => ((b.key.x + 0.5) * Size, (b.key.y + 0.5) * Size,
                count: BuildingMesh.Near(b.plans, town.Middle(b.key, Size)).Tri.Count / 3)).ToList();
            var rings = tiles.Select(at => tiles.Where(t => Math.Sqrt((t.Item1 - at.Item1) * (t.Item1 - at.Item1)
                + (t.Item2 - at.Item2) * (t.Item2 - at.Item2)) < NearTiles.Shown).ToList()).ToList();
            // what a 60 degree view, 91.5 across, can see of a ring: a square counts if any of it may be in sight
            int seen = 0;
            for (int i = 0; i < tiles.Count; i++)
                for (double turn = 0; turn < 2 * Math.PI; turn += Math.PI / 12)
                    seen = Math.Max(seen, rings[i].Count(t =>
                    {
                        double dx = t.Item1 - tiles[i].Item1, dy = t.Item2 - tiles[i].Item2, away = Math.Sqrt(dx * dx + dy * dy);
                        double off = Math.Abs(Math.IEEERemainder(Math.Atan2(dy, dx) - turn, 2 * Math.PI));
                        return away < Size || off < 45.75 * Math.PI / 180 + Math.Asin(Size * 0.707 / away);
                    }));
            Console.WriteLine($"{slug}: {town.Plans.Count:N0} buildings in {cells.Count} cells, {cells.Sum(c => c.Mesh.Tri.Count / 3):N0} "
                + $"triangles ({cells.Sum(c => c.Plain / 3):N0} on Low), {cells.Sum(c => c.Mesh.Pos.Count):N0} vertices; woodwork at worst "
                + $"{rings.Max(r => r.Sum(t => t.count)):N0} triangles, {rings.Max(r => r.Count)} tiles all round, {seen} draws in view");
        }

        /// <summary>from the foot of the lift (`contract`: the folder of the shipped contract), its chairs along both
        /// sides</summary>
        public static void Lift(Features features, string contract, BuiltMesh[] tower, BuiltMesh[] chair)
        {
            var lift = features.Lifts.First(l => l.Name == "Wildwood Express Lift");
            double[] a = lift.Stations[0], b = lift.Stations[^1];
            // no ground: the pack's own towers, and none added where the snow comes near the rope
            var run = LiftRuntime.Build(lift, (x, y) => double.NaN, PackContract.Load(contract).LiftTowers);
            Say($"the Wildwood's {run.towers.Count} towers", run.towers.Select(t => (tower, t[0], t[1])).ToList(), a[0], a[1]);
            int n = run.nCarriers;
            Say($"the Wildwood's {n} chairs", Enumerable.Range(0, n).Select(i => i / 2 / (n / 2.0))
                .Select(k => (chair, a[0] + k * (b[0] - a[0]), a[1] + k * (b[1] - a[1]))).ToList(), a[0], a[1]);
        }

        static void Say(string what, List<(BuiltMesh[] levels, double x, double y)> at, double x, double y)
        {
            long all = 0, drawn = 0, farthest = 0;
            var count = new int[BuiltDetail.Levels];
            foreach (var (levels, px, py) in at)
            {
                double d = Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                int level = BuiltDetail.At(d, TanHalf);
                all += levels[0].Tri.Count / 3;
                drawn += levels[level].Tri.Count / 3;
                farthest += levels[^1].Tri.Count / 3;
                count[level]++;
            }
            Console.WriteLine($"{what}: all near {all:N0}, all farthest {farthest:N0}, by distance {drawn:N0} "
                + $"({string.Join("/", count)} a level)");
        }
    }
}
