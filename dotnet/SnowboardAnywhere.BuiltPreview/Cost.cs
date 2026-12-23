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

        /// <summary>from the snow 60 m off the hero building</summary>
        public static void Village(Features features, (double x, double y, double z) hero)
        {
            var near = new long[BuiltDetail.Levels];
            var at = new List<(BuiltMesh[] levels, double x, double y)>();
            foreach (var b in features.Buildings.Where(b => b.Points.Length > 3))
            {
                string was = b.Name;
                b.Name = BuildingMesh.Hero;
                var one = new List<DressedBuilding>();
                new BuildingMesh(features.Buildings, new Dictionary<BuildingFeature, Shelter>(), null, new BigLodgeRule(), one)
                    .Extrude(b, new MeshBuf());
                b.Name = was;
                foreach (var d in one) at.Add((d.Levels, d.Origin.x, d.Origin.y));
            }
            Say($"every building in the pack ({at.Count})", at, hero.x + 42, hero.y - 42);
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
