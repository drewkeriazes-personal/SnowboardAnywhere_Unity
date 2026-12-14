using System;
using System.Collections.Generic;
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
    /// snow is the ground the sim rides: at every 1 m vertex the drawn height is <see cref="DemGround.groundHeight"/>, between
    /// them the triangles over those, and their bumps are <see cref="DrawnGround"/>'s (it corrects only the bumps, as TS: the
    /// DEM's and trench's own triangle error stays). -nomoguls rebuilds the bump chunks flat. Skipped without packs/vail.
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
                terrain.Finish();
                if (terrain.Tiles.Pending > 0) Thread.Sleep(1);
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
            Debug.Log($"TerrainMogulTests: {n} points within 20 m of ({X}, {Y}): bumps up to {bumps:F3} m; drawn minus the sim's ground at the vertices " +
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
            Debug.Log($"TerrainMogulTests: -nomoguls: drawn minus the DEM and trench at the vertices {flat * 1000:F3} mm");
            Assert.Less(flat, 1e-3, "no bumps drawn");
        }

        /// <summary>
        /// A rebuild batch longer than a frame's uploads (StillCapture's second view): a chunk waiting to upload is not
        /// built again. Settle waits for each batch, so a second build always shows as a second upload.
        /// </summary>
        [Test]
        public void RebuildsWaitingToUploadAreNotBuiltAgain()
        {
            terrain.maxUploads = 1;
            Settle();
            var uploads = new Dictionary<TerrainChunk, int>();
            terrain.ChunkBuilt += c => uploads[c] = uploads.TryGetValue(c, out int n) ? n + 1 : 1;
            terrain.SetMoguls(0.5, TerrainMoguls.SeasonCreep(2, 2026));
            Settle();
            Assert.Greater(uploads.Count, terrain.maxUploads, "a rebuild batch longer than a frame's uploads");
            foreach (var kv in uploads) Assert.AreEqual(1, kv.Value, $"uploads of chunk {kv.Key.Level}/{kv.Key.X}/{kv.Key.Y}");
        }
    }

    /// <summary>
    /// U-43: Moguls.hlsl's field (the TS MOGUL_GLSL port the terrain shader draws) against the sim's
    /// <see cref="Moguls.mogulHeightGrad"/> at 4,000 random points, in float on the GPU (a compute shader including it):
    /// first with the shape globals never set (the default shape, as a scene without TerrainLod draws it), then with
    /// <see cref="TerrainLod.MogulShapeGlobals"/> for TS's field and for a knob over the default.
    /// </summary>
    public sealed class MogulShaderTests
    {
        [Test]
        public void ShaderFieldMatchesTheSim()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var cs = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/MogulsCheck.compute");
            try
            {
                Compare(cs, MogulShape.Default, "the default, globals unset");
                foreach (var shape in new[] { MogulShape.Ported, MogulShape.Parse("height=1.3,drop=0.6,shelf=0.2") })
                {
                    var (shape1, shape2) = TerrainLod.MogulShapeGlobals(shape);
                    cs.SetVector("_MogulShape", shape1);
                    cs.SetVector("_MogulShape2", shape2);
                    Compare(cs, shape, shape.ToString());
                }
            }
            finally
            {
                Moguls.Shape = MogulShape.Default;
                cs.SetVector("_MogulShape", Vector4.zero);
                cs.SetVector("_MogulShape2", Vector4.zero);
            }
        }

        static void Compare(ComputeShader cs, MogulShape shape, string what)
        {
            Moguls.Shape = shape;
            const int n = 4096;
            var rnd = new System.Random(432);
            double U(double a, double b) => a + (b - a) * rnd.NextDouble();
            var in0 = new Vector4[n];
            var in1 = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                double sl = U(0, 1.2), th = U(-Math.PI, Math.PI);
                in0[i] = new Vector4((float)U(-3000, 3000), (float)U(-3000, 3000), (float)(rnd.NextDouble() < 0.1 ? 0 : U(0, 1.2)), (float)U(0, 12));
                in1[i] = new Vector4((float)(sl * Math.Cos(th)), (float)(sl * Math.Sin(th)), (float)(rnd.NextDouble() < 0.4 ? 0 : U(0, 1)), 0);
            }
            var b0 = new ComputeBuffer(n, 16); var b1 = new ComputeBuffer(n, 16); var bo = new ComputeBuffer(n, 16);
            var got = new Vector4[n];
            try
            {
                b0.SetData(in0); b1.SetData(in1);
                int k = cs.FindKernel("Field");
                cs.SetBuffer(k, "In0", b0); cs.SetBuffer(k, "In1", b1); cs.SetBuffer(k, "Out", bo);
                cs.Dispatch(k, n / 64, 1, 1);
                bo.GetData(got);
            }
            finally { b0.Release(); b1.Release(); bo.Release(); }
            var o = new double[3];
            double worstH = 0, worstG = 0, worstS = 0; int offH = 0, offG = 0;
            for (int i = 0; i < n; i++)
            {
                Vector4 a = in0[i], b = in1[i];
                Moguls.mogulHeightGrad(a.x, a.y, a.z, b.x, b.y, a.w, o, b.z);
                double dh = Math.Abs(got[i].x - o[0]), dg = Math.Max(Math.Abs(got[i].y - o[1]), Math.Abs(got[i].z - o[2]));
                worstH = Math.Max(worstH, dh); worstG = Math.Max(worstG, dg);
                worstS = Math.Max(worstS, Math.Abs(got[i].w - Moguls.mogulSize(Math.Sqrt(b.x * b.x + b.y * b.y))));
                if (dh > 1e-3) offH++;
                if (dg > 1e-2) offG++;
            }
            Debug.Log($"MogulShaderTests {what}: {n} points, GPU float vs C# double: height worst {worstH * 1000:F3} mm ({offH} over 1 mm), slope worst {worstG:G3} ({offG} over 0.01), mogulSize worst {worstS:G3}");
            Assert.Less(worstS, 1e-4, $"{what}: mogulSize");
            Assert.LessOrEqual(offH, n / 1000, $"{what}: heights over 1 mm (float rounding at a cell or line boundary)");
            Assert.LessOrEqual(offG, n / 1000, $"{what}: slopes over 0.01");
        }
    }
}
