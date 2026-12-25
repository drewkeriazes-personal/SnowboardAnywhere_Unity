using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Roads.EditorTests
{
    /// <summary>
    /// FEAT-443 (U-54): road ribbons and bridges against the TS game on Vail (fixtures/roads/vail-roads-bridges.json,
    /// tools/roads_vectors.mjs). The same height tiles are loaded on both sides; skipped without the vail pack.
    /// </summary>
    public sealed class RoadsVectorTests
    {
        Dictionary<string, object> fx;
        PackReader pack;
        GameObject go;
        Bridges b;

        [OneTimeSetUp]
        public void Load()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            fx = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "roads", "vail-roads-bridges.json"))));
            pack = PackReader.Load(dir);
            Assume.That(pack.Meta.Build, Is.EqualTo((string)fx["build"]), "the fixture was made on another build of the vail pack");
            pack.Coarse.LoadAll(); pack.Mid.LoadAll(); pack.Far.LoadAll();
            foreach (var t in List("fineTiles")) { var a = (List<object>)t; pack.Fine.LoadTile(I(a[0]), I(a[1])); }
            // the bridges as the TS script makes them: the rider sweeps the pack on a grid; the roads then read their decks
            go = new GameObject("bridges test");
            b = go.AddComponent<Bridges>();
            b.Init(pack);
            var s = List("sweep").Select(D).ToArray();
            for (double y = s[0]; y <= s[1]; y += s[2])
                for (double x = s[0]; x <= s[1]; x += s[2]) b.Maintain(1, x, y);
        }

        [OneTimeTearDown]
        public void Close() { if (go != null) Object.DestroyImmediate(go); }

        List<object> List(string k, Dictionary<string, object> o = null) => (List<object>)(o ?? fx)[k];
        static int I(object v) => (int)(double)v;
        static double D(object v) => (double)v;

        [Test]
        public void TheBridgesAreOneMeshInTheSharedMaterial()
        {
            var one = new GameObject("one tick of bridges");
            try
            {
                var some = one.AddComponent<Bridges>();
                some.Init(pack);
                Assert.Greater(some.Mesh.vertexCount, 0);
                var drawn = one.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(1, drawn.Length);
                Assert.AreSame(BuiltLook.Material, drawn[0].sharedMaterial);
                Assert.AreSame(some.Mesh, drawn[0].GetComponent<MeshFilter>().sharedMesh);
            }
            finally { Object.DestroyImmediate(one); }
        }

        [Test]
        public void BridgeDecksAndRailingsMatchTs()
        {
            var decks = List("decks");
            Assert.AreEqual(decks.Count, b.Decks.all.Count, "decks");
            for (int i = 0; i < decks.Count; i++)
            {
                var want = ((List<object>)decks[i]).Select(D).ToArray();
                var d = b.Decks.all[i];
                var got = new[] { d.ax, d.ay, d.az, d.bx, d.by, d.bz, d.hw };
                for (int k = 0; k < 7; k++) Assert.AreEqual(want[k], got[k], 1e-9, $"deck {i} field {k}");
            }
            var walls = List("walls");
            Assert.AreEqual(walls.Count, b.Walls.Count, "walls");
            double worst = 0;
            for (int i = 0; i < walls.Count; i++)
            {
                var want = ((List<object>)walls[i]).Select(D).ToArray();
                for (int k = 0; k < 6; k++) worst = Math.Max(worst, Math.Abs(want[k] - b.Walls[i][k]));
            }
            Assert.Less(worst, 1e-9, "railing walls");
            // the sim rides them: over each deck's middle the deck is the ground (a plane far below stands for the gully)
            var ground = new DeckGround(new Sim.PlaneGround(0), b.Decks);
            var n = new double[3];
            foreach (var d in b.Decks.all)
            {
                double mx = (d.ax + d.bx) / 2, my = (d.ay + d.by) / 2;
                Assert.AreEqual((d.az + d.bz) / 2, ground.groundHeight(mx, my), 1e-9, "deck height");
                Assert.AreEqual(0, ground.groundHeight(mx, my, (d.az + d.bz) / 2 - 3), "well below a deck: the terrain");
                ground.groundNormal(mx, my, n);
                Assert.AreEqual(0, n[0] * (d.bx - d.ax) + n[1] * (d.by - d.ay) + n[2] * (d.bz - d.az), 1e-9, "the deck's plane");
            }
            Debug.Log($"RoadsVectorTests: {decks.Count} decks and {walls.Count} railing walls as TS, worst wall error {worst:G3} m, decks at z {b.Decks.all.Min(d => Math.Min(d.az, d.bz)):F2} to {b.Decks.all.Max(d => Math.Max(d.az, d.bz)):F2} m");
        }

        /// <summary>TS Roads.height: the first set with data at (x, y), else the way's own z</summary>
        double TsHeight(double x, double y, double own)
        {
            foreach (var s in pack.Sets)
                if (s.Contains(x, y)) { double h = s.Sample(x, y); if (!double.IsNaN(h)) return h; }
            return own;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RibbonsMatchTs(bool minor)
        {
            var net = new RoadNetwork(pack.Features);
            var roads = List("roadIdx").Select(i => pack.Features.Roads[I(i)]).Where(r => RoadNetwork.IsMinor(r.Kind) == minor).ToList();
            var want = (Dictionary<string, object>)((Dictionary<string, object>)fx["ribbons"])[minor ? "minor" : "major"];
            double worstXY = 0, worstZ = 0, worstC = 0, worstN = 0;
            var n3 = new double[3];
            foreach (bool onSnow in new[] { false, true })
            {
                var r = net.Build(roads, onSnow);
                var wx = List("x", want);
                Assert.AreEqual(wx.Count, r.Count, "vertices");
                CollectionAssert.AreEqual(List(onSnow ? "indexOnSnow" : "index", want).Select(I).ToList(), r.index, onSnow ? "triangles, on snow" : "triangles");
                if (onSnow) continue;
                for (int i = 0; i < r.Count; i++)
                {
                    worstXY = Math.Max(worstXY, Math.Max(Math.Abs(r.x[i] - D(wx[i])), Math.Abs(r.y[i] - D(List("y", want)[i]))));
                    worstZ = Math.Max(worstZ, Math.Abs(TsHeight(r.x[i], r.y[i], r.z[i]) + RoadNetwork.LIFT - D(List("z", want)[i])));
                    var c = r.color[i];
                    worstC = Math.Max(worstC, Math.Max(Math.Abs(c.r - D(List("r", want)[i])), Math.Max(Math.Abs(c.g - D(List("g", want)[i])), Math.Abs(c.b - D(List("b", want)[i])))));
                    b.Decks.GroundNormal(pack, r.x[i], r.y[i], n3);
                    worstN = Math.Max(worstN, Math.Max(Math.Abs(n3[0] - D(List("nx", want)[i])), Math.Max(Math.Abs(n3[1] - D(List("ny", want)[i])), Math.Abs(n3[2] - D(List("nz", want)[i])))));
                }
            }
            Debug.Log($"RoadsVectorTests: {(minor ? "minor" : "major")} ribbons, {List("x", want).Count} vertices as TS; worst x, y {worstXY:G3} m, z {worstZ:G3} m, colour {worstC:G3}, normal {worstN:G3}");
            // TS keeps positions in a Float32Array (half a millimetre at 6 km) and the fixture rounds to 1e-5
            Assert.Less(worstXY, 2e-3, "x, y");
            Assert.Less(worstZ, 2e-3, "z");
            Assert.Less(worstC, 1e-4, "colour");
            Assert.Less(worstN, 1e-3, "normal");
        }
    }
}
