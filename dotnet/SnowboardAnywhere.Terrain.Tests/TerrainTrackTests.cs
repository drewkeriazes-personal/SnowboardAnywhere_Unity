using System;
using System.Collections.Concurrent;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The old tracks: the chunk vertices carry where riders go (<see cref="TerrainTracks"/>, from Vail's traffic layer, or
    /// on synth, which has none, from the run axis and the fall lines). The shader's groove field is Unity's
    /// TrackShaderTests (GPU). Ignored without packs/vail or packs/synth.
    /// </summary>
    public sealed class TerrainTrackTests
    {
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

        /// <summary>settled round (x, y), as the ride would stream it</summary>
        void Settle(double x, double y) => Terrains.Settle(terrain, x, y, 1.7);

        static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

        /// <summary>a drawn chunk's vertices built again through the production build, with the drawn chunk's inputs</summary>
        ChunkMesh.Output Rebuild(TerrainChunk c)
        {
            var p = terrain.Pack;
            var o = new ChunkMesh.Output();
            ChunkMesh.Build(o, ChunkMesh.SetsFor(p, c.Res), c.Res <= 8 ? p.Mask : null, p.Meta.ZMin, c.MinX, c.MinY, c.Res, c.Level,
                terrain.Moguls, null, terrain.Tracks);
            return o;
        }

        TerrainChunk Nearest(Func<TerrainChunk, bool> which) =>
            terrain.Shown.Where(which).OrderBy(c => c.Res).First();

        [Test]
        public void VailChunksCarryTheTrafficLayer()
        {
            Open("vail");
            Settle(terrain.Pack.Meta.StartX, terrain.Pack.Meta.StartY);
            var p = terrain.Pack;
            Assert.NotNull(p.Traffic, "this vail pack has a traffic layer");
            var c = Nearest(k => k.Res <= TerrainTracks.MaxRes);
            var o = Rebuild(c);
            var s = new double[4];
            int moving = 0;
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    Assert.IsTrue(p.Traffic.Has(x, y), $"the chunk asked for its traffic tile at {x}, {y}");
                    p.Traffic.SampleBilinear(x, y, s);
                    var want = new Float3((float)(s[0] * 2 - 1), (float)(s[1] * 2 - 1), (float)s[2]);
                    var got = o.Verts[ChunkMesh.Vi(i, j)].Track.ToFloat3();
                    Assert.AreEqual(want.X, got.X, 0.5f / 127, "east"); Assert.AreEqual(want.Y, got.Y, 0.5f / 127, "north");
                    Assert.AreEqual(want.Z, got.Z, 0.5f / 127, "density");
                    if (want.Z > 0.05) moving++;
                }
            Assert.Greater(moving, 0, "riders go somewhere round Vail's start");
            for (int k = 0; k < ChunkMesh.Ring; k++)
                Assert.AreEqual(o.Verts[k].Track, o.Verts[ChunkMesh.Ring + k].Track, "a skirt vertex carries its edge's tracks");

            var far = Nearest(k => k.Res > TerrainTracks.MaxRes);
            var fo = Rebuild(far);
            Assert.IsTrue(fo.Verts.All(v => (v.Track.X, v.Track.Y, v.Track.Z) == (0, 0, 0)), $"no tracks on a {far.Res} m chunk");
            ChunkMesh.Return(o.Verts); ChunkMesh.Return(fo.Verts);
        }

        [Test]
        public void WithoutTrafficTheTracksFollowTheRunsAndTheFallLine()
        {
            Open("synth");
            var p = terrain.Pack;
            Assert.IsNull(p.Traffic, "synth has no traffic layer");
            Assert.NotNull(p.DirSet, "synth has the groomers' run axes");
            var run = GroomedRun();
            Settle(run.x, run.y);
            var c = Nearest(k => k.Res <= TerrainTracks.MaxRes && k.MinX <= run.x && run.x <= k.MinX + k.Size
                && k.MinY <= run.y && run.y <= k.MinY + k.Size);
            var o = Rebuild(c);
            var t = terrain.Tracks;
            var d = new double[4];
            int axes = 0, off = 0;
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    var v = o.Verts[ChunkMesh.Vi(i, j)];
                    var got = v.Track.ToFloat3();
                    Assert.AreEqual(Snorm8x4.From(t.Vertex(x, y, v.Mask.B / 255.0, v.Mogul), v.Track.W / 127f), v.Track, "the build's tracks");
                    var line = FallLine(x, y);
                    bool groomed = v.Mask.B / 255.0 > 0.02;
                    int b = (int)Math.Round(p.DirSet.Sample(x, y, d)[0] * 255);
                    if (groomed && b > 0)
                    {
                        axes++;
                        Assert.AreEqual(0.9, Length(got.X, got.Y), 0.02, "a run's axis is coherent");
                        Assert.GreaterOrEqual(got.X * line.x + got.Y * line.y, -1e-6, "and points downhill");
                        Assert.AreEqual(0.55, got.Z, 0.01, "groomed density");
                    }
                    else if (!groomed && v.Mogul.X <= 0.01)
                    {
                        off++;
                        var want = TerrainTracks.Fallback(line.x, line.y, false, false);
                        Assert.AreEqual(want.X, got.X, 0.01, "the 6 m fall line, east"); Assert.AreEqual(want.Y, got.Y, 0.01, "north");
                        Assert.AreEqual(0.45, got.Z, 0.01, "off-piste density");
                    }
                }
            Assert.Greater(axes, 0, "the chunk on a groomer has run axes");
            Assert.Greater(off, 0, "and open snow off it");
            TestContext.WriteLine($"synth {c.Res} m chunk: {axes} run-axis vertices, {off} on the fall line");

            // a mogul field: off the groomers its own fall line, on them (no axis) the 6 m line all the same
            double sx = p.Meta.StartX, sy = p.Meta.StartY;
            var mog = new Float4(0.5f, 2, 0.3f, -0.4f);
            var onField = t.Vertex(sx, sy, 0, mog);
            Assert.AreEqual(0.3 / 0.5, onField.X / Length(onField.X, onField.Y), 1e-5, "the field's downhill");
            Assert.AreEqual(0.45 * 1, Length(onField.X, onField.Y), 1e-5, "a 0.5 slope is past FallFull");
            var noAxis = FindNoAxis(c);
            var plain = t.Vertex(noAxis.x, noAxis.y, 0, default);
            var groomedField = t.Vertex(noAxis.x, noAxis.y, 0.5, mog);
            Assert.AreEqual(plain.X, groomedField.X, 1e-6, "groomed with no axis: the 6 m line, not the field");
            Assert.AreEqual(plain.Y, groomedField.Y, 1e-6);
            Assert.AreEqual(0.55, groomedField.Z, 1e-6, "groomed density");
            ChunkMesh.Return(o.Verts);
        }

        /// <summary>a groomed point with a run axis with open snow 12 m off (synth is 4 x 4 tiles: load it all)</summary>
        (float x, float y) GroomedRun()
        {
            var p = terrain.Pack;
            p.DirSet.LoadAll(); p.Mask.LoadAll();
            var d = new double[4]; var m = new double[4];
            for (double y = p.Mask.Meta.MinY + 64; y < p.Mask.Meta.MinY + p.Mask.Meta.TilesY * p.Mask.Size - 64; y += 16)
                for (double x = p.Mask.Meta.MinX + 64; x < p.Mask.Meta.MinX + p.Mask.Meta.TilesX * p.Mask.Size - 64; x += 16)
                {
                    if (p.DirSet.Sample(x, y, d)[0] == 0 || p.Mask.Sample(x, y, m)[2] < 0.5) continue;
                    bool open = p.Mask.Sample(x + 12, y, m)[2] == 0 || p.Mask.Sample(x - 12, y, m)[2] == 0;
                    if (open) return ((float)x, (float)y);
                }
            Assert.Ignore("no groomer with a run axis beside open snow in this synth pack");
            return default;
        }

        /// <summary>a point of the chunk the dir set gives no axis</summary>
        (float x, float y) FindNoAxis(TerrainChunk c)
        {
            var d = new double[4];
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    if (Math.Round(terrain.Pack.DirSet.Sample(x, y, d)[0] * 255) == 0) return ((float)x, (float)y);
                }
            Assert.Ignore("every vertex of the chunk has a run axis");
            return default;
        }

        (float x, float y) FallLine(double x, double y)
        {
            var sets = ChunkMesh.SetsFor(terrain.Pack, 4);
            double z = terrain.Pack.Meta.ZMin;
            double H(double a, double b) => ChunkMesh.Height(sets, z, a, b);
            return ((float)(-(H(x + 6, y) - H(x - 6, y)) / 12), (float)(-(H(x, y + 6) - H(x, y - 6)) / 12));
        }
    }
}
