using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The stems' handover to the grown crowns (TreeKit.hlsl TreeStemVis, TreeStemGrowth; the band TreeBands.StemFade, its
    /// place among the LOD bands in dotnet TreeBandsTests): per 100 m block, the crowns' drawn area D (1 + F g s) and the
    /// stems' F S (1 - s), with g = S / D, add up to D + F S at every distance, so no step shows at the stems' edge. On the GPU.
    /// </summary>
    public sealed class TreeStemFadeTests
    {
        const float Reach = 2500;
        static readonly float[] Grows = { 0, 1, 4.25f, 8 };

        [TestCase(1f)]
        [TestCase(0.35f)]
        public void TheDrawnCanopyHoldsAcrossTheHandover(float forest)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            var (from, to) = TreeBands.StemFade(Reach);
            var dists = new float[24];
            for (int i = 0; i < dists.Length; i++) dists[i] = i * 3000f / (dists.Length - 1);
            var trees = Trees();
            var got = Probe(trees, dists, new Vector3(from, to, forest));
            int stems = 255;
            for (int k = 0; k < dists.Length; k++)
            {
                float d = dists[k], s = Smooth(from, to, d), keep = 1 - s;
                double mean = 0;
                for (int i = 0; i < stems; i++)
                {
                    var o = got[i * dists.Length + k];
                    Assert.That(o.x, Is.EqualTo((i + 0.5f) / 255).Within(1e-6f), "the stem's draw as staged");
                    if (d <= from) Assert.AreEqual(1f, o.y, $"a stem at {d} m, before the band");
                    if (d >= to) Assert.AreEqual(0f, o.y, $"a stem at {d} m, past the stems' reach");
                    mean += o.y / stems;
                }
                // the ramp is centred on the share kept; near a share of 1 its top clips at the last draw
                double bound = 1.0 / 255 + (keep > 0.96f ? keep / 48 : 0) + 1e-4;
                Assert.That(mean, Is.EqualTo(keep).Within(bound), $"the share of stems drawn at {d} m");
                for (int j = 0; j < Grows.Length; j++)
                {
                    var o = got[(stems + j) * dists.Length + k];
                    float g = Grows[j];
                    Assert.AreEqual(-1f, o.x, "a detected crown has no draw");
                    Assert.AreEqual(1f, o.y, "a detected crown always draws");
                    Assert.That(o.z * o.z, Is.EqualTo(1 + forest * g * s).Within(1e-4f), $"crown area at {d} m, grow {g}");
                    // per block of crown area 1 and stem area g: the crowns grown plus the stems still drawn
                    Assert.That(o.z * o.z + forest * g * mean, Is.EqualTo(1 + forest * g).Within(forest * g * bound + 1e-4),
                        $"the drawn canopy at {d} m, grow {g}");
                }
            }
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        /// <summary>255 stems, one per draw, then a crown per growth in <see cref="Grows"/>, staged as the renderer stages them</summary>
        static TreeGpu[] Trees()
        {
            int n = 255 + Grows.Length;
            var cell = new TreeCell
            {
                Records = new float[n * 6], Crown = new float[n], Yaw = new float[n], Species = new byte[n], Variant = new byte[n],
                Thin = new float[n], Grow = new float[n], Tint = new float[n * 3], Trim = new float[n * 3], Lean = new float[n * 2],
            };
            var order = new TreeGpu[n];
            // the stems are the records past CrownCount: the crowns first in the cell, then moved behind the stems here
            cell.CrownCount = Grows.Length;
            for (int j = 0; j < Grows.Length; j++) cell.Grow[j] = Grows[j];
            for (int i = 0; i < n; i++) cell.Records[i * 6 + 3] = 10;
            var staged = TreeGpu.Stage(cell);
            for (int i = 0; i < 255; i++)
            {
                order[i] = staged[Grows.Length + i];
                order[i].Tint = order[i].Tint & 0xFFFFFFu | (uint)(i + 1) << 24; // every draw once
            }
            for (int j = 0; j < Grows.Length; j++) order[255 + j] = staged[j];
            return order;
        }

        static Vector4[] Probe(TreeGpu[] trees, float[] dists, Vector3 fade)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeStemFadeCheck.compute");
            Assert.IsNotNull(cs, "TreeStemFadeCheck.compute");
            int n = trees.Length * dists.Length;
            var bt = new ComputeBuffer(trees.Length, TreeGpu.Stride);
            var bd = new ComputeBuffer(dists.Length, 4);
            var bo = new ComputeBuffer(n, 16);
            var got = new Vector4[n];
            try
            {
                bt.SetData(trees); bd.SetData(dists);
                int k = cs.FindKernel("Probe");
                cs.SetVector("_TreeStemFade", fade);
                cs.SetInt("Count", trees.Length);
                cs.SetInt("Dists", dists.Length);
                cs.SetBuffer(k, "Trees", bt); cs.SetBuffer(k, "Dist", bd); cs.SetBuffer(k, "Out", bo);
                cs.Dispatch(k, (n + 63) / 64, 1, 1);
                bo.GetData(got);
            }
            finally { bt.Release(); bd.Release(); bo.Release(); }
            return got;
        }
    }
}
