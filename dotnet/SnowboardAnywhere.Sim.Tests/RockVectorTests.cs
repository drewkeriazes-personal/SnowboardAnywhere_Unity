using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// RockShape against TS world/Rocks.ts (fixtures/rocks/rocks.json, tools/trees/rock_shrub_vectors.mjs): the four
    /// variant meshes vertex for vertex, and 96 placements on flat, sloped and diagonal ground with their collider fits.
    /// The meshes go through sin, which differs in the last bits between V8 and .NET, so they compare to 1e-6.
    /// </summary>
    public class RockVectorTests
    {
        static Dictionary<string, object> fixture;

        static Dictionary<string, object> Fixture()
        {
            if (fixture != null) return fixture;
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "rocks", "rocks.json");
                if (File.Exists(p)) return fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(p));
            }
            throw new FileNotFoundException("no fixtures/rocks/rocks.json above the test directory");
        }

        static double[] Nums(object o) => ((List<object>)o).ConvertAll(x => (double)x).ToArray();

        static void Same(double[] want, float[] got, string what)
        {
            Assert.AreEqual(want.Length, got.Length, what + " count");
            for (int i = 0; i < want.Length; i++) Assert.AreEqual(want[i], got[i], 1e-6, $"{what}[{i}]");
        }

        [Test]
        public void MeshesMatchTs()
        {
            var variants = (List<object>)Fixture()["variants"];
            Assert.AreEqual(RockShape.Variants, variants.Count);
            for (int v = 0; v < variants.Count; v++)
            {
                var want = (Dictionary<string, object>)variants[v];
                var got = RockShape.Variant(v);
                Same(Nums(want["positions"]), got.Positions, $"variant {v} positions");
                Same(Nums(want["shade"]), got.Shade, $"variant {v} shade");
                Same(Nums(want["points"]), got.Points, $"variant {v} points");
            }
        }

        [Test]
        public void PlacementsAndFitsMatchTs()
        {
            var m = new double[16];
            int fits = 0, walls = 0;
            foreach (Dictionary<string, object> p in (List<object>)Fixture()["placed"])
            {
                double N(string k) => (double)p[k];
                var nn = Nums(p["nn"]);
                string at = $"variant {N("v")} type {N("type")} size {N("size")} normal ({nn[0]:F2}, {nn[1]:F2}, {nn[2]:F2})";
                RockShape.Place(m, N("x"), N("y"), N("z"), N("size"), N("yaw"), N("type"), nn);
                var want = Nums(p["m"]);
                for (int i = 0; i < 16; i++) Assert.AreEqual(want[i], m[i], 1e-9 * Math.Max(1, Math.Abs(want[i])), $"{at} m[{i}]");
                bool has = RockShape.Fit(RockShape.Variant((int)N("v")).Points, m, N("x"), N("y"), N("z"), nn, out var fit);
                Assert.AreEqual(p["fit"] != null, has, at + " has a collider");
                if (!has) continue;
                var f = (Dictionary<string, object>)p["fit"];
                fits++;
                Assert.AreEqual((double)f["x"], fit.X, 1e-5, at + " x");
                Assert.AreEqual((double)f["y"], fit.Y, 1e-5, at + " y");
                Assert.AreEqual((double)f["radius"], fit.Radius, 1e-5, at + " radius");
                Assert.AreEqual((double)f["top"], fit.Top, 1e-5, at + " top");
                Assert.AreEqual((double)f["base"], fit.Base, 1e-5, at + " base");
                Assert.AreEqual((double)f["ground"], fit.Ground, 1e-5, at + " ground");
                Assert.AreEqual((bool)f["wall"], fit.Wall, at + " wall");
                if (fit.Wall) walls++;
            }
            TestContext.WriteLine($"{fits} fits compared, {walls} of them walls");
            Assert.Greater(fits, 20);
            Assert.Greater(walls, 0);
            Assert.Greater(fits, walls);
        }

        /// <summary>one point showing: no spread to fit, so the collider keeps its 0.2 m floor</summary>
        [Test]
        public void ASliverKeepsTheMinimumRadius()
        {
            var identity = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
            Assert.IsTrue(RockShape.Fit(new[] { 0f, 0.5f, 0f }, identity, 0, 0, 0, new double[] { 0, 0, 1 }, out var fit));
            Assert.AreEqual(0.2, fit.Radius, 1e-12);
            Assert.AreEqual(0.5, fit.Top, 1e-12);
            Assert.AreEqual(-1, fit.Base, 1e-12);
        }
    }
}
