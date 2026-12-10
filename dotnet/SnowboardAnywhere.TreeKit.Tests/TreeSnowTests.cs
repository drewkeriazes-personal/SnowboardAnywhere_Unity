using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// U-47: the snow off the trees against the TS game's (fixtures/trees/snow.json, tools/trees/snow_vectors.mjs: TS
    /// TreeBrush.ts, trees/snow.ts, trim.ts and lineCanopy.ts in Node, Math.random seeded as treepuffcheck seeds it).
    /// The crown overlap, the trim's reach and the drawn radius, a tree's load; then one ride frame by frame (brush a
    /// spruce, a second pass, a replay, a slam into a fir, a graze, a lift through a crown, five minutes of regrowth, a pass
    /// once it is back): the thump, the particles (count, per-field sums, the first puffs in full), the unload sent to the
    /// shader and each tree's snow left. V8's Math.sin, cos and pow can differ from .NET's in the last bit, so values
    /// compare to 1e-9 (relative on the sums); counts, the regrowth clock and the shed timing compare as numbers.
    /// </summary>
    public class TreeSnowTests
    {
        const double Tol = 1e-9;

        static Dictionary<string, object> fixture;
        static Dictionary<string, object> Fixture()
        {
            if (fixture != null) return fixture;
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "trees", "snow.json");
                if (File.Exists(p)) return fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(p));
            }
            throw new DirectoryNotFoundException("no fixtures/trees/snow.json above the test directory");
        }

        static List<object> L(object o) => (List<object>)o;
        static Dictionary<string, object> D(object o) => (Dictionary<string, object>)o;
        static double N(object o) => (double)o;
        static double[] Nums(object o) => L(o).ConvertAll(x => x is double v ? v : 0).ToArray();
        static void Near(double want, double got, string at, double tol = Tol) =>
            Assert.That(Math.Abs(got - want), Is.LessThanOrEqualTo(tol * Math.Max(1, Math.Abs(want))), $"{at}: want {want:R}, got {got:R}");

        [Test]
        public void CrownOverlapMatchesTs()
        {
            int i = 0;
            foreach (var o in L(Fixture()["overlap"]))
            {
                var c = D(o);
                var a = Nums(c["in"]);
                var hit = new CrownHit();
                double k = TreeBrush.CrownOverlap((int)a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8], hit);
                Near(N(c["k"]), k, $"overlap {i} k");
                if (k > 0) { Near(N(c["at"]), hit.At, $"overlap {i} at"); Near(N(c["r"]), hit.R, $"overlap {i} r"); }
                i++;
            }
        }

        [Test]
        public void TrimAndLeanMatchTs()
        {
            int i = 0;
            foreach (var o in L(Fixture()["trim"]))
            {
                var a = Nums(D(o)["in"]);
                Near(N(D(o)["out"]), TrimLean.TrimReach(a[0], (int)a[1], a[2], a[3], a[4]), $"trimReach {i++}");
            }
            i = 0;
            foreach (var o in L(Fixture()["drawn"]))
            {
                var c = D(o);
                var trim = Array.ConvertAll(Nums(c["trim"]), x => (float)x);
                var lean = c["lean"] == null ? null : Array.ConvertAll(Nums(c["lean"]), x => (float)x);
                double cr = N(c["cr"]);
                Near(N(c["grow"]), TrimLean.CrownGrow(trim, lean, 0, cr), $"crownGrow {i}");
                Near(N(c["out"]), TrimLean.DrawnRadius(trim, lean, 0, N(c["h"]), cr, N(c["y"]), N(c["r"]), N(c["dx"]), N(c["dy"])), $"drawnRadius {i}");
                i++;
            }
        }

        /// <summary>
        /// The load after the per-tree hash matches TS's. Unity's hash is Hash.position01, not TS's sin hash (#77), so
        /// the TS share is worked out here from the TS formula and LoadFor checked against the TS load with it.
        /// </summary>
        [Test]
        public void LoadMatchesTs()
        {
            static double M(double v) => (v % 4096 + 4096) % 4096;
            int i = 0;
            foreach (var o in L(Fixture()["load"]))
            {
                var c = D(o);
                var s = Nums(c["snow"]); var b = Nums(c["band"]); var a = Nums(c["in"]);
                var day = new TreeSnowDay { Load = s[0], Melt = s[1], Ghost = s[2], GhostLo = b[0], GhostHi = b[1] };
                double sin = Math.Sin(M(a[0]) * 12.9898 + M(-a[1]) * 78.233) * 43758.5453, tsShare = sin - Math.Floor(sin);
                Near(N(c["out"]), day.LoadFor(tsShare, a[2]), $"load {i++}");
                Assert.That(day.LoadAt(a[0], a[1], a[2]), Is.EqualTo(day.LoadFor(Hash.position01(a[0], a[1]), a[2])));
            }
        }

        /// <summary>TS tools/treepuffcheck.mjs's seeded Math.random (BUG-144)</summary>
        static Func<double> Seeded(uint seed)
        {
            uint a = seed;
            return () =>
            {
                unchecked
                {
                    a += 0x6d2b79f5;
                    int t = DetMath.imul((int)(a ^ (a >> 15)), (int)(a | 1));
                    t ^= t + DetMath.imul(t ^ (int)((uint)t >> 7), t | 61);
                    return ((uint)(t ^ (int)((uint)t >> 14))) / 4294967296.0;
                }
            };
        }

        /// <summary>the generator's flat-ground forest (treepuffcheck's forest())</summary>
        sealed class Forest : ICrownSource
        {
            public readonly List<double[]> Trees = new List<double[]>(); // species, x, y, z, h, cr
            readonly CrownHit c = new CrownHit();
            public bool TrunkAt(double x, double y, double z, double reach, CrownHit o)
            {
                double best = double.PositiveInfinity;
                foreach (var t in Trees)
                {
                    if (z < t[3] - 1 || z > t[3] + t[4]) continue;
                    double gap = DetMath.hypot(x - t[1], y - t[2]) - Math.Max(0.15, t[4] * 0.02);
                    if (gap < reach && gap < best) { best = gap; o.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], 1, z + 0.9, t[5]); }
                }
                return best < double.PositiveInfinity;
            }
            public bool CrownContact(double x, double y, double z, CrownHit o)
            {
                double best = 0;
                foreach (var t in Trees)
                {
                    double k = TreeBrush.CrownOverlap((int)t[0], t[1], t[2], t[3], t[4], t[5], x, y, z, c);
                    if (k > best) { best = k; o.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], k, c.At, c.R); }
                }
                return best > 0;
            }
        }

        sealed class Sink : IPuffSink
        {
            public readonly List<double[]> Emits = new List<double[]>();
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) => Emits.Add(new[] { x, y, z, vx, vy, vz, life, size, kind });
            public void Commit() { }
        }

        [Test]
        public void RideMatchesTs()
        {
            var f = Fixture();
            var ride = D(f["ride"]);
            var s = Nums(ride["snow"]); var b = Nums(ride["band"]);
            var day = new TreeSnowDay { Load = s[0], Melt = s[1], Ghost = s[2], GhostLo = b[0], GhostHi = b[1] };
            var forest = new Forest();
            foreach (var t in L(ride["trees"])) { var c = D(t); forest.Trees.Add(new[] { N(c["species"]), N(c["x"]), N(c["y"]), N(c["z"]), N(c["h"]), N(c["cr"]) }); }
            var sink = new Sink();
            var brush = new TreeBrush(forest, sink, day, Seeded((uint)N(f["seed"])));
            int i = 0, particles = 0;
            foreach (var o in L(ride["frames"]))
            {
                var fr = D(o);
                var r = L(fr["r"]);
                var br = new BrushRider { X = N(r[0]), Y = N(r[1]), Z = N(r[2]), Vx = N(r[3]), Vy = N(r[4]), Vz = N(r[5]), LastHit = (string)r[6], HitSpeed = N(r[7]) };
                sink.Emits.Clear();
                double k = brush.Update(br, N(fr["dt"]), (bool)fr["active"], (bool)fr["live"]);
                string at = $"frame {i}";
                Near(N(fr["k"]), k, at + " thump");
                Assert.AreEqual(N(fr["released"]), brush.Released, at + " released");
                Assert.AreEqual(N(fr["n"]), sink.Emits.Count, at + " particles");
                var sums = Nums(fr["sums"]);
                for (int j = 0; j < 9; j++)
                {
                    double sum = 0; foreach (var e in sink.Emits) sum += e[j];
                    Near(sums[j], sum, $"{at} sum of field {j}", 1e-8);
                }
                if (fr.TryGetValue("first", out var first) && first != null)
                    for (int e = 0; e < sink.Emits.Count; e++)
                    {
                        var want = Nums(L(first)[e]);
                        for (int j = 0; j < 9; j++) Near(want[j], sink.Emits[e][j], $"{at} particle {e} field {j}");
                    }
                var shed = L(fr["shed"]);
                Assert.AreEqual(shed.Count, brush.ShownCount, at + " shaken trees drawn");
                for (int t = 0; t < shed.Count; t++)
                {
                    var w = Nums(shed[t]); var v = brush.Shown[t];
                    var got = new[] { v.X, v.Y, v.Gone, v.At, v.Dx, v.Dy, v.All };
                    for (int j = 0; j < 7; j++) Near(w[j], got[j], $"{at} shed {t} [{j}]");
                }
                var left = Nums(fr["left"]);
                for (int t = 0; t < left.Length; t++) Near(left[t], brush.Left(forest.Trees[t][1], forest.Trees[t][2]), $"{at} tree {t} left");
                particles += sink.Emits.Count;
                i++;
            }
            Assert.AreEqual(particles, brush.Total);
            TestContext.WriteLine($"{i} frames, {particles} particles, as TS");
        }
    }
}
