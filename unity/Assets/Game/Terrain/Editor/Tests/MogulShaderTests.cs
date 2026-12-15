using System;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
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
