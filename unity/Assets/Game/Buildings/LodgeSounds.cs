using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// What the lodges sound like from the snow, at the base and up the mountain: people talking outside, fewer of them at night
    /// or in a storm, and the lodge's own faint music.
    /// </summary>
    public sealed class LodgeSounds
    {
        /// <summary>
        /// a lodge is a named building of this size (m2) open to anyone, this near a lift's station and a run (m); of two nearer
        /// than Apart the larger is the lodge
        /// </summary>
        const double LeastArea = 300, NearLift = 120, NearRun = 80, Apart = 120;
        /// <summary>m over the floor: where people talk</summary>
        const double Head = 2;
        /// <summary>the levels on the terrace, under the board's glide (tools/ride_sounds/listen_mountain.py)</summary>
        const double Murmur = 0.16, Music = 0.09;
        /// <summary>the share of the people still outside at night, and in a storm</summary>
        const double AtNight = 0.35, InStorm = 0.4;

        /// <summary>the middle of each lodge's wall nearest a run, where a terrace is (pack metres)</summary>
        public IReadOnlyList<V3> Terraces { get; }

        public LodgeSounds(Features features)
        {
            var stations = features.Lifts.Where(l => l.Stations?.Length > 1)
                .SelectMany(l => new[] { l.Stations[0], l.Stations[l.Stations.Length - 1] }).ToArray();
            var runs = features.Runs.Where(r => !r.Area && r.Points?.Length > 1).Select(r => r.Points).ToArray();
            var lodges = new List<double[][]>();
            var terraces = new List<V3>();
            var open = features.Buildings.Where(IsOpenToAll).Select(b => (b, area: Math.Abs(Shelters.SignedArea2(b.Points)) / 2));
            foreach (var (b, _) in open.Where(o => o.area >= LeastArea).OrderByDescending(o => o.area))
            {
                if (!stations.Any(s => SimBuildings.polyDist(b.Points, s[0], s[1]) <= NearLift)) continue;
                if (lodges.Any(l => b.Points.Any(p => SimBuildings.polyDist(l, p[0], p[1]) < Apart))) continue;
                var (at, metres) = NearestRun(b.Points, runs);
                if (metres > NearRun) continue;
                lodges.Add(b.Points);
                terraces.Add(new V3(at.x, at.y, b.ZBase + Head));
            }
            Terraces = terraces;
        }

        static bool IsOpenToAll(BuildingFeature b) =>
            !string.IsNullOrEmpty(b.Name) && b.Points?.Length > 2
            && (b.Kind == null || b.Kind == "yes" || BuildingMesh.ShopKinds.Contains(b.Kind));

        static ((double x, double y) wall, double metres) NearestRun(double[][] outline, double[][][] runs)
        {
            var best = (x: 0.0, y: 0.0);
            double least = double.PositiveInfinity;
            for (int k = 0; k < outline.Length; k++)
            {
                double[] a = outline[k], b = outline[(k + 1) % outline.Length];
                var wall = (x: (a[0] + b[0]) / 2, y: (a[1] + b[1]) / 2);
                foreach (var run in runs)
                    for (int i = 1; i < run.Length; i++)
                    {
                        double d = Geom2D.SegDist(wall.x, wall.y, run[i - 1][0], run[i - 1][1], run[i][0], run[i][1]);
                        if (d < least) (best, least) = (wall, d);
                    }
            }
            return (best, least);
        }

        /// <summary>one frame; <paramref name="sun"/> is its height (deg), <paramref name="storm"/> 0 clear .. 1</summary>
        public void Step(double sun, double storm, WorldSound world)
        {
            double outside = (AtNight + (1 - AtNight) * Geom2D.SmoothStep(sun, -6, 3)) * (1 - (1 - InStorm) * SnowShares.Unit(storm));
            for (int i = 0; i < Terraces.Count; i++)
            {
                world.Keep(i, WorldSlot.Murmur, Terraces[i], Murmur * outside);
                world.Keep(i, WorldSlot.LodgeMusic, Terraces[i], Music);
            }
        }
    }
}
