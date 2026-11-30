using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>
    /// U-10 and U-21 done-when: the C# reader against the TS game's reads of the synthetic pack (fixtures/pack/synth.json, written
    /// by the TS repo's game/tools/pack_export.mjs on MapPacker release synth/v5). Needs packs/synth (or SBA_SYNTH_PACK):
    /// `gh release download synth/v5 -R drewkeriazes-personal/MapPacker-SnowboardAnywhere`, unzipped there.
    /// </summary>
    public class SynthParityTests
    {
        static Dictionary<string, object> fixture;
        static PackReader pack;

        static string RepoRoot()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "fixtures", "pack", "synth.json"))) return d.FullName;
            throw new DirectoryNotFoundException("no fixtures/pack/synth.json above the test directory");
        }

        [OneTimeSetUp]
        public void Load()
        {
            string root = RepoRoot();
            fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(root, "fixtures", "pack", "synth.json")));
            string dir = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK") ?? Path.Combine(root, "packs", "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json")))
                Assert.Ignore($"no synth pack at {dir}: download MapPacker release synth/v5 there (or set SBA_SYNTH_PACK)");
            pack = PackReader.Load(dir);
            Assert.That(pack.Meta.Build, Is.EqualTo(fixture["build"]), "the pack is not the build the fixture was exported from");
            pack.LoadAllTiles();
        }

        static HeightSet Named(string k) => k == "fine" ? pack.Fine : k == "coarse" ? pack.Coarse : k == "mid" ? pack.Mid : k == "far" ? pack.Far : throw new ArgumentException(k);

        static Dictionary<string, object> O(object v) => (Dictionary<string, object>)v;
        static List<object> A(object v) => (List<object>)v;

        /// <summary>exact: the same double, bit for bit; returns a line for the first mismatches</summary>
        static int Compare(List<object> samples, string group, List<string> report)
        {
            int bad = 0;
            foreach (var s in samples)
            {
                var r = A(s);
                double x = (double)r[0], y = (double)r[1], want = (double)r[2];
                int set = (int)(double)r[3];
                double got = pack.DemHeight(x, y);
                int gotSet = Array.FindIndex(pack.Sets, h => h.Contains(x, y) && !double.IsNaN(h.Sample(x, y)));
                if (BitConverter.DoubleToInt64Bits(got) == BitConverter.DoubleToInt64Bits(want) && gotSet == set) continue;
                if (bad++ < 10) report.Add($"{group} ({x}, {y}): TS {want:R} set {set}, C# {got:R} set {gotSet}");
            }
            return bad;
        }

        [Test]
        public void GroundHeightSamplesEqualTs()
        {
            var g = O(fixture["groundHeight"]);
            Assert.That(A(g["sets"]).Cast<string>().Select(Named), Is.EqualTo(pack.Sets), "the sets in fallback order");
            var report = new List<string>();
            var all = A(g["samples"]);
            var streaming = O(g["streaming"]);
            var stream = A(streaming["samples"]);
            int bad = Compare(all, "loaded", report);
            // as the TS export does: drop the listed tiles, as if they were still streaming in
            var dropped = O(streaming["dropped"]);
            foreach (var kv in dropped)
            {
                foreach (var t in A(kv.Value)) Named(kv.Key).SetTile((int)(double)A(t)[0], (int)(double)A(t)[1], null);
            }
            try { bad += Compare(stream, "streaming", report); }
            finally { foreach (var kv in dropped) Named(kv.Key).LoadAll(); }
            int n = all.Count + stream.Count;
            TestContext.WriteLine($"{n} height samples, {n - bad} equal bit for bit");
            Assert.That(n, Is.EqualTo(10000));
            Assert.That(bad, Is.Zero, string.Join("\n", report));
        }

        [Test]
        public void MaskSamplesEqualTs()
        {
            var o = new double[4];
            int checks = 0;
            foreach (var s in A(O(fixture["masks"])["samples"]))
            {
                var m = O(s);
                double x = (double)m["x"], y = (double)m["y"];
                foreach (var kv in m)
                {
                    if (kv.Key == "x" || kv.Key == "y") continue;
                    var want = A(kv.Value).Cast<double>().ToArray();
                    double[] got = kv.Key == "maskBilinear" ? pack.Mask.SampleBilinear(x, y, o)
                        : (kv.Key == "mask" ? pack.Mask : kv.Key == "ao" ? pack.Ao : kv.Key == "dir" ? pack.DirSet : kv.Key == "moguls" ? pack.Moguls : pack.Traffic).Sample(x, y, o);
                    Assert.That(got.Take(want.Length), Is.EqualTo(want), $"{kv.Key} at ({x:R}, {y:R})");
                    checks++;
                }
            }
            TestContext.WriteLine($"{checks} mask reads equal");
        }

        /// <summary>U-21: within 1e-12 (TS Math.hypot and the C# square root may differ in the last bits)</summary>
        const double Tol = 1e-12;

        [Test]
        public void NormalsAndHeightByResolutionMatchTs()
        {
            var reads = O(fixture["reads"]);
            var res = A(reads["res"]).Cast<double>().ToArray();
            var n = new double[3];
            double worst = 0;
            var samples = A(reads["samples"]);
            foreach (var s in samples)
            {
                var r = A(s).Cast<double>().ToArray();
                double x = r[0], y = r[1];
                pack.GroundNormal(x, y, n);
                for (int k = 0; k < 3; k++)
                {
                    worst = Math.Max(worst, Math.Abs(n[k] - r[2 + k]));
                    Assert.That(n[k], Is.EqualTo(r[2 + k]).Within(Tol), $"normal[{k}] at ({x:R}, {y:R})");
                }
                Assert.That(pack.FinestRes(x, y), Is.EqualTo(r[5]), $"finestRes at ({x:R}, {y:R})");
                for (int i = 0; i < res.Length; i++)
                {
                    Assert.That(pack.Height(x, y, res[i]), Is.EqualTo(r[6 + i]), $"height at ({x:R}, {y:R}) res {res[i]}");
                    Assert.That(pack.FinestRes(x, y, res[i]), Is.EqualTo(r[6 + res.Length + i]), $"finestRes at ({x:R}, {y:R}) res {res[i]}");
                }
            }
            TestContext.WriteLine($"{samples.Count} normals, worst component error {worst:E2}; heights at {res.Length} resolutions equal");
        }

        [Test]
        public void CoverAndCanopyMatchTs()
        {
            var o = new double[4];
            double worst = 0;
            void Near(double got, double want, string what)
            {
                worst = Math.Max(worst, Math.Abs(got - want));
                Assert.That(got, Is.EqualTo(want).Within(Tol), what);
            }
            foreach (var s in A(O(fixture["cover"])["samples"]))
            {
                var r = A(s).Cast<double>().ToArray();
                Near(pack.Cover.Sample(r[0], r[1], o), r[2], $"coverage at ({r[0]:R}, {r[1]:R})");
                for (int k = 0; k < 4; k++) Near(o[k], r[3 + k], $"cover[{k}] at ({r[0]:R}, {r[1]:R})");
            }
            foreach (var s in A(O(fixture["canopy"])["samples"]))
            {
                var r = A(s).Cast<double>().ToArray();
                Near(pack.CanopyAt(r[0], r[1]), r[2], $"canopy at ({r[0]:R}, {r[1]:R})");
            }
            TestContext.WriteLine($"cover and canopy, worst error {worst:E2}");
        }

        [Test]
        public void BakedTreeLinesMatchTs()
        {
            var want = O(fixture["treeLines"]);
            var tl = pack.LoadTreeLines();
            Assert.That(tl, Is.Not.Null);
            Assert.That(tl.Step, Is.EqualTo((double)want["step"]));
            Assert.That(tl.Lines.Length, Is.EqualTo((double)want["lines"]));
            Assert.That(pack.Meta.TreeLines.Lines, Is.EqualTo(tl.Lines.Length));
            Assert.That(tl.Lines.Sum(l => l.P.Length / 4), Is.EqualTo((double)want["points"]));
            var sums = new double[4];
            foreach (var l in tl.Lines) for (int i = 0; i < l.P.Length; i++) sums[i % 4] += l.P[i];
            Assert.That(sums, Is.EqualTo(A(want["sums"]).Cast<double>().ToArray()), "per-field sums, in the TS order");
            Assert.That(tl.Lines.Count(l => l.Open != null), Is.EqualTo((double)want["opens"]));
            Assert.That(tl.Lines.Sum(l => l.Open ?? 0), Is.EqualTo((double)want["openSum"]));
        }

        [Test]
        public void MetaFieldsAreTyped()
        {
            var m = pack.Meta;
            Assert.That(new[] { m.Bounds.MinX, m.Bounds.MinY, m.Bounds.MaxX, m.Bounds.MaxY }, Is.EqualTo(new[] { -2048.0, -1024, 2048, 3072 }));
            Assert.That((m.SunAzimuth, m.SunElevation), Is.EqualTo((150.0, 35.0)));
            Assert.That(m.Stands.Size, Is.EqualTo(250));
            Assert.That(m.Stands.Cells.Length, Is.EqualTo(16));
            Assert.That(m.Instances.CrownWidths.Widen, Is.EqualTo(new[] { 0.0, 3, 5, 9 }));
            Assert.That(m.Instances.CrownWidths.CrownArea, Is.EqualTo(1.0677));
            Assert.That(m.Instances.FarTreeCells, Is.Null, "synth has no far ring");
            Assert.That(m.Cover.Levels.Single().Stands, Is.EqualTo("cover/pack-stands.png"));
            Assert.That(pack.Cover.Levels.Single().StandsPixels, Is.Not.Null);
            Assert.That(pack.Mask.Dir, Is.EqualTo(Path.Combine(pack.Dir, "mask")));
        }

        [Test]
        public void RecordAndFeatureCountsEqualTs()
        {
            var inst = pack.Meta.Instances;
            var cellsOf = new Dictionary<string, string[]> { ["trees"] = inst.TreeCells, ["shrubs"] = inst.ShrubCells, ["rocks"] = inst.RockCells };
            foreach (var kv in O(fixture["records"]))
            {
                var cells = cellsOf[kv.Key] ?? new string[0];
                long n = cells.Sum(c => (long)pack.ReadRecords(kv.Key, c).Length / PackReader.RecordFloats);
                Assert.That(cells.Length, Is.EqualTo((double)O(kv.Value)["cells"]), kv.Key + " cells");
                Assert.That(n, Is.EqualTo((double)O(kv.Value)["records"]), kv.Key + " records");
            }
            Assert.That(inst.TreeCount, Is.EqualTo((double)O(O(fixture["records"])["trees"])["records"]));
            var f = pack.Features;
            var want = O(fixture["features"]);
            var got = new Dictionary<string, int>
            {
                ["lifts"] = f.Lifts.Count, ["runs"] = f.Runs.Count, ["buildings"] = f.Buildings.Count, ["roads"] = f.Roads.Count,
                ["water"] = f.Water.Count, ["peaks"] = f.Peaks.Count, ["labels"] = f.Labels.Count, ["boundary"] = f.Boundary.Count,
                ["runPoints"] = f.Runs.Sum(r => r.Points.Length), ["liftTowers"] = f.Lifts.Sum(l => l.Towers.Length),
            };
            foreach (var kv in want) Assert.That(got[kv.Key], Is.EqualTo((double)kv.Value), kv.Key);
        }
    }
}
