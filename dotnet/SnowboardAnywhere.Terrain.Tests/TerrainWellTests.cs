using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// FEAT-437 (U-48): tree wells on Vail in TS's February snowpack, from U-44's trees (the cells TreeStream builds).
    /// Near an isolated Engelmann spruce (17 m, off piste): the wells and a board ridden 0.8 m past its trunk against TS's own
    /// TreeWells and Rider in Node (fixtures/wells/vail-spruce.json, from tools/wells/well_vectors.mjs on this test's
    /// inputs), the same ride on the pack's ground, and the drawn snow at the well's vertices against the ridden snow. Down
    /// Born Free (a groomer): no well under the board, the ride the same with and without wells. Ignored without packs/vail.
    /// </summary>
    public sealed class TerrainWellTests
    {
        /// <summary>the spruce (found by scanning the cells within 2.5 km of the start for a lone tall spruce with deep snow)</summary>
        const double SX = 523.60, SY = -43.76;
        const double DT = 1.0 / 120, STEP = 0.25;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Fixture => Terrains.Fixture("wells", "vail-spruce.json");

        TerrainQuadtree terrain;
        readonly TestHost host = new TestHost();
        TreeGenerator gen;
        readonly Dictionary<(int, int), TreeCell> cells = new Dictionary<(int, int), TreeCell>();

        [SetUp]
        public void Open()
        {
            terrain = Terrains.Open(Terrains.PackDir("vail"), host, new ConcurrentQueue<string>());
            var p = terrain.Pack;
            foreach (var s in p.Sets) s.LoadAll(); // the rides read anywhere along their lines
            p.Mask?.LoadAll();
            p.Moguls?.LoadAll();
            terrain.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
            gen = new TreeGenerator(p, Terrains.Contract);
            terrain.SetTrees(new TreeCellSource(p, () => cells));
        }

        [TearDown]
        public void Close()
        {
            terrain?.Close();
            terrain = null;
            Assert.IsEmpty(host.Failures, "no build threw");
        }

        /// <summary>the cells under a rect, as TreeStream builds them near the camera (Forest 1, trimmed)</summary>
        void Cells(double x0, double y0, double x1, double y1)
        {
            var inst = terrain.Pack.Meta.Instances;
            for (int cy = (int)Math.Floor((y0 - inst.MinY) / inst.CellSize); cy <= (int)Math.Floor((y1 - inst.MinY) / inst.CellSize); cy++)
                for (int cx = (int)Math.Floor((x0 - inst.MinX) / inst.CellSize); cx <= (int)Math.Floor((x1 - inst.MinX) / inst.CellSize); cx++)
                    if (!cells.ContainsKey((cx, cy))) cells[(cx, cy)] = gen.Build(cx, cy, 1, trim: true);
        }

        /// <summary>settled round (x, y), the focus 1.7 m over the ridden ground (wells and bumps in)</summary>
        void Settle(double x, double y)
        {
            terrain.Finish();
            Terrains.Settle(terrain, x, y, terrain.GroundNow(x, y) + 1.7 - terrain.Tiles.GroundNow(x, y));
        }

        /// <summary>a heights grid, bilinear (the same arithmetic as well_vectors.mjs), plus the wells; normals as wellcheck's</summary>
        sealed class GridGround : IGround
        {
            public double x0, y0; public int nx, ny; public double[] h; public TreeWells wells;
            public double baseAt(double x, double y)
            {
                double fx = (x - x0) / STEP, fy = (y - y0) / STEP;
                int i = Math.Max(0, Math.Min(nx - 2, (int)Math.Floor(fx))), j = Math.Max(0, Math.Min(ny - 2, (int)Math.Floor(fy)));
                double tx = fx - i, ty = fy - j;
                double a = h[j * nx + i] + (h[j * nx + i + 1] - h[j * nx + i]) * tx, b = h[(j + 1) * nx + i] + (h[(j + 1) * nx + i + 1] - h[(j + 1) * nx + i]) * tx;
                return a + (b - a) * ty;
            }
            public double groundHeight(double x, double y, double z = double.NaN) => baseAt(x, y) + (wells != null ? wells.at(x, y) : 0);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                // DetMath: the TS script's Math.hypot, as the ride is held to TS's at 1e-9
                double d = 0.25, nx_ = -(groundHeight(x + d, y) - groundHeight(x - d, y)) / (2 * d), ny_ = -(groundHeight(x, y + d) - groundHeight(x, y - d)) / (2 * d), l = DetMath.hypot(nx_, ny_, 1);
                o[0] = nx_ / l; o[1] = ny_ / l; o[2] = 1 / l;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        /// <summary>straight down from (x, y) at 8 m/s along `u` (unit, downhill) for `secs`: the lowest the board sat under `under`, and where</summary>
        static (double low, double lx, double ly, Rider r) Ride(IGround g, double x, double y, double ux, double uy, double slope, double secs, Func<double, double, double> under, Action<Rider> each = null)
        {
            var r = new Rider(g, null);
            r.Reset(x, y, Math.Atan2(ux, uy));
            r.Vx = 8 * ux; r.Vy = 8 * uy; r.Vz = -slope * 8;
            var inp = new Sim.Input();
            double low = double.PositiveInfinity, lx = 0, ly = 0;
            for (int k = 0; k / 120.0 < secs; k++)
            {
                each?.Invoke(r);
                r.Update(DT, inp);
                double d = r.Z - under(r.X, r.Y);
                if (r.OnGround && d < low) { low = d; lx = r.X; ly = r.Y; }
            }
            return (low, lx, ly, r);
        }

        // "R" is the shortest round-trip form on .NET Core, as JS prints it; Mono printed 17 digits where 15 did not round-trip
        static string F(double v) => v.ToString("R", Inv);

        [Test]
        public void BoardDropsIntoASprucesWell()
        {
            Cells(SX - 200, SY - 200, SX + 200, SY + 200);
            // the spruce: the tallest kit spruce within 1 m of the spot
            double tx = 0, ty = 0, th = 0;
            foreach (var c in cells.Values)
                for (int i = 0, o = 0; i < c.Count; i++, o += 6)
                    if (c.Species[i] == 0 && Math.Abs(c.Records[o] - SX) < 1 && Math.Abs(c.Records[o + 1] - SY) < 1 && c.Records[o + 3] > th) { tx = c.Records[o]; ty = c.Records[o + 1]; th = c.Records[o + 3]; }
            Assert.Greater(th, 10, "the spruce");
            var g = terrain.Moguls.Ground;
            var wells = terrain.Wells.Sim;
            terrain.Wells.Follow(tx, ty);
            Assert.Greater(wells.count, 0, "wells stamped");

            // the inputs TS gets: every tree the wells read, with the fall line and groomed share at its base
            var sb = new StringBuilder();
            double ox = wells.x0, oy = wells.y0;
            sb.Append($"{{\"window\":[{F(ox)},{F(oy)}],\"update\":[{F(tx)},{F(ty)}],\"snow\":{{\"month\":2,\"day\":\"mid\",\"newSnow\":0}},\"trees\":[");
            int nt = 0;
            var fall = new double[2];
            new TreeCellSource(terrain.Pack, () => cells).forEachTree(ox + 8, oy + 8, ox + TreeWells.SIZE - 8, oy + TreeWells.SIZE - 8, (x, y, z, h, cr, sp) =>
            {
                g.fallAt(x, y, fall);
                sb.Append(nt++ == 0 ? "" : ",").Append($"[{F(x)},{F(y)},{F(z)},{F(h)},{F(cr)},{sp},{F(fall[0])},{F(fall[1])},{F(g.groomedAt(x, y))}]");
            });
            sb.Append("],");

            // the ride: from 20 m up the fall line, 0.8 m to the trunk's side, 8 m/s down it for 4 s
            g.fallAt(tx, ty, fall);
            // DetMath: the TS script's Math.hypot; the ride's start is in the fixture's inputs
            double slope = DetMath.hypot(fall[0], fall[1]), ux = fall[0] / slope, uy = fall[1] / slope;
            double rx = tx - 20 * ux - 0.8 * uy, ry = ty - 20 * uy + 0.8 * ux, secs = 4;
            // a 0.25 m grid of the ground without the wells round the line, for both games to ride
            var grid = new GridGround { x0 = Math.Floor(Math.Min(rx, tx + 14 * ux) - 6), y0 = Math.Floor(Math.Min(ry, ty + 14 * uy) - 6) };
            grid.nx = (int)((Math.Ceiling(Math.Max(rx, tx + 14 * ux) + 6) - grid.x0) / STEP) + 1;
            grid.ny = (int)((Math.Ceiling(Math.Max(ry, ty + 14 * uy) + 6) - grid.y0) / STEP) + 1;
            grid.h = new double[grid.nx * grid.ny];
            Func<double, double, double> bare = (x, y) => g.demHeight(x, y) + g.trenchAt(x, y) + g.bumpAt(x, y);
            for (int j = 0; j < grid.ny; j++) for (int i = 0; i < grid.nx; i++) grid.h[j * grid.nx + i] = bare(grid.x0 + i * STEP, grid.y0 + j * STEP);
            sb.Append($"\"grid\":{{\"x0\":{F(grid.x0)},\"y0\":{F(grid.y0)},\"step\":{F(STEP)},\"nx\":{grid.nx},\"ny\":{grid.ny},\"h\":[");
            for (int k = 0; k < grid.h.Length; k++) sb.Append(k == 0 ? "" : ",").Append(F(grid.h[k]));
            sb.Append($"]}},\"ride\":{{\"x\":{F(rx)},\"y\":{F(ry)},\"ux\":{F(ux)},\"uy\":{F(uy)},\"slope\":{F(slope)},\"seconds\":{F(secs)}}},");
            sb.Append($"\"probe\":{{\"x0\":{F(tx - 3)},\"y0\":{F(ty - 3)},\"step\":{F(STEP)},\"n\":25}}}}");
            string inputs = sb.ToString();

            var probe = new List<double>();
            for (int j = 0; j < 25; j++) for (int i = 0; i < 25; i++) probe.Add(wells.at(tx - 3 + i * STEP, ty - 3 + j * STEP));
            double trunk = wells.at(tx + 0.3, ty), at3 = wells.at(tx + 3, ty);
            grid.wells = wells;
            var past = Ride(grid, rx, ry, ux, uy, slope, secs, grid.baseAt);
            grid.wells = null;
            var clear = Ride(grid, rx, ry, ux, uy, slope, secs, grid.baseAt);
            TestContext.WriteLine($"TerrainWellTests: spruce at ({tx:F2}, {ty:F2}), {th:F1} m; {wells.count} wells in the window at ({ox}, {oy}) from {nt} trees; " +
                      $"{trunk:F3} m by the trunk, {at3:F3} m at 3 m; on the grid the board's lowest {past.low:F4} m at ({past.lx:F2}, {past.ly:F2}) against {clear.low:F4} m with no well");

            if (!File.Exists(Fixture) || Environment.GetEnvironmentVariable("SBA_WELLS_WRITE") == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Fixture));
                File.WriteAllText(Path.ChangeExtension(Fixture, ".in.json"), inputs + "\n");
                Assert.Inconclusive($"wrote {Path.ChangeExtension(Fixture, ".in.json")}: run node tools/wells/well_vectors.mjs <TS game dir> on it");
            }
            var ts = JsonSerializer.Deserialize<TsVectors>(File.ReadAllText(Fixture), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.AreEqual(inputs, ts.Inputs, "the fixture's inputs are this test's (rerun with SBA_WELLS_WRITE=1 and the TS script when the pack or trees change)");
            Assert.AreEqual(ts.Count, wells.count, "wells stamped, TS");
            double worst = 0;
            for (int k = 0; k < probe.Count; k++) worst = Math.Max(worst, Math.Abs(probe[k] - ts.Probe[k]));
            TestContext.WriteLine($"TerrainWellTests: TS: {ts.Count} wells, {ts.Trunk:F3} m by the trunk, the board's lowest {ts.Past:F4} m against {ts.Clear:F4} m; " +
                      $"C# minus TS: wells worst {worst:E1} m over {probe.Count} points, lowest {past.low - ts.Past:E1} m, end ({past.r.X - ts.End[0]:E1}, {past.r.Y - ts.End[1]:E1}, {past.r.Z - ts.End[2]:E1}) m");
            Assert.Less(worst, 1e-12, "the wells, TS");
            Assert.AreEqual(ts.Trunk, trunk, 1e-12, "by the trunk, TS");
            Assert.AreEqual(ts.Past, past.low, 1e-9, "the board's drop, TS");
            Assert.AreEqual(ts.Clear, clear.low, 1e-9, "no well, TS");
            Assert.AreEqual(ts.End[2], past.r.Z, 1e-9, "the ride's end, TS");
            Assert.Less(past.low, clear.low - 0.1, "the board drops into the well");

            // the same ride on the pack's ground, the wells following the board
            Func<double, double, double> noWell = (x, y) => g.groundHeight(x, y) - wells.at(x, y);
            var real = Ride(g, rx, ry, ux, uy, slope, secs, noWell, r => terrain.Wells.Follow(r.X, r.Y));
            var realClear = Ride(new NoWells(g), rx, ry, ux, uy, slope, secs, noWell);
            TestContext.WriteLine($"TerrainWellTests: on the pack's ground the board's lowest {real.low:F4} m at ({real.lx:F2}, {real.ly:F2}) against {realClear.low:F4} m with no well");
            Assert.Less(real.low, realClear.low - 0.1, "the board drops into the well on the pack's ground");

            // the drawn snow: every 1 m vertex within 4 m of the trunk is the ridden snow
            terrain.Wells.Follow(tx, ty);
            Settle(tx, ty);
            var far = terrain.Pack.Meta.Far;
            double atVert = 0, deepest = 0;
            for (double y = ty - 4; y <= ty + 4; y += 1)
                for (double x = tx - 4; x <= tx + 4; x += 1)
                {
                    double vx = far.MinX + Math.Round(x - far.MinX), vy = far.MinY + Math.Round(y - far.MinY);
                    atVert = Math.Max(atVert, Math.Abs(terrain.SurfaceHeight(vx, vy) - g.groundHeight(vx, vy)));
                    deepest = Math.Min(deepest, terrain.SurfaceHeight(vx, vy) - noWell(vx, vy));
                }
            var (sw, over, _) = terrain.SeamCheck();
            TestContext.WriteLine($"TerrainWellTests: drawn minus ridden at the vertices within 4 m {atVert * 1000:F3} mm; the drawn well {deepest:F3} m deep at its deepest vertex; seams over 1 mm {over} (worst {sw * 1000:F3} mm)");
            Assert.Less(atVert, 1e-3, "drawn = ridden at the vertices");
            Assert.Less(deepest, -0.3, "the well is drawn");
            Assert.AreEqual(0, over, "no seams with the wells in");
        }

        /// <summary>the pack's ground with its wells left out (the no-well ride)</summary>
        sealed class NoWells : IGround
        {
            readonly DemGround g;
            public NoWells(DemGround g) { this.g = g; }
            T Off<T>(Func<T> f) { var w = g.wells; g.wells = null; try { return f(); } finally { g.wells = w; } }
            public double groundHeight(double x, double y, double z = double.NaN) => Off(() => g.groundHeight(x, y, z));
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => Off(() => g.groundNormal(x, y, o, z));
            public double mogulAmp(double x, double y, bool render, double[] line) => g.mogulAmp(x, y, render, line);
            public double wornAt(double x, double y) => g.wornAt(x, y);
            public double[] maskSample(double x, double y, double[] o) => g.maskSample(x, y, o);
            public double[] exposureAt(double x, double y, double[] o) => g.exposureAt(x, y, o);
            public int coarseFallbacks => g.coarseFallbacks;
            public bool physicsSampling { get => g.physicsSampling; set => g.physicsSampling = value; }
        }

        [Test]
        public void NoWellOnAGroomer()
        {
            var g = terrain.Moguls.Ground;
            var run = RunStart.Find(terrain.Pack.Features, "Born Free");
            Assert.NotNull(run, "Born Free");
            double lx = double.MaxValue, ly = double.MaxValue, hx = double.MinValue, hy = double.MinValue;
            foreach (var p in run.Points) { lx = Math.Min(lx, p[0]); ly = Math.Min(ly, p[1]); hx = Math.Max(hx, p[0]); hy = Math.Max(hy, p[1]); }
            Cells(Math.Max(lx, run.X - 400), Math.Max(ly, run.Y - 400), Math.Min(hx, run.X + 400), Math.Min(hy, run.Y + 400));
            var wells = terrain.Wells.Sim;
            Rider Go(IGround ground, Action<Rider> each)
            {
                var r = new Rider(ground, null);
                r.Reset(run.X, run.Y, run.Heading);
                r.Surface.Groomed = run.Groomed ? 1 : 0;
                var inp = new Sim.Input();
                for (int k = 0; k / 120.0 < 12; k++) { each?.Invoke(r); r.Update(DT, inp); }
                return r;
            }
            double under = 0, groomed = 1; int maxCount = 0, stamps = 0;
            var tmp = new double[4];
            var with = Go(g, r =>
            {
                terrain.Wells.Follow(r.X, r.Y);
                maxCount = Math.Max(maxCount, wells.count);
                stamps++;
                under = Math.Min(under, wells.at(r.X, r.Y));
                groomed = Math.Min(groomed, g.maskSample(r.X, r.Y, tmp)[2]);
            });
            var without = Go(new NoWells(g), null);
            TestContext.WriteLine($"TerrainWellTests: Born Free, 12 s from ({run.X:F1}, {run.Y:F1}): {with.Distance:F0} m, groomed share under the board at least {groomed:F2}; " +
                      $"up to {maxCount} wells in the window off the piste, the deepest under the board {under:F4} m; end z {with.Z:F4} against {without.Z:F4} m with no wells");
            Assert.Greater(with.Distance, 50, "rode down Born Free");
            Assert.Greater(maxCount, 0, "wells in the trees beside the piste");
            Assert.AreEqual(0, under, "no well under the board");
            Assert.AreEqual(without.X, with.X, 0, "the same ride");
            Assert.AreEqual(without.Y, with.Y, 0, "the same ride");
            Assert.AreEqual(without.Z, with.Z, 0, "the same ride");
        }

        /// <summary>the TS script's output (its "ts" commit is not read)</summary>
        sealed class TsVectors
        {
            public string Inputs { get; set; }
            public int Count { get; set; }
            public double Trunk { get; set; }
            public double Past { get; set; }
            public double Clear { get; set; }
            public double[] Probe { get; set; }
            public double[] End { get; set; }
        }
    }
}
