using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The old tracks: the chunk vertices carry where riders go (<see cref="TerrainTracks"/>, from Vail's traffic layer, or
    /// on synth, which has none, from the run axis and the fall lines), and the shader's groove field
    /// (Shaders/TerrainTracks.hlsl) on the GPU. The pack tests are skipped without packs/vail or packs/synth.
    /// </summary>
    public sealed class TerrainTrackTests
    {
        TerrainLod terrain;

        [TearDown]
        public void Close() { if (terrain != null) Object.DestroyImmediate(terrain.gameObject); }

        /// <summary>a terrain on `slug`, made</summary>
        void Open(string slug)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), slug);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack at {dir}");
            terrain = new GameObject("terrain test").AddComponent<TerrainLod>();
            terrain.slug = slug;
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            terrain.Init();
        }

        /// <summary>settled round (x, y), as the ride would stream it</summary>
        void Settle(double x, double y)
        {
            var focus = WorldFrame.ToUnity(x, y, terrain.Tiles.GroundNow(x, y) + 1.7);
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);
        }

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
                    var want = new Vector3((float)(s[0] * 2 - 1), (float)(s[1] * 2 - 1), (float)s[2]);
                    var got = o.Verts[ChunkMesh.Vi(i, j)].Track.ToVector3();
                    Assert.AreEqual(want.x, got.x, 0.5f / 127, "east"); Assert.AreEqual(want.y, got.y, 0.5f / 127, "north");
                    Assert.AreEqual(want.z, got.z, 0.5f / 127, "density");
                    if (want.z > 0.05) moving++;
                }
            Assert.Greater(moving, 0, "riders go somewhere round Vail's start");
            for (int k = 0; k < ChunkMesh.Ring; k++)
                Assert.AreEqual(o.Verts[k].Track, o.Verts[ChunkMesh.Ring + k].Track, "a skirt vertex carries its edge's tracks");

            var far = Nearest(k => k.Res > TerrainTracks.MaxRes);
            var fo = Rebuild(far);
            Assert.IsTrue(fo.Verts.All(v => v.Track.Equals(default(Snorm8x4))), $"no tracks on a {far.Res} m chunk");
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
                    var got = v.Track.ToVector3();
                    Assert.AreEqual(Snorm8x4.From(t.Vertex(x, y, v.Mask.b / 255.0, v.Mogul)), v.Track, "the build's tracks");
                    var line = FallLine(x, y);
                    bool groomed = v.Mask.b / 255.0 > 0.02;
                    int b = (int)Math.Round(p.DirSet.Sample(x, y, d)[0] * 255);
                    if (groomed && b > 0)
                    {
                        axes++;
                        Assert.AreEqual(0.9, new Vector2(got.x, got.y).magnitude, 0.02, "a run's axis is coherent");
                        Assert.GreaterOrEqual(got.x * line.x + got.y * line.y, -1e-6, "and points downhill");
                        Assert.AreEqual(0.55, got.z, 0.01, "groomed density");
                    }
                    else if (!groomed && v.Mogul.x <= 0.01)
                    {
                        off++;
                        var want = TerrainTracks.Fallback(line.x, line.y, false, false);
                        Assert.AreEqual(want.x, got.x, 0.01, "the 6 m fall line, east"); Assert.AreEqual(want.y, got.y, 0.01, "north");
                        Assert.AreEqual(0.45, got.z, 0.01, "off-piste density");
                    }
                }
            Assert.Greater(axes, 0, "the chunk on a groomer has run axes");
            Assert.Greater(off, 0, "and open snow off it");
            TestContext.WriteLine($"synth {c.Res} m chunk: {axes} run-axis vertices, {off} on the fall line");

            // a mogul field: off the groomers its own fall line, on them (no axis) the 6 m line all the same
            double sx = p.Meta.StartX, sy = p.Meta.StartY;
            var mog = new Vector4(0.5f, 2, 0.3f, -0.4f);
            var onField = t.Vertex(sx, sy, 0, mog);
            Assert.AreEqual(0.3 / 0.5, onField.x / new Vector2(onField.x, onField.y).magnitude, 1e-5, "the field's downhill");
            Assert.AreEqual(0.45 * 1, new Vector2(onField.x, onField.y).magnitude, 1e-5, "a 0.5 slope is past FallFull");
            var noAxis = FindNoAxis(c);
            var plain = t.Vertex(noAxis.x, noAxis.y, 0, default);
            var groomedField = t.Vertex(noAxis.x, noAxis.y, 0.5, mog);
            Assert.AreEqual(plain.x, groomedField.x, 1e-6, "groomed with no axis: the 6 m line, not the field");
            Assert.AreEqual(plain.y, groomedField.y, 1e-6);
            Assert.AreEqual(0.55, groomedField.z, 1e-6, "groomed density");
            ChunkMesh.Return(o.Verts);
        }

        /// <summary>a groomed point with a run axis with open snow 12 m off (synth is 4 x 4 tiles: load it all)</summary>
        Vector2 GroomedRun()
        {
            var p = terrain.Pack;
            p.DirSet.LoadAll(); p.Mask.LoadAll();
            var d = new double[4]; var m = new double[4];
            for (double y = p.Mask.Meta.MinY + 64; y < p.Mask.Meta.MinY + p.Mask.Meta.TilesY * p.Mask.Size - 64; y += 16)
                for (double x = p.Mask.Meta.MinX + 64; x < p.Mask.Meta.MinX + p.Mask.Meta.TilesX * p.Mask.Size - 64; x += 16)
                {
                    if (p.DirSet.Sample(x, y, d)[0] == 0 || p.Mask.Sample(x, y, m)[2] < 0.5) continue;
                    bool open = p.Mask.Sample(x + 12, y, m)[2] == 0 || p.Mask.Sample(x - 12, y, m)[2] == 0;
                    if (open) return new Vector2((float)x, (float)y);
                }
            Assert.Ignore("no groomer with a run axis beside open snow in this synth pack");
            return default;
        }

        /// <summary>a point of the chunk the dir set gives no axis</summary>
        Vector2 FindNoAxis(TerrainChunk c)
        {
            var d = new double[4];
            for (int j = 0; j <= ChunkMesh.N; j++)
                for (int i = 0; i <= ChunkMesh.N; i++)
                {
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    if (Math.Round(terrain.Pack.DirSet.Sample(x, y, d)[0] * 255) == 0) return new Vector2((float)x, (float)y);
                }
            Assert.Ignore("every vertex of the chunk has a run axis");
            return default;
        }

        Vector2 FallLine(double x, double y)
        {
            var sets = ChunkMesh.SetsFor(terrain.Pack, 4);
            double z = terrain.Pack.Meta.ZMin;
            double H(double a, double b) => ChunkMesh.Height(sets, z, a, b);
            return new Vector2((float)(-(H(x + 6, y) - H(x - 6, y)) / 12), (float)(-(H(x, y + 6) - H(x, y - 6)) / 12));
        }

        [Test]
        public void FallbackCoherence()
        {
            var axis = TerrainTracks.Fallback(0.02, 0, true, true);
            Assert.AreEqual(0.9f, axis.x, 1e-6f, "a run's axis: 0.9 whatever its slope");
            Assert.AreEqual(0.55f, axis.z, 1e-6f);
            var flat = TerrainTracks.Fallback(0, 0, false, false);
            Assert.AreEqual(Vector3.zero, new Vector3(flat.x, flat.y, 0), "flat: no direction");
            Assert.AreEqual(0.45f, flat.z, 1e-6f, "but the density stays");
            var mid = TerrainTracks.Fallback(0, -0.09, false, false); // half way from 0.03 to 0.15: smoothstep 0.5
            Assert.AreEqual(-0.45 * 0.5, mid.y, 1e-6, "the fall line's coherence grows with its slope");
            Assert.AreEqual(0, TerrainTracks.Fallback(0.03, 0, false, false).x, 1e-7, "none at 3 %");
        }

        [Test]
        public void ShaderGrooves()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var cs = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/TracksCheck.compute");
            var rnd = new System.Random(380);
            const int pts = 2048, n = pts * 5;
            const float e = 0.002f;
            var in0 = new Vector4[n]; var in1 = new Vector4[n];
            for (int q = 0; q < pts; q++)
            {
                float px = (float)(rnd.NextDouble() * 100 - 50), pz = (float)(rnd.NextDouble() * 100 - 50);
                var tv = q % 2 == 0 ? new Vector2(1, 0) : new Vector2((float)(rnd.NextDouble() - 0.5), (float)(rnd.NextDouble() - 0.5));
                float dens = q % 4 < 2 ? 0.55f : 0.2f;
                var offs = new[] { Vector2.zero, new Vector2(e, 0), new Vector2(-e, 0), new Vector2(0, e), new Vector2(0, -e) };
                for (int k = 0; k < 5; k++)
                {
                    in0[q * 5 + k] = new Vector4(px + offs[k].x, pz + offs[k].y, tv.x, tv.y);
                    in1[q * 5 + k] = new Vector4(dens, 1, -0.1f - q * 0.01f, Mathf.PI);
                }
            }
            var got = Run(cs, in0, in1);
            int strong = 0, agree = 0, deepA = 0, deepB = 0, alongN = 0;
            double across = 0, along = 0;
            for (int q = 0; q < pts; q++)
            {
                var g = got[q * 5];
                Assert.That(g.x, Is.InRange(-1f, 0f), "height");
                float want = in1[q * 5].z - Mathf.PI * Mathf.Floor(in1[q * 5].z / Mathf.PI);
                Assert.AreEqual(want, g.w, 1e-4f, "trkMod takes the divisor's sign, as GLSL mod");
                var num = new Vector2((got[q * 5 + 1].x - got[q * 5 + 2].x) / (2 * e), (got[q * 5 + 3].x - got[q * 5 + 4].x) / (2 * e));
                var an = new Vector2(g.y, g.z);
                if (num.magnitude > 2)
                {
                    strong++;
                    if (Vector2.Dot(num.normalized, an.normalized) > 0.8f) agree++;
                }
                if (g.x < -0.5f) { if (in1[q * 5].x > 0.5f) deepA++; else deepB++; }
                if (q % 2 == 0) { across += Math.Abs(g.z); along += Math.Abs(g.y); alongN++; }
            }
            TestContext.WriteLine($"{pts} points: {agree} of {strong} steep gradients agree with the height's; "
                + $"deep grooves {deepA} at 0.55, {deepB} at 0.2; along-x |d/dz| {across / alongN:F2} vs |d/dx| {along / alongN:F2}");
            Assert.Greater(strong, pts / 20, "some points sit on a groove's wall");
            Assert.Greater(agree, strong * 0.9, "the analytic gradient is the height's slope");
            Assert.Greater(deepA, deepB, "more density, more grooves");
            Assert.Greater(across, 2 * along, "a coherent field's grooves run along its travel direction");

            // no density, no field where the shader calls it
            for (int k = 0; k < n; k++) in1[k].x = 0.0f;
            var none = Run(cs, in0, in1);
            Assert.Less(none.Count(v => v.x < -0.5f), pts / 50, "almost nothing at zero density (the shader skips it)");
        }

        static Vector4[] Run(ComputeShader cs, Vector4[] in0, Vector4[] in1)
        {
            int n = in0.Length;
            var b0 = new ComputeBuffer(n, 16); var b1 = new ComputeBuffer(n, 16); var bo = new ComputeBuffer(n, 16);
            var got = new Vector4[n];
            try
            {
                b0.SetData(in0); b1.SetData(in1);
                int k = cs.FindKernel("Tracks");
                cs.SetBuffer(k, "In0", b0); cs.SetBuffer(k, "In1", b1); cs.SetBuffer(k, "Out", bo);
                cs.Dispatch(k, (n + 63) / 64, 1, 1);
                bo.GetData(got);
            }
            finally { b0.Release(); b1.Release(); bo.Release(); }
            return got;
        }
    }
}
