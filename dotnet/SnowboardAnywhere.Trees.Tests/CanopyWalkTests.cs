using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The canopy light along a run (port of game/tools/canopycheck.mjs's walk): the eye at TS's 15 m/s and 60 fps through
    /// the shipped CanopyFollow, and how smoothly the light follows the canopy grid under it. The light may move at most
    /// CanopyFollow.Rate a second, adds no up and down of its own (glade and trail edges would flicker), and settles within
    /// 0.02 of the grid once the walk stops.
    /// </summary>
    public sealed class CanopyWalkTests
    {
        const double Speed = 15, Fps = 60, Settled = 0.02;
        /// <summary>frames for the light to come within <see cref="Settled"/> of a full step, at Rate a second</summary>
        static readonly int SettleFrames = (int)Math.Ceiling(Math.Log(Settled) / Math.Log(1 - CanopyFollow.Rate / Fps));

        sealed class Walk
        {
            public double Metres, MaxStep, VarGrid, VarLight, Min = 1, Max;
            public int Frames, SettleAfterEnd = -1;
            public override string ToString() =>
                $"walk {{ metres {Metres:F0}, frames {Frames}, maxStepPerFrame {MaxStep:F4}, canopyRange [{Min:F3}, {Max:F3}], "
                + $"varGrid {VarGrid:F2}, varLight {VarLight:F2}, settleFramesAfterEnd {SettleAfterEnd} }}";
        }

        /// <summary>TS canopycheck's walk: along the polyline, then 240 frames held at its end</summary>
        static Walk Along(double[][] pts, Func<double, double, double> grid)
        {
            var cum = new double[pts.Length];
            for (int k = 1; k < pts.Length; k++) cum[k] = cum[k - 1] + Math.Sqrt(Sq(pts[k][0] - pts[k - 1][0]) + Sq(pts[k][1] - pts[k - 1][1]));
            double len = cum[pts.Length - 1];
            int n = (int)Math.Ceiling(len / (Speed / Fps));
            var w = new Walk { Metres = len, Frames = n };
            var light = new CanopyFollow();
            double prev = double.NaN, prevT = double.NaN;
            for (int i = 0; i <= n + 240; i++)
            {
                double d = Math.Min(len, (double)i / n * len);
                int k = 1;
                while (k < pts.Length - 1 && cum[k] < d) k++;
                double t = cum[k] > cum[k - 1] ? Math.Min(1, Math.Max(0, (d - cum[k - 1]) / (cum[k] - cum[k - 1]))) : 0;
                double x = pts[k - 1][0] + (pts[k][0] - pts[k - 1][0]) * t, y = pts[k - 1][1] + (pts[k][1] - pts[k - 1][1]) * t;
                double target = grid(x, y), c = light.Update(target, 1 / Fps, x, y);
                if (!double.IsNaN(prev))
                {
                    w.MaxStep = Math.Max(w.MaxStep, Math.Abs(c - prev));
                    w.VarLight += Math.Abs(c - prev);
                    w.VarGrid += Math.Abs(target - prevT);
                }
                prev = c; prevT = target;
                w.Min = Math.Min(w.Min, c); w.Max = Math.Max(w.Max, c);
                if (i >= n && w.SettleAfterEnd < 0 && Math.Abs(c - target) < Settled) w.SettleAfterEnd = i - n;
            }
            return w;
        }

        static double Sq(double v) => v * v;

        static void Smooth(Walk w)
        {
            TestContext.WriteLine(w);
            Assert.That(w.MaxStep, Is.LessThanOrEqualTo(CanopyFollow.Rate / Fps + 1e-12), "the light moves at most Rate a second");
            Assert.That(w.VarLight, Is.LessThanOrEqualTo(w.VarGrid + 1e-9), "the light adds no up and down of its own");
            Assert.That(w.SettleAfterEnd, Is.InRange(0, SettleFrames), "it settles on the grid once the walk stops");
        }

        [Test]
        public void ThroughGladeEdgesTheLightFollowsWithoutFlicker()
        {
            // trees and glade every 20 m along 400 m: the edges a groomer between glades crosses
            var w = Along(new[] { new double[] { 0, 0 }, new double[] { 0, 400 } }, (x, y) => Math.Floor(y / 20) % 2 == 0 ? 0.9 : 0.1);
            Smooth(w);
            Assert.That(w.VarLight, Is.LessThan(w.VarGrid), "the edges are smoothed, not passed through");
            Assert.That(w.Max - w.Min, Is.GreaterThan(0.2), "yet the light still shows the glades");
        }

        [Test]
        public void DownSteepAndDeepOnVail()
        {
            var pack = PackReader.Load(Repo.PackDir("vail"));
            Assert.That(pack.Canopy, Is.Not.Null, "Vail has a canopy grid");
            pack.Canopy.Load();
            static double Len(RunFeature r) => r.Points.Skip(1).Select((p, k) => Math.Sqrt(Sq(p[0] - r.Points[k][0]) + Sq(p[1] - r.Points[k][1]))).Sum();
            var run = pack.Features.Runs.Where(r => r.Name == "Steep And Deep").OrderByDescending(Len).FirstOrDefault();
            Assert.That(run, Is.Not.Null, "Vail has Steep And Deep");
            var w = Along(run.Points, pack.CanopyAt);
            Smooth(w);
            Assert.That(w.Max, Is.GreaterThan(0.5), "Steep And Deep runs under canopy");
        }
    }
}
