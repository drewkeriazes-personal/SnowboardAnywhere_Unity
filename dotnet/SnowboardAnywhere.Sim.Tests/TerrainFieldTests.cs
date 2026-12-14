using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-22 golden vectors (fixtures/sim/terrain-fields.json, printed from the TS game in Node; the generator is in the PR):
    /// rockCover and its value noise bit for bit, the mogul field and its slope, and on the synthetic mountain (MapPacker
    /// synth/v5, every tile, the baked tree lines gated by the cover levels as Pack.load does) the DEM, trench, wear, mogul
    /// amplitude, bumps, fall line, terrain and ground heights, normals, heights by chunk spacing and the exposure sampler.
    /// The ground rows need packs/synth (or SBA_SYNTH_PACK).
    /// </summary>
    public class TerrainFieldTests
    {
        /// <summary>relative error allowed where V8 and .NET trig or pow may differ in the last bit</summary>
        const double TOL = 1e-12;

        static Dictionary<string, object> fixture;

        [OneTimeSetUp]
        public void Load() => fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(TraceStepTests.FixturePath("terrain-fields", "sim")));

        static List<object> Rows(string table) => (List<object>)((Dictionary<string, object>)fixture[table])["rows"];

        static double D(object v) => (double)v;

        static void Near(double got, double want, string what, ref double worst, ref string worstAt)
        {
            double err = got.Equals(want) ? 0 : Math.Abs(got - want) / Math.Max(1, Math.Abs(want));
            if (double.IsNaN(err)) err = double.PositiveInfinity;
            if (err > worst) { worst = err; worstAt = $"{what} (C# {got:R}, TS {want:R})"; }
        }

        [Test]
        public void RockCoverBitForBit()
        {
            var o = new double[2];
            int rock = 0, scree = 0;
            foreach (List<object> r in Rows("rockCover"))
            {
                RockCover.rockCover(D(r[0]), D(r[1]), D(r[2]), D(r[3]), D(r[4]), D(r[5]), o);
                string at = $"at ({D(r[2]):R}, {D(r[3]):R}, {D(r[4]):R})";
                Assert.That(o[0], Is.EqualTo(D(r[6])), "rock " + at);
                Assert.That(o[1], Is.EqualTo(D(r[7])), "scree " + at);
                Assert.That(RockCover.vnoise(D(r[2]) * 0.31 + 3.1, D(r[3]) * 0.31 + 3.1, D(r[4]) * 0.31 + 3.1), Is.EqualTo(D(r[8])), "vnoise " + at);
                if (o[0] > 0) rock++;
                if (o[1] > 0) scree++;
            }
            TestContext.WriteLine($"{Rows("rockCover").Count} rows bit for bit ({rock} with rock, {scree} with scree)");
        }

        [Test]
        public void MogulFieldMatchesTs()
        {
            Moguls.Shape = MogulShape.Ported; // TS has only its own field
            var g = new double[3];
            double worst = 0; string worstAt = "none";
            int bumps = 0;
            foreach (List<object> r in Rows("mogulHeight"))
            {
                double x = D(r[0]), y = D(r[1]), amp = D(r[2]), fx = D(r[3]), fy = D(r[4]), creep = D(r[5]), line = D(r[6]);
                string at = $"({x:R}, {y:R})";
                Near(Moguls.mogulHeight(x, y, amp, fx, fy, creep, line), D(r[7]), "h at " + at, ref worst, ref worstAt);
                Moguls.mogulHeightGrad(x, y, amp, fx, fy, creep, g, line);
                for (int k = 0; k < 3; k++) Near(g[k], D(r[8 + k]), $"grad[{k}] at {at}", ref worst, ref worstAt);
                if (D(r[7]) > 0) bumps++;
            }
            TestContext.WriteLine($"{Rows("mogulHeight").Count} rows ({bumps} with a bump), worst relative error {worst:E2} ({worstAt})");
            Assert.That(worst, Is.LessThan(TOL), worstAt);
        }

        [Test]
        public void SynthGroundMatchesTs()
        {
            Moguls.Shape = MogulShape.Ported; // TS has only its own field
            string dir = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) dir = Path.Combine(d.FullName, "packs", "synth");
            if (dir == null || !File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir} (or set SBA_SYNTH_PACK)");
            var pack = PackReader.Load(dir);
            var want = (Dictionary<string, object>)fixture["pack"];
            Assert.That(pack.Meta.Build, Is.EqualTo(want["build"]), "the vectors were printed from another synth build");
            pack.LoadAllTiles();
            var ground = new DemGround(pack);
            Assert.That(ground.treeLines, Is.Not.Null, "baked tree lines");
            Assert.That(ground.treeLines.count, Is.EqualTo((int)D(want["segments"])), "tree line segments");
            Assert.That(ground.treeLines.length, Is.EqualTo(D(want["length"])).Within(1e-9), "tree line length");

            var names = (List<object>)((Dictionary<string, object>)fixture["ground"])["fields"];
            var worst = new double[names.Count];
            var worstAt = new string[names.Count];
            var line = new double[1]; var n = new double[3]; var fall = new double[2]; var ex = new double[2];
            int trench = 0, berm = 0, worn = 0, bumps = 0, rock = 0;
            foreach (List<object> r in Rows("ground"))
            {
                double x = D(r[1]), y = D(r[2]);
                double amp = ground.mogulAmp(x, y, true, line);
                ground.groundNormal(x, y, n);
                ground.fallAt(x, y, fall);
                new ExposureSampler(ground).at(x, y, ex);
                double[] got =
                {
                    ground.demHeight(x, y), ground.trenchAt(x, y), ground.wornAt(x, y), amp, line[0], ground.bumpAt(x, y), fall[0], fall[1],
                    ground.terrainHeight(x, y), ground.groundHeight(x, y), n[0], n[1], n[2],
                    ground.height(x, y, 1, false), ground.height(x, y, 2), ground.height(x, y, 8), ex[0], ex[1],
                };
                for (int k = 0; k < got.Length; k++)
                {
                    double w = 0; string a = worstAt[k + 3];
                    Near(got[k], D(r[k + 3]), $"{r[0]} ({x:R}, {y:R})", ref w, ref a);
                    if (w > worst[k + 3]) { worst[k + 3] = w; worstAt[k + 3] = a; }
                }
                if (D(r[4]) < 0) trench++;
                if (D(r[4]) > 0) berm++;
                if (D(r[5]) > 0) worn++;
                if (D(r[8]) > 0) bumps++;
                if (D(r[19]) > 0) rock++;
            }
            double all = 0;
            for (int k = 3; k < names.Count; k++)
            {
                TestContext.WriteLine($"{names[k],-8} worst relative error {worst[k]:E2}{(worst[k] > 0 ? " " + worstAt[k] : "")}");
                all = Math.Max(all, worst[k]);
            }
            TestContext.WriteLine($"{Rows("ground").Count} points: {trench} in a trench, {berm} on a berm, {worn} worn, {bumps} on bumps, {rock} with exposed rock");
            for (int k = 3; k < names.Count; k++) Assert.That(worst[k], Is.LessThan(TOL), $"{names[k]}: {worstAt[k]}");
        }
    }
}
