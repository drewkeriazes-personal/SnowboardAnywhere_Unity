using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// FEAT-432 (U-43): on a Vail mogul field (the Back Bowls gateway's bumps, amplitude 0.61, TS's February season) the drawn
    /// snow is the ground the sim rides: at every 1 m vertex the drawn height is <see cref="DemGround.groundHeight"/>, and
    /// between them it is <see cref="DrawnGround.height"/> up to the base DEM's own triangle error. -nomoguls rebuilds the
    /// bump chunks flat. Skipped without packs/vail.
    /// </summary>
    public sealed class TerrainMogulTests
    {
        const double X = -520, Y = -6;
        TerrainLod terrain;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            terrain = new GameObject("terrain test").AddComponent<TerrainLod>();
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            terrain.Init();
            terrain.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
        }

        [TearDown]
        public void Close() { if (terrain != null) Object.DestroyImmediate(terrain.gameObject); }

        void Settle()
        {
            terrain.Finish();
            var focus = WorldFrame.ToUnity(X, Y, terrain.GroundNow(X, Y) + 1.7);
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);
        }

        [Test]
        public void DrawnSnowIsTheRiddenSnow()
        {
            Settle();
            var g = terrain.Moguls.Ground;
            var dg = new DrawnGround(g);
            var far = terrain.Pack.Meta.Far;
            double ox = far.MinX, oy = far.MinY;
            double atVert = 0, bumps = 0, vsDrawn = 0, vsExact = 0;
            int n = 0;
            for (double y = Y - 20; y <= Y + 20; y += 0.37)
                for (double x = X - 20; x <= X + 20; x += 0.41)
                {
                    double drawn = terrain.SurfaceHeight(x, y);
                    vsDrawn = Math.Max(vsDrawn, Math.Abs(drawn - dg.height(x, y)));
                    vsExact = Math.Max(vsExact, Math.Abs(drawn - g.groundHeight(x, y)));
                    double vx = ox + Math.Round(x - ox), vy = oy + Math.Round(y - oy);
                    atVert = Math.Max(atVert, Math.Abs(terrain.SurfaceHeight(vx, vy) - g.groundHeight(vx, vy)));
                    bumps = Math.Max(bumps, Math.Abs(g.bumpAt(x, y)));
                    n++;
                }
            Debug.Log($"TerrainMogulTests: {n} points within 20 m of ({X}, {Y}): bumps up to {bumps:F3} m; drawn minus the sim's ground " +
                      $"at the vertices {atVert * 1000:F3} mm; drawn minus DrawnGround {vsDrawn * 1000:F1} mm, minus the exact bumps {vsExact * 1000:F1} mm");
            Assert.Greater(bumps, 0.2, "a mogul field here");
            Assert.Less(atVert, 1e-3, "drawn = ridden at the vertices");
            Assert.Less(vsDrawn, vsExact, "DrawnGround is nearer the drawn snow than the exact bumps");
            Assert.Less(vsDrawn, 0.02, "drawn minus DrawnGround");
            var (worst, over, _) = terrain.SeamCheck();
            Assert.AreEqual(0, over, $"seams with the bumps in (worst {worst * 1000:F3} mm)");

            terrain.SetMoguls(0, TerrainMoguls.SeasonCreep(2, 2026)); // -nomoguls
            Settle();
            double flat = 0;
            for (double y = Y - 20; y <= Y + 20; y += 1)
                for (double x = X - 20; x <= X + 20; x += 1)
                {
                    double vx = ox + Math.Round(x - ox), vy = oy + Math.Round(y - oy);
                    flat = Math.Max(flat, Math.Abs(terrain.SurfaceHeight(vx, vy) - (g.demHeight(vx, vy) + g.trenchAt(vx, vy))));
                }
            Debug.Log($"TerrainMogulTests: -nomoguls: drawn minus the DEM and trench at the vertices {flat * 1000:F3} mm");
            Assert.Less(flat, 1e-3, "no bumps drawn");
        }
    }
}
