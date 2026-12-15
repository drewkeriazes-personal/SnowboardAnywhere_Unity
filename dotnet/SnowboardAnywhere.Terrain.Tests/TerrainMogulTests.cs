using System;
using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// FEAT-432 (U-43): on a Vail mogul field (the Back Bowls gateway's bumps, amplitude 0.61, TS's February season) the drawn
    /// snow is the ground the sim rides: at every 1 m vertex the drawn height is <see cref="DemGround.groundHeight"/>, between
    /// them the triangles over those, and their bumps are <see cref="DrawnGround"/>'s (it corrects only the bumps, as TS: the
    /// DEM's and trench's own triangle error stays). -nomoguls rebuilds the bump chunks flat. Ignored without packs/vail.
    /// </summary>
    public sealed class TerrainMogulTests
    {
        const double X = -520, Y = -6;
        TerrainQuadtree terrain;
        readonly TestHost host = new TestHost();

        [SetUp]
        public void Open()
        {
            terrain = Terrains.Open(Terrains.PackDir("vail"), host, new ConcurrentQueue<string>());
            terrain.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
        }

        [TearDown]
        public void Close()
        {
            terrain?.Close();
            terrain = null;
            Assert.IsEmpty(host.Failures, "no build threw");
        }

        /// <summary>every batch finished as it goes, the focus 1.7 m over the ridden ground (bumps in)</summary>
        void Settle()
        {
            terrain.Finish();
            Terrains.Settle(terrain, X, Y, terrain.GroundNow(X, Y) + 1.7 - terrain.Tiles.GroundNow(X, Y), finishEachTick: true);
        }

        [Test]
        public void DrawnSnowIsTheRiddenSnow()
        {
            Settle();
            var g = terrain.Moguls.Ground;
            var dg = new DrawnGround(g);
            var far = terrain.Pack.Meta.Far;
            double ox = far.MinX, oy = far.MinY;
            // the 1 m triangles over a function's values at the vertices (split along (i, j) to (i + 1, j + 1), as ChunkMesh)
            double Tri(Func<double, double, double> f, double x, double y)
            {
                double i = Math.Floor(x - ox), j = Math.Floor(y - oy), u = x - ox - i, v = y - oy - j;
                double F(int di, int dj) => f(ox + i + di, oy + j + dj);
                return u >= v ? F(0, 0) + (F(1, 0) - F(0, 0)) * u + (F(1, 1) - F(1, 0)) * v : F(0, 0) + (F(0, 1) - F(0, 0)) * v + (F(1, 1) - F(0, 1)) * u;
            }
            Func<double, double, double> ride = (x, y) => g.groundHeight(x, y), baseH = (x, y) => g.demHeight(x, y) + g.trenchAt(x, y);
            double atVert = 0, mesh = 0, bumpPart = 0, baseErr = 0, bumps = 0, vsExact = 0;
            int n = 0;
            for (double y = Y - 20; y <= Y + 20; y += 0.37)
                for (double x = X - 20; x <= X + 20; x += 0.41)
                {
                    double drawn = terrain.SurfaceHeight(x, y);
                    double vx = ox + Math.Round(x - ox), vy = oy + Math.Round(y - oy);
                    atVert = Math.Max(atVert, Math.Abs(terrain.SurfaceHeight(vx, vy) - ride(vx, vy)));
                    mesh = Math.Max(mesh, Math.Abs(drawn - Tri(ride, x, y)));
                    // what DrawnGround leaves out is the DEM's and trench's own triangle error, not the bumps'
                    double be = Tri(baseH, x, y) - baseH(x, y);
                    bumpPart = Math.Max(bumpPart, Math.Abs(drawn - dg.height(x, y) - be));
                    baseErr = Math.Max(baseErr, Math.Abs(be));
                    vsExact = Math.Max(vsExact, Math.Abs(drawn - ride(x, y)));
                    bumps = Math.Max(bumps, Math.Abs(g.bumpAt(x, y)));
                    n++;
                }
            TestContext.WriteLine($"TerrainMogulTests: {n} points within 20 m of ({X}, {Y}): bumps up to {bumps:F3} m; drawn minus the sim's ground at the vertices " +
                      $"{atVert * 1000:F3} mm, minus the triangles over them {mesh * 1000:F3} mm; drawn minus DrawnGround, past the DEM and trench's own " +
                      $"triangle error ({baseErr * 1000:F1} mm), {bumpPart * 1000:F3} mm; drawn minus the exact ground {vsExact * 1000:F1} mm");
            Assert.Greater(bumps, 0.2, "a mogul field here");
            Assert.Less(atVert, 1e-3, "drawn = ridden at the vertices");
            Assert.Less(mesh, 1e-3, "drawn = the triangles over the ridden vertices");
            Assert.Less(bumpPart, 1e-3, "DrawnGround's bumps are the drawn bumps");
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
            TestContext.WriteLine($"TerrainMogulTests: -nomoguls: drawn minus the DEM and trench at the vertices {flat * 1000:F3} mm");
            Assert.Less(flat, 1e-3, "no bumps drawn");
        }
    }
}
