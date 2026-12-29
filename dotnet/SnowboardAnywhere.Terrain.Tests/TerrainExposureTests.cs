using System;
using System.Collections.Concurrent;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The scoured ridges and talus aprons the chunks carry (<see cref="TerrainExposure"/>): on Vail's China Bowl rim (above
    /// 3,250 m, rock faces and their aprons) each vertex's terms against exposure.ts's formulas worked from the pack's
    /// heights, the mogul field's rock factor, the rider's exposure at the same vertices, and the wells left out. Ignored
    /// without packs/vail or packs/synth.
    /// </summary>
    public sealed class TerrainExposureTests
    {
        /// <summary>China Bowl, the rock outcrop near the north rim (docs/compare/vail/china-bowl-north-rim)</summary>
        const double RimX = 1422, RimY = 290;

        TerrainQuadtree terrain;
        readonly TestHost host = new TestHost();
        readonly ConcurrentQueue<string> log = new ConcurrentQueue<string>();

        [TearDown]
        public void Close()
        {
            terrain?.Close();
            terrain = null;
            Assert.IsEmpty(host.Failures, "no build threw");
        }

        void Open(string slug) => terrain = Terrains.Open(Terrains.PackDir(slug), host, log);

        void Settle(double x, double y) => Terrains.Settle(terrain, x, y, 1.7);

        /// <summary>Unity's Vector4 ==: the squared distance under 1e-5 squared, in float</summary>
        static bool Near(Float4 a, Float4 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z, dw = a.W - b.W;
            return dx * dx + dy * dy + dz * dz + dw * dw < 1e-5f * 1e-5f;
        }

        /// <summary>Unity's Vector3 ==, as <see cref="Near(Float4, Float4)"/></summary>
        static bool Near(Float3 a, Float3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz < 1e-5f * 1e-5f;
        }

        /// <summary>the components, to compare each as Vector4.Equals does (float.Equals per component)</summary>
        static float[] Parts(Float4 v) => new[] { v.X, v.Y, v.Z, v.W };

        /// <summary>a drawn chunk built again through the production build, with the drawn chunk's inputs (and `wells`)</summary>
        ChunkMesh.Output Rebuild(TerrainChunk c, TreeWells wells = null)
        {
            var p = terrain.Pack;
            var o = new ChunkMesh.Output();
            ChunkMesh.Build(o, ChunkMesh.SetsFor(p, c.Res), c.Res <= 8 ? p.Mask : null, p.Meta.ZMin, c.MinX, c.MinY, c.Res, c.Level,
                terrain.Moguls, wells, terrain.Tracks, terrain.Exposure);
            return o;
        }

        const int ChunksPerSpacing = 6;

        static double Dist(TerrainChunk c, double x, double y) =>
            Math.Max(Math.Max(c.MinX - x, x - c.MinX - c.Size), Math.Max(c.MinY - y, y - c.MinY - c.Size));

        /// <summary>the drawn chunks of spacing `res` holding (x, y)</summary>
        TerrainChunk Under(double x, double y, Func<double, bool> res) =>
            terrain.Shown.Where(c => res(c.Res) && c.MinX <= x && x <= c.MinX + c.Size && c.MinY <= y && y <= c.MinY + c.Size)
                .OrderBy(c => c.Res).FirstOrDefault();

        /// <summary>the bare height a chunk of spacing `res` draws at (x, y): the DEM and, on bump chunks, the trench</summary>
        double Bare(double x, double y, double res)
        {
            var p = terrain.Pack;
            double t = res <= DemGround.MOGUL_MAX_RES && terrain.Moguls.Any ? terrain.Moguls.Local.trenchAt(x, y) : 0;
            return ChunkMesh.Height(ChunkMesh.SetsFor(p, res), p.Meta.ZMin, x, y) + t;
        }

        /// <summary>the first set holding (x, y) has its tile in (so the build did not read a coarser stand-in)</summary>
        static bool Loaded(HeightSet[] sets, double x, double y)
        {
            foreach (var s in sets) if (s.Contains(x, y)) return !double.IsNaN(s.Sample(x, y));
            return true;
        }

        /// <summary>exposure.ts at a vertex from the pack's heights: (scour before the forest, talus, steep)</summary>
        (double scour, double talus, double steep) Want(double x, double y, double res)
        {
            var p = terrain.Pack;
            var aux = ChunkMesh.SetsFor(p, Math.Max(res, 4));
            double z = p.Meta.ZMin, h = Bare(x, y, res);
            double nx = -(Bare(x + res, y, res) - Bare(x - res, y, res)) / (2 * res);
            double ny = -(Bare(x, y + res, res) - Bare(x, y - res, res)) / (2 * res);
            double slope = Math.Acos(1 / Math.Sqrt(nx * nx + ny * ny + 1)), steep = Exposure.Steep(slope, res);
            double d = Math.Max(Exposure.RIDGE_D, res);
            double around = res < Exposure.RIDGE_D
                ? 0.25 * (ChunkMesh.Height(aux, z, x + d, y) + ChunkMesh.Height(aux, z, x - d, y)
                    + ChunkMesh.Height(aux, z, x, y + d) + ChunkMesh.Height(aux, z, x, y - d))
                : 0.25 * (Bare(x + d, y, res) + Bare(x - d, y, res) + Bare(x, y + d, res) + Bare(x, y - d, res));
            if (res < Exposure.RIDGE_D)
                foreach (var (px, py) in new[] { (x + d, y), (x - d, y), (x, y + d), (x, y - d) })
                    Assert.IsTrue(Loaded(aux, px, py), $"the chunk asked for the ridge test's heights at {px}, {py}");
            double talus = 0;
            if (res <= Exposure.TalusMaxRes && slope > Exposure.TalusMinSlope)
            {
                double gl = Math.Sqrt(nx * nx + ny * ny), ux = x - nx / gl * 15, uy = y - ny / gl * 15;
                Assert.IsTrue(Loaded(aux, ux, uy), $"the chunk asked for the talus test's height at {ux}, {uy}");
                talus = Exposure.Talus(ChunkMesh.Height(aux, z, ux, uy) - h, steep);
            }
            return (Exposure.Scour(h, h - around, d), talus, steep);
        }

        /// <summary>
        /// Every grid vertex of `c` against <see cref="Want"/>, and its mogul input against the field with the exposure's rock;
        /// returns how many vertices have scour, talus, and a mogul input the mask's rock alone would get wrong
        /// </summary>
        (int scour, int talus, int mogRock) Check(TerrainChunk c)
        {
            var p = terrain.Pack;
            var o = Rebuild(c);
            int scoured = 0, talus = 0, mogRock = 0;
            var cover = new double[4];
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    var v = o.Verts[ChunkMesh.Vi(i, j)];
                    var w = Want(x, y, c.Res);
                    Assert.AreEqual(ChunkMesh.Unorm8(w.scour), v.Exposure.R, 1, $"scour at {x}, {y} ({c.Res} m)");
                    Assert.AreEqual(ChunkMesh.Unorm8(w.talus), v.Exposure.G, 1, $"talus at {x}, {y} ({c.Res} m)");
                    if (v.Exposure.R > 0) scoured++;
                    if (v.Exposure.G > 0) talus++;
                    if (c.Res > Exposure.TalusMaxRes) Assert.AreEqual(0, v.Exposure.G, "no talus on chunks coarser than 8 m");

                    bool masked = c.Res <= 8 && p.Mask != null;
                    double fo = masked ? v.Mask.A / 255.0 : p.Cover.Sample(x, y, cover) * cover[0];
                    double rock = Exposure.Rock(v.Mask.R / 255.0, w.steep, w.scour, fo);
                    var mog = terrain.Moguls.Vertex(x, y, c.Res, rock, out _);
                    Assert.AreEqual(Parts(mog), Parts(v.Mogul), $"the mogul input takes the exposure's rock at {x}, {y} ({c.Res} m)");
                    if (!Near(mog, terrain.Moguls.Vertex(x, y, c.Res, v.Mask.R / 255.0, out _))) mogRock++;
                }
            for (int k = 0; k < ChunkMesh.Ring; k++)
                Assert.AreEqual(o.Verts[k].Exposure, o.Verts[ChunkMesh.Ring + k].Exposure, "a skirt vertex carries its edge's terms");
            ChunkMesh.Return(o.Verts);
            TestContext.WriteLine($"{c.Res} m chunk at {c.MinX}, {c.MinY}: {scoured} scoured, {talus} talus, "
                + $"{mogRock} mogul inputs off the exposure's rock");
            return (scoured, talus, mogRock);
        }

        [Test]
        public void ChinaBowlRimCarriesItsRidgesAndTalus()
        {
            Open("vail");
            Settle(RimX, RimY);
            int scoured = 0, talus = 0, mogRock = 0;
            // the drawn chunks of each spacing nearest the rim
            foreach (var near in terrain.Shown.GroupBy(k => k.Res)
                .SelectMany(g => g.OrderBy(k => Dist(k, RimX, RimY)).Take(ChunksPerSpacing)))
            {
                var n = Check(near);
                scoured += n.scour; talus += n.talus; mogRock += n.mogRock;
            }
            Assert.Greater(scoured, 0, "the rim's ridges are scoured");
            Assert.Greater(talus, 0, "and talus lies under its faces");
            Assert.Greater(mogRock, 0, "and the moguls take the exposure's rock, not the mask's alone");
        }

        [Test]
        public void TheDrawnRockIsTheRiddenRock()
        {
            Open("vail");
            Settle(RimX, RimY);
            var p = terrain.Pack;
            var c = Under(RimX, RimY, r => r == Exposure.finestChunkRes(terrain.Moguls.Ground, RimX, RimY));
            Assert.NotNull(c, "the finest chunk under the rim is drawn");
            var o = Rebuild(c);
            var sampler = new ExposureSampler(terrain.Moguls.Ground);
            var ex = new double[2];
            int compared = 0, rocky = 0;
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    var v = o.Verts[ChunkMesh.Vi(i, j)];
                    if (Want(x, y, c.Res).steep > 0.01) continue; // the shader takes steep per pixel
                    sampler.at(x, y, ex);
                    // the shader's union at the vertex: Terrain.shader's classes block
                    double rock = Math.Max(v.Mask.R / 255.0, 0.8 * v.Exposure.R / 255.0 * (1 - v.Mask.A / 255.0));
                    double scree = Math.Max(v.Mask.G / 255.0, 0.9 * v.Exposure.G / 255.0) * (1 - rock);
                    Assert.AreEqual(ex[0], rock, 3 / 255.0, $"rock at {x}, {y}");
                    Assert.AreEqual(ex[1], scree, 3 / 255.0, $"scree at {x}, {y}");
                    compared++;
                    if (v.Exposure.R > 0 || v.Exposure.G > 0) rocky++;
                }
            ChunkMesh.Return(o.Verts);
            TestContext.WriteLine($"{c.Res} m chunk: {compared} vertices compared, {rocky} with scour or talus");
            Assert.Greater(rocky, 0, "some of them scoured or on talus");
        }

        [Test]
        public void UnderAWintersSnowTheDrawnRockIsStillTheRiddenRock()
        {
            Open("vail");
            Settle(RimX, RimY);
            var g = terrain.Moguls.Ground;
            var c = Under(RimX, RimY, r => r == Exposure.finestChunkRes(g, RimX, RimY));
            Assert.NotNull(c, "the finest chunk under the rim is drawn");
            var o = Rebuild(c);
            g.Snow = Snowpack.snowpackState(2, SnowDay.mid, 0);
            var sampler = new ExposureSampler(g);
            var ex = new double[2];
            int hidden = 0;
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    var v = o.Verts[ChunkMesh.Vi(i, j)];
                    if (Want(x, y, c.Res).steep > 0.01) continue; // the shader takes steep per pixel
                    sampler.at(x, y, ex);
                    // Terrain.shader's classes block, from what the vertex carries
                    double nx = v.Normal.X / v.Normal.Y, ny = v.Normal.Z / v.Normal.Y, slope = Math.Acos(v.Normal.Y);
                    var snow = new RockSnow(RockSnow.Depth(g.Snow, Bare(x, y, c.Res), nx, ny), v.Track.W / 127.0);
                    double bare = v.Mask.R / 255.0, scour = v.Exposure.R / 255.0 * (1 - v.Mask.A / 255.0);
                    double rock = Math.Max(snow.Mask(bare, slope, c.Res), snow.Crest * scour);
                    double scree = snow.Talus(Math.Max(v.Mask.G / 255.0, 0.9 * v.Exposure.G / 255.0)) * (1 - rock);
                    Assert.AreEqual(ex[0], rock, 4 / 255.0, $"rock at {x}, {y}");
                    Assert.AreEqual(ex[1], scree, 4 / 255.0, $"scree at {x}, {y}");
                    if (rock < Math.Max(bare, Exposure.ScourWeight * scour) - 0.1) hidden++;
                }
            ChunkMesh.Return(o.Verts);
            Assert.Greater(hidden, 0, "the snow hides some of it");
        }

        [Test]
        public void EveryChunkSaysWhatIsACliff()
        {
            const double cliffX = -652, cliffY = 1650; // Prima Cornice
            Open("vail");
            Settle(cliffX, cliffY);
            foreach (var spacing in terrain.Shown.GroupBy(k => k.Res))
            {
                var c = spacing.OrderBy(k => Dist(k, cliffX, cliffY)).First();
                var o = Rebuild(c);
                double d = Math.Max(Exposure.RIDGE_D, c.Res);
                var aux = ChunkMesh.SetsFor(terrain.Pack, Math.Max(c.Res, 4));
                double At(double x, double y) =>
                    c.Res < Exposure.RIDGE_D ? ChunkMesh.Height(aux, terrain.Pack.Meta.ZMin, x, y) : Bare(x, y, c.Res);
                int cliffs = 0;
                for (int j = 0; j <= ChunkMesh.N; j++)
                    for (int i = 0; i <= ChunkMesh.N; i++)
                    {
                        double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                        double want = RockSnow.Cliff(Exposure.Across(At(x + d, y), At(x - d, y), At(x, y + d), At(x, y - d), d), d);
                        double got = o.Verts[ChunkMesh.Vi(i, j)].Track.W / 127.0;
                        Assert.AreEqual(want, got, 1 / 127.0, $"at {x}, {y} ({c.Res} m)");
                        if (got > 0.5) cliffs++;
                    }
                ChunkMesh.Return(o.Verts);
                TestContext.WriteLine($"{c.Res} m chunk: {cliffs} cliff vertices");
                if (c.Res <= 2 && c.MinX <= cliffX && cliffX <= c.MinX + c.Size) Assert.Greater(cliffs, 0, "Prima Cornice is one");
            }
        }

        [Test]
        public void TheWellsDoNotMoveTheRock()
        {
            Open("vail");
            Settle(RimX, RimY);
            var c = Under(RimX, RimY, r => r <= Exposure.TalusMaxRes);
            // a stand-in field of deep wells over the chunk: every other texel 1 m down
            var wells = new TreeWells(null, null) { x0 = c.MinX - 8, y0 = c.MinY - 8, count = 1 };
            for (int k = 0; k < wells.data.Length; k += 2) wells.data[k] = 255;
            var with = Rebuild(c, wells);
            var without = Rebuild(c);
            int moved = 0, rocky = 0;
            for (int k = 0; k < ChunkMesh.VertexCount; k++)
            {
                Assert.AreEqual(without.Verts[k].Exposure, with.Verts[k].Exposure, "the exposure reads the heights without the wells");
                if (!Near(with.Verts[k].Pos, without.Verts[k].Pos)) moved++;
                if (with.Verts[k].Exposure.G > 0 || with.Verts[k].Exposure.R > 0) rocky++;
            }
            Assert.Greater(moved, 0, "the wells are in the drawn heights");
            Assert.Greater(rocky, 0, "on ground with ridge or talus terms");
            ChunkMesh.Return(with.Verts); ChunkMesh.Return(without.Verts);
        }

        [Test]
        public void ChunksAskForTheHeightsTheTestsRead()
        {
            foreach (double res in new double[] { 1, 2, 4, 8 })
                Assert.AreEqual(Exposure.TalusReach, TerrainExposure.Reach(res), $"a {res} m chunk reads 15 m up the fall line");
            foreach (double res in new double[] { 16, 32, 128 })
                Assert.AreEqual(0, TerrainExposure.Reach(res), $"a {res} m chunk's ridge test reads its own border");
        }

        [Test]
        public void BelowTheScourLineNothingIsScoured()
        {
            Open("synth");
            var p = terrain.Pack;
            Settle(p.Meta.StartX, p.Meta.StartY);
            foreach (var c in terrain.Shown.GroupBy(k => k.Res).Select(g => g.First()))
            {
                var o = Rebuild(c);
                for (int j = 0; j <= ChunkMesh.N; j++)
                    for (int i = 0; i <= ChunkMesh.N; i++)
                    {
                        var v = o.Verts[ChunkMesh.Vi(i, j)];
                        if (v.Pos.Y < 3249) Assert.AreEqual(0, v.Exposure.R, "no scour below 3,250 m");
                    }
                ChunkMesh.Return(o.Verts);
            }
        }
    }
}
