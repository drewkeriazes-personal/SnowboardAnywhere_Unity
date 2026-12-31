using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Game.Trees.Tests.TreeVectorTests;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// U-46: the far forest's plain part against TS world/trees/clumps.ts and coverShare.ts (fixtures/trees/clumps.json,
    /// tools/trees/clump_vectors.mjs). Cover reads and placed clumps exact (doubles, float32 bits by digest); the stand
    /// patches to 1e-9 m (they go through Math.Cos, Math.Sin and Math.Log, which may differ from V8 in the last bit).
    /// Needs packs/vail (SBA_PACKS); without it the test is ignored.
    /// </summary>
    public class ClumpVectorTests
    {
        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);
        static PackReader vail;

        static PackReader Vail(string build)
        {
            if (vail != null) return vail;
            string dir = PackDir("vail");
            if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir} (set SBA_PACKS)");
            var p = PackReader.Load(dir);
            Assert.That(p.Meta.Build, Is.EqualTo(build), "vail: not the build the vectors were printed from");
            p.Cover.HoldPixels(); p.Cover.LoadAll(); p.Cover.ReleasePixels(); // as once their textures are made
            p.Mid.LoadAll(); p.Far.LoadAll();
            return vail = p;
        }

        [Test]
        public void ClumpsMatchTs()
        {
            var fx = Fixture("clumps");
            var p = Vail((string)fx["build"]);
            var mix = Clumps.StandMix(p.Meta, Contract.Species);
            var want = A(fx["mix"]).Select(m => A(m).Select(D).ToArray()).ToArray();
            Assert.That(mix.Length, Is.EqualTo(want.Length), "mix");
            for (int i = 0; i < mix.Length; i++) for (int k = 0; k < 4; k++) Same(want[i][k], mix[i][k], $"mix [{i}][{k}]");
            var frames = A(fx["frames"]).Select(f => A(f).Select(D).ToArray()).ToArray();
            for (int i = 0; i < Clumps.Cols; i++) for (int k = 0; k < 2; k++) Assert.That(Clumps.Frame(i)[k], Is.EqualTo(frames[i][k]).Within(1e-12), $"frame {i}");

            foreach (var po in A(fx["patches"]).Select(O))
            {
                double c = D(po["share"]);
                int seed = (int)D(po["seed"]), row = Array.IndexOf(Clumps.Shares, c);
                var list = Clumps.Patch(c, 1000 + row * 17 + seed * 101, mix, p.Meta.Instances.CrownWidths, Contract.Species);
                Assert.That(list.Count, Is.EqualTo((int)D(po["count"])), $"patch {c} seed {seed}: trees");
                int j = 0;
                foreach (var r in A(po["rows"]).Select(x => A(x).Select(D).ToArray()))
                {
                    var t = list[j]; j += 7;
                    Assert.That((t.S, t.V), Is.EqualTo(((int)r[0], (int)r[1])), $"patch {c} seed {seed} tree {j - 7}");
                    double[] got = { t.X, t.Y, t.H, t.Cr, t.Yaw };
                    for (int k = 0; k < 5; k++) Assert.That(got[k], Is.EqualTo(r[2 + k]).Within(1e-9), $"patch {c} seed {seed} tree {j - 7} field {k}");
                }
            }

            foreach (var r in A(fx["shareFns"]).Select(x => A(x).Select(D).ToArray()))
            {
                Same(r[1], CoverShare.ShareOf(r[0]), $"shareOf {r[0]}");
                Same(r[2], CoverShare.ShareOfB(r[0]), $"shareOfB {r[0]}");
            }
            foreach (var r in A(fx["shares"]).Select(x => A(x).Select(D).ToArray()))
                Same(r[2], CoverShare.At(p.Cover, r[0], r[1]), $"shareAt ({r[0]:R}, {r[1]:R})");

            foreach (var b in A(fx["blocks"]).Select(O))
            {
                int bx = (int)D(b["bx"]), by = (int)D(b["by"]);
                var hs = Clumps.BlockHeights(p.Mid, p.Far, bx, by);
                double H(double x, double y) { double h = hs != null ? hs.Sample(x, y) : double.NaN; return double.IsNaN(h) ? p.Height(x, y, 64) : h; }
                var got = Clumps.PlaceBlock(bx, by, (x, y) => CoverShare.At(p.Cover, x, y), p.Cover, H);
                Assert.That(got.Length / Clumps.Floats, Is.EqualTo((int)D(b["count"])), $"block {bx} {by}: clumps");
                int j = 0;
                foreach (var r in A(b["rows"]).Select(x => A(x).Select(D).ToArray()))
                {
                    for (int k = 0; k < Clumps.Floats; k++) Same(r[k], got[j * Clumps.Floats + k], $"block {bx} {by} clump {j} field {k}");
                    j += 5;
                }
                Assert.That(Fnv(got), Is.EqualTo((string)b["digest"]), $"block {bx} {by}: digest");
            }
        }

        [Test]
        public void ClumpBand()
        {
            Assert.That(Clumps.Band(1, out _, out _, out _), Is.False, "High: the trees reach as far");
            Assert.That(Clumps.Band(0.6, out double near, out double fade, out double far), Is.True, "Medium");
            Assert.That((near, fade, far), Is.EqualTo((5490.0, 610.0, 9000.0)));
            // -clumpfar: the reach's floor (TS Vegetation.ts:402, Math.max(FAR_RADIUS, clumpFarMin))
            Assert.That(Clumps.Band(0.6, out _, out _, out far, farMin: 12000) && far == 12000, Is.True, "Medium, -clumpfar 12000");
            Assert.That(Clumps.Band(1, out _, out _, out far, farMin: 20000) && far == 20000, Is.True, "High: clumps past its trees with -clumpfar 20000");
            bool on = Clumps.Band(0.6, out _, out _, out far, farMin: 0);
            Assert.That((on, far), Is.EqualTo((false, 5400.0)), "a floor under the trees' own reach: theirs, and no band");
        }

        [Test]
        public void CanopyEases()
        {
            var c = new CanopyFollow();
            Assert.That(c.Update(0.8, 1 / 60.0, 0, 0), Is.EqualTo(0.8), "the first read sets it");
            Assert.That(c.Update(0, 0.1, 5, 0), Is.EqualTo(0.8 * (1 - 0.15)).Within(1e-12), "eases at 1.5 a second");
            Assert.That(c.Update(0.2, 0.1, 400, 0), Is.EqualTo(0.2), "a jump sets it");
            Assert.That(c.Update(1, 2, 401, 0), Is.EqualTo(1), "a long step lands");
        }
    }
}
