using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The terrain far off: the canopy lift the chunks without the mask carry (<see cref="TerrainLift"/>, on Vail as drawn
    /// and on a made-up cover) and the shader raises past the trees (Shaders/TerrainLift.hlsl), and the plants that show
    /// through a thin snowpack (Shaders/TerrainSnowpack.hlsl, held to <see cref="Snowpack"/> on the GPU). The Vail test is
    /// skipped without packs/vail, the GPU ones without compute shaders.
    /// </summary>
    public sealed class TerrainFarLookTests
    {
        const string Kernels = "Assets/Game/Terrain/Editor/Tests/FarLookCheck.compute";
        TerrainLod terrain;

        [TearDown]
        public void Close()
        {
            if (terrain != null) Object.DestroyImmediate(terrain.gameObject);
            TerrainLook.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0));
        }

        [Test]
        public void VailsFarChunksStandUpByTheirCanopy()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            terrain = new GameObject("lift test").AddComponent<TerrainLod>();
            terrain.slug = "vail";
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            terrain.Init();
            int early = 0;
            var lastBeforeCover = new System.Collections.Generic.Dictionary<TerrainChunk, bool>(); // as each chunk was last uploaded
            terrain.ChunkBuilt += c =>
            {
                if (!terrain.Look.Ready && c.Res > 8) early++;
                lastBeforeCover[c] = !terrain.Look.Ready;
            };
            var p = terrain.Pack;
            double sx = p.Meta.StartX, sy = p.Meta.StartY;
            var focus = WorldFrame.ToUnity(sx, sy, terrain.Tiles.GroundNow(sx, sy) + 1.7);
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);

            int lifted = 0, chunks = 0;
            foreach (var c in terrain.Shown)
            {
                var mesh = c.Renderer.GetComponent<MeshFilter>().sharedMesh;
                bool masked = c.Res <= 8 && p.Mask != null;
                if (!masked) Assert.IsFalse(lastBeforeCover[c], $"the {c.Res} m chunk at {c.MinX}, {c.MinY} was built again once the cover was in");
                using (var md = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var v = md[0].GetVertexData<TerrainVertex>();
                    for (int j = 0; j <= ChunkMesh.N; j++)
                        for (int i = 0; i <= ChunkMesh.N; i++)
                        {
                            double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                            var t = v[ChunkMesh.Vi(i, j)];
                            float want = masked ? 0 : (float)TerrainLift.At(p.Cover, x, y);
                            Assert.AreEqual(want, t.Lift, 1e-3f, $"the drawn lift at {x}, {y} ({c.Res} m chunk)");
                            if (want > 0.5f) lifted++;
                            bool inside = i > 0 && j > 0 && i < ChunkMesh.N && j < ChunkMesh.N; // the ring is stitched
                            if (inside) Assert.LessOrEqual(t.Pos.Y + t.Lift, mesh.bounds.max.y + 1e-3f, "the bounds hold the lifted canopy");
                        }
                    for (int k = 0; k < ChunkMesh.Ring; k++)
                        Assert.AreEqual(v[k].Lift, v[ChunkMesh.Ring + k].Lift, "a skirt vertex carries its edge's lift");
                }
                chunks++;
            }
            TestContext.WriteLine($"{chunks} chunks drawn, {lifted} vertices lifted over 0.5 m; {early} far chunks drawn before the cover was in");
            Assert.Greater(lifted, 0, "Vail's forest far off is lifted");
        }

        /// <summary>a 2 km square cover level of one forest share and canopy byte, 4 m cells, at the pack origin</summary>
        static CoverSet OneLevel(byte forest, byte canopy)
        {
            var lm = new CoverLevelMeta { Name = "test", Res = 4, MinX = 0, MinY = 0, W = 512, H = 512 };
            var set = new CoverSet("", new CoverMeta { HeightMax = 40, Blend = 500, Levels = new[] { lm } });
            var px = new byte[512 * 512 * 4];
            for (int k = 0; k < px.Length; k += 4) { px[k] = forest; px[k + 1] = canopy; px[k + 3] = 255; }
            set.Levels[0].SetPixels(px, null);
            return set;
        }

        [Test]
        public void TheLiftIsTheCoversCanopy()
        {
            Assert.AreEqual(0, TerrainLift.At(null, 0, 0), "no cover, no lift");
            var tall = OneLevel(255, 255);
            Assert.AreEqual(1 * 40 * 0.7, TerrainLift.At(tall, 1024, 1024), 1e-9, "closed forest of the tallest canopy");
            Assert.AreEqual(0, TerrainLift.At(tall, -100, 1024), "none where no level has data");
            // 250 m inside the edge the level is half the point (smoothstep), and the height blends from the 16 m default
            Assert.AreEqual(0.5 * (16 + (40 - 16) * 0.5) * 0.7, TerrainLift.At(tall, 250, 1024), 1e-9, "the level's edge blend");
            // 10 / 255 of 40 m is 1.6 m: blur, not a stand, so the 16 m default
            Assert.AreEqual(16 * 0.7, TerrainLift.At(OneLevel(255, 10), 1024, 1024), 1e-9, "a canopy under 2 m takes the default");
            Assert.AreEqual(0, TerrainLift.At(OneLevel(0, 255), 1024, 1024), "open ground stays down");
        }

        [Test]
        public void SetSnowpackPacksTheState()
        {
            var st = Snowpack.snowpackState(4, SnowDay.spring, 0.5);
            TerrainLook.SetSnowpack(st);
            Assert.AreEqual(new Vector4((float)st.@base, (float)st.fresh, (float)st.sun, -1), Shader.GetGlobalVector("_TerrainSnowpack"));
            TerrainLook.SetSnowpack(Snowpack.snowpackState(4, SnowDay.spring, 0.5, -0.2));
            Assert.AreEqual(0f, Shader.GetGlobalVector("_TerrainSnowpack").w, "an override below 0 is no snow");
        }

        static ComputeShader Load()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            return UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(Kernels);
        }

        static Vector4[] Run(ComputeShader cs, string kernel, Vector4[] in0, Vector4[] in1)
        {
            int n = in0.Length;
            var b0 = new ComputeBuffer(n, 16); var b1 = new ComputeBuffer(n, 16); var bo = new ComputeBuffer(n, 16);
            var got = new Vector4[n];
            try
            {
                b0.SetData(in0); b1.SetData(in1);
                int k = cs.FindKernel(kernel);
                cs.SetBuffer(k, "In0", b0); cs.SetBuffer(k, "In1", b1); cs.SetBuffer(k, "Out", bo);
                cs.Dispatch(k, (n + 63) / 64, 1, 1);
                bo.GetData(got);
            }
            finally { b0.Release(); b1.Release(); bo.Release(); }
            return got;
        }

        /// <summary>the packed snowpack TerrainLook sets, handed to the kernels (compute shaders do not read the globals)</summary>
        static void Use(ComputeShader cs, SnowpackState st)
        {
            TerrainLook.SetSnowpack(st);
            cs.SetVector("_TerrainSnowpack", Shader.GetGlobalVector("_TerrainSnowpack"));
        }

        [Test]
        public void TheShadersSnowpackIsTheSims()
        {
            var cs = Load();
            var normals = new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 0.5f), new Vector3(0, 1, -0.5f), new Vector3(0.5f, 1, 0),
                new Vector3(0, 1, 0.15f), new Vector3(-0.3f, 1, 0.2f) };
            var heights = new[] { 2000.0, 2450, 2800, 3200, 3600, 4000 };
            var in0 = new Vector4[normals.Length * heights.Length];
            var in1 = new Vector4[in0.Length];
            for (int a = 0; a < normals.Length; a++)
                for (int h = 0; h < heights.Length; h++)
                {
                    in0[a * heights.Length + h] = new Vector4(0, (float)heights[h], 0, 0);
                    in1[a * heights.Length + h] = normals[a].normalized;
                }
            var states = new[]
            {
                Snowpack.snowpackState(2, SnowDay.mid, 0), Snowpack.snowpackState(4, SnowDay.spring, 0),
                Snowpack.snowpackState(1, SnowDay.fresh, 0.5), Snowpack.snowpackState(2, SnowDay.mid, 0, 0.3),
            };
            var aspect = new double[2];
            foreach (var st in states)
            {
                Use(cs, st);
                var got = Run(cs, "Snowpack", in0, in1);
                for (int q = 0; q < in0.Length; q++)
                {
                    var n = (Vector3)in1[q];
                    Snowpack.aspectOf(n.x, -n.z, aspect); // the TS frame's z is south; the sim's y is north
                    double want = Snowpack.snowpackDepth(st, in0[q].y, aspect[0], aspect[1]);
                    Assert.AreEqual(want, got[q].x, 1e-4, $"depth at {in0[q].y} m, normal {n} (month base {st.@base}, sun {st.sun})");
                }
            }
        }

        [Test]
        public void TheShaderLeavesTheRockTheSimDoes()
        {
            var cs = Load();
            var in0 = new List<Vector4>(); var in1 = new List<Vector4>(); var res = new List<double>();
            foreach (double spacing in new[] { 1.0, 8, 128 })
                foreach (double deg in new[] { 15.0, 34, 37, 40, 43, 47, 51, 54, 60 })
                    foreach (double cliff in new[] { 0, 0.4, 1 })
                        foreach (float height in new[] { 2600f, 3350f })
                            foreach (int side in new[] { -1, 1 })
                            {
                                double slope = deg * Math.PI / 180;
                                in0.Add(new Vector4((float)slope, height, (float)cliff, (float)Exposure.SteepFrom(spacing)));
                                in1.Add(new Vector3(0, (float)Math.Cos(slope), side * (float)Math.Sin(slope)));
                                res.Add(spacing);
                            }
            int partly = 0;
            foreach (var st in new[] { Snowpack.snowpackState(2, SnowDay.mid, 0), Snowpack.snowpackState(12, SnowDay.mid, 0),
                Snowpack.snowpackState(4, SnowDay.spring, 0.5), Snowpack.snowpackState(2, SnowDay.mid, 0, 0) })
            {
                Use(cs, st);
                var got = Run(cs, "Rock", in0.ToArray(), in1.ToArray());
                for (int q = 0; q < got.Length; q++)
                {
                    double slope = in0[q].x;
                    Vector4 n = in1[q];
                    // the TS frame's z is south; the sim's y is north
                    var s = new RockSnow(RockSnow.Depth(st, in0[q].y, 0, -n.z / n.y), in0[q].z);
                    var want = new Vector4((float)s.Mask(1, slope, res[q]), (float)s.Steep(1, slope, res[q]), (float)s.Crest, (float)s.Talus(1));
                    for (int k = 0; k < 4; k++)
                        Assert.AreEqual(want[k], got[q][k], 1e-3, $"part {k} at {in0[q]}, normal {n}, month base {st.@base}");
                    if (want.x > 0.45f && want.x < 0.95f) partly++;
                }
            }
            Assert.Greater(partly, 0, "some of it half hidden");
        }

        [Test]
        public void PlantsShowFarOffThroughAThinSnowpack()
        {
            var cs = Load();
            var rnd = new System.Random(81);
            const int n = 4096;
            var in0 = new Vector4[n]; var in1 = new Vector4[n];
            for (int q = 0; q < n; q++)
                in0[q] = new Vector4((float)(rnd.NextDouble() * 4000), 2600, (float)(rnd.NextDouble() * 4000), 3000);
            for (int q = 0; q < n; q++) in1[q] = new Vector4(0, 1, 0, 0);

            Use(cs, Snowpack.snowpackState(2, SnowDay.mid, 0, 0)); // bare ground
            var got = Run(cs, "Plants", in0, in1);
            int some = 0, much = 0;
            foreach (var g in got)
            {
                Assert.That(g.x, Is.InRange(0f, 0.6f + 1e-6f), "at most 0.6 of a pixel");
                if (g.x > 0.01f) some++;
                if (g.x > 0.3f) much++;
            }
            TestContext.WriteLine($"{n} points 3 km off on bare ground: {some} with plants, {much} over 0.3");
            Assert.Greater(some, n / 4, "the plants show far off over bare ground");
            Assert.Less(some, n, "in patches");
            Assert.Greater(much, 0, "and thick in places");

            Assert.AreEqual(0, Max(Run(cs, "Plants", With(in0, w: 800), in1)), "none nearer than 900 m");
            Assert.AreEqual(0, Max(Run(cs, "Plants", in0, With(in1, w: 1))), "none on groomed snow");
            Use(cs, Snowpack.snowpackState(2, SnowDay.mid, 0, 3));
            Assert.AreEqual(0, Max(Run(cs, "Plants", in0, in1)), "none under a deep snowpack");
        }

        [Test]
        public void TheLiftFadesInPastTheTrees()
        {
            var cs = Load();
            cs.SetFloat("_TerrainTreeReach", 9000);
            var dists = new[] { 100f, 8999f, 9500f, 10000f, 10500f, 11000f, 15000f };
            var in0 = new Vector4[dists.Length * 2]; var in1 = new Vector4[in0.Length];
            for (int q = 0; q < dists.Length; q++)
            {
                in0[q] = new Vector4(dists[q], 100, 0, 20);
                in0[dists.Length + q] = new Vector4(dists[q], 100, 0, 0);
            }
            var got = Run(cs, "Lift", in0, in1);
            for (int q = 0; q < dists.Length; q++)
            {
                float d = new Vector2(dists[q], 100).magnitude, t = Mathf.Clamp01((d - 9000) / 2000), want = 100 + 20 * t * t * (3 - 2 * t);
                Assert.AreEqual(want, got[q].y, 1e-3f, $"lifted {d} m from the camera");
                Assert.AreEqual(new Vector3(dists[q], 100, 0), (Vector3)got[dists.Length + q], $"no lift, no move at {dists[q]} m");
            }
        }

        static Vector4[] With(Vector4[] a, float w)
        {
            var o = (Vector4[])a.Clone();
            for (int q = 0; q < o.Length; q++) o[q].w = w;
            return o;
        }

        static float Max(Vector4[] a)
        {
            float m = 0;
            foreach (var v in a) m = Math.Max(m, v.x);
            return m;
        }
    }
}
