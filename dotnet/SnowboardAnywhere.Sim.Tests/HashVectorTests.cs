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

        /// <summary>a section of [inputs..., want...] rows, each want compared bit for bit</summary>
        static int Rows(string name, Func<List<object>, double[]> got, int wants)
        {
            int n = 0;
            foreach (var row in Section(name).Select(Row))
            {
                double[] g = got(row);
                for (int k = 0; k < wants; k++)
                {
                    double want = D(row[row.Count - wants + k]);
                    // exact, `==` so the JSON's 0 (it has no -0) matches either zero
                    Assert.That(g[k] == want, $"{name} {string.Join(", ", row.Take(row.Count - wants))}: {g[k]:R} vs TS {want:R}");
                    n++;
                }
            }
            return n;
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
            Rows("treeLine01", r => new[] { Hash.treeLine01(D(r[0]), D(r[1]), D(r[2])) }, 1);
            Rows("mogul", r => new[] { Hash.mogul(D(r[0]), D(r[1]), D(r[2])) }, 1);
            Rows("terrainVhash", r => new[] { Hash.terrain01(D(r[0]), D(r[1])) }, 1);
            Rows("species", r => new[] { Hash.species01(D(r[0]), D(r[1]), (int)D(r[2])) }, 1);
            Rows("rock3", r => new double[] { Hash.rock3(D(r[0]), D(r[1]), D(r[2])) }, 1);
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
        /// The sin hash (Rocks.ts) is the one that can't be exact: V8's Math.sin is fdlibm, .NET calls the C runtime's sin
        /// (Windows CRT here, Apple's libm on a Mac), and about 1 in 40 arguments differ in the last bit, which the
        /// * 43758.5453 and fract lift to about 1e-11. The rock variant (`rockIndex`) still matches; it only splits when
        /// a value sits within about 1e-7 of a step.
        /// </summary>
        [Test]
        public void SinHash()
        {
            int exact = 0, rows = 0;
            foreach (var r in Section("sinHash").Select(Row))
            {
                double got = Hash.sin01(D(r[0]) * 0.37 + D(r[1]) * 0.11), want = D(r[2]);
                Assert.That(got, Is.EqualTo(want).Within(1e-9), $"sin01 at {r[0]}, {r[1]}");
                Assert.That(Hash.rockIndex(D(r[0]), D(r[1])), Is.EqualTo(D(r[3])), $"rockIndex at {r[0]}, {r[1]}");
                if (got == want) exact++;
                rows++;
            }
            TestContext.Out.WriteLine($"sin01 exact on {exact} of {rows}");
        }

        [Test]
        public void JsRound() => Rows("round", r => new[] { Js.round(D(r[0])) }, 1);

        [Test]
        public void FreshSeedsDiffer()
        {
            var seeds = Enumerable.Range(0, 8).Select(_ => Rng.freshSeed()).Distinct().Count();
            Assert.That(seeds, Is.GreaterThan(1));
        }
    }
}
