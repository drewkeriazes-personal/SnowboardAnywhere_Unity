using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-20's done-when: every RNG and hash the TS sim and world seeding use gives the TS values exactly, against
    /// fixtures/sim/rng-hash-vectors.json (printed from the TS helpers in Node; the generator is in FEAT-409's PR description).
    /// </summary>
    public class HashVectorTests
    {
        static Dictionary<string, object> vectors;

        static List<object> Section(string name)
        {
            if (vectors == null)
            {
                string path = null;
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null && path == null; d = d.Parent)
                {
                    string p = Path.Combine(d.FullName, "fixtures", "sim", "rng-hash-vectors.json");
                    if (File.Exists(p)) path = p;
                }
                vectors = (Dictionary<string, object>)Json.Parse(File.ReadAllText(path ?? throw new FileNotFoundException("no fixtures/sim above the test directory")));
            }
            return (List<object>)vectors[name];
        }

        static double D(object o) => (double)o;
        static List<object> Row(object o) => (List<object>)o;

        /// <summary>a section of [inputs..., want] rows, each compared exactly (`==`, since the JSON has no -0)</summary>
        static void Rows(string name, Func<List<object>, double> got)
        {
            foreach (var row in Section(name).Select(Row))
            {
                double g = got(row), want = D(row[row.Count - 1]);
                Assert.That(g == want, $"{name} {string.Join(", ", row.Take(row.Count - 1))}: {g:R} vs TS {want:R}");
            }
        }

        [Test]
        public void Mulberry32()
        {
            foreach (var o in Section("rng"))
            {
                var c = (Dictionary<string, object>)o;
                double seed = double.Parse((string)c["seed"], CultureInfo.InvariantCulture);
                var g = new Rng(seed);
                var draws = (List<object>)c["draws"];
                for (int i = 0; i < draws.Count; i++) Assert.That(g.next(), Is.EqualTo(D(draws[i])), $"seed {seed} draw {i}");
                Assert.That(typeof(Rng).GetField("s", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(g), Is.EqualTo((uint)D(c["state"])));
            }
            var r = new Rng(7); r.next(); r.next(); r.seed(99);
            foreach (var w in Section("reseed")) Assert.That(r.next(), Is.EqualTo(D(w)));
        }

        [Test]
        public void CloudsLcg()
        {
            foreach (var o in Section("lcg"))
            {
                var c = (Dictionary<string, object>)o;
                var g = new Lcg(D(c["seed"]));
                foreach (var w in (List<object>)c["draws"]) Assert.That(g.next(), Is.EqualTo(D(w)), $"seed {c["seed"]}");
            }
        }

        [Test]
        public void IntegerHashes()
        {
            Rows("treeLine01", r => Hash.treeLine01(D(r[0]), D(r[1]), D(r[2])));
            Rows("mogul", r => Hash.mogul(D(r[0]), D(r[1]), D(r[2])));
            Rows("terrainVhash", r => Hash.terrain01(D(r[0]), D(r[1])));
            Rows("species", r => Hash.species01(D(r[0]), D(r[1]), (int)D(r[2])));
            Rows("rock3", r => Hash.rock3(D(r[0]), D(r[1]), D(r[2])));
        }

        [Test]
        public void StringHashes()
        {
            foreach (var r in Section("fnv").Select(Row))
            {
                var s = (string)r[0];
                Assert.That(Hash.fnv1a(s), Is.EqualTo((uint)D(r[1])), s);
                Assert.That(Hash.fnv01(s), Is.EqualTo(D(r[2])), s);
            }
        }

        /// <summary>
        /// FEAT-475 (#77): the position hash that replaces TS's sin hash (Rocks.ts, trees/snow.ts). TS's values can't be
        /// the expectation: V8's Math.sin is fdlibm and .NET's is the platform's libm, so they split in the last bit, and
        /// the new hash differs from TS by design (port-decisions.md). These vectors were printed from position01 once and
        /// pin it bit for bit, since TreeKit.hlsl repeats it on the GPU and a pack must look the same on every machine.
        /// </summary>
        [Test]
        public void PositionHash()
        {
            var vectors = new (double x, double y, double h, double rock)[]
            {
                (0, 0, 0.8845467567443848, 8845),
                (30, 0, 0.35731619596481323, 3573),
                (-30, 0, 0.6116836071014404, 6116),
                (-652, 1809, 0.11733347177505493, 1173),
                (1, 1, 0.9612578749656677, 9612),
                (-1, -1, 0.08410906791687012, 841),
                (0.5, -0.25, 0.6520575284957886, 6520),
                (12.75, -3400.5, 0.05954635143280029, 595),
                (-8123.25, 7650.125, 0.5403615832328796, 5403),
                (4095.5, -4096.75, 0.34831446409225464, 3483),
                (-18454.125, 13819.9375, 0.8501470685005188, 8501),
                (3007.8370310366154, 1052.5, 0.2753763198852539, 2753)
            };
            foreach (var (x, y, h, rock) in vectors)
            {
                Assert.That(Hash.position01(x, y), Is.EqualTo(h), $"position01 at {x}, {y}");
                Assert.That(Hash.rockIndex(x, y), Is.EqualTo(rock), $"rockIndex at {x}, {y}");
            }
        }

        /// <summary>
        /// position01 is uniform enough: 20 buckets each within 10 % of their share, on scattered float32 positions
        /// across a 16 km pack and on a whole-metre grid (float bits with long runs of zeros)
        /// </summary>
        [Test]
        public void PositionHashIsUniform()
        {
            var rng = new Rng(77);
            AssertUniform(Enumerable.Range(0, 100_000).Select(_ => Hash.position01((float)((rng.next() - 0.5) * 16000), (float)((rng.next() - 0.5) * 16000))));
            AssertUniform(Enumerable.Range(0, 100_000).Select(i => Hash.position01(i % 400 - 200, i / 400 - 125)));
        }

        static void AssertUniform(IEnumerable<double> draws)
        {
            var counts = new int[20];
            foreach (double h in draws)
            {
                Assert.That(h, Is.GreaterThanOrEqualTo(0).And.LessThan(1));
                counts[(int)(h * counts.Length)]++;
            }
            double share = counts.Sum() / (double)counts.Length;
            Assert.That(counts.All(c => Math.Abs(c - share) < share * 0.1), string.Join(", ", counts));
        }

        [Test]
        public void JsRound() => Rows("round", r => Js.round(D(r[0])));

        [Test]
        public void FreshSeedsDiffer()
        {
            var seeds = Enumerable.Range(0, 8).Select(_ => Rng.freshSeed()).Distinct().Count();
            Assert.That(seeds, Is.GreaterThan(1));
        }
    }
}
