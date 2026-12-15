using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The old tracks' groove field (Shaders/TerrainTracks.hlsl) on the GPU, through TracksCheck.compute. The chunk
    /// vertices' tracks are tested without Unity (Terrain.Tests' TerrainTrackTests).
    /// </summary>
    public sealed class TrackShaderTests
    {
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
