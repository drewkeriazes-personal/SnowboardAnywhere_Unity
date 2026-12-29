using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The far forest the terrain paints (Shaders/TerrainForest.hlsl), on the GPU: breaking it up adds and takes no forest, the
    /// fall line streaks turn with the slope without a jump, and its snow is the drawn trees'. Skipped without compute shaders.
    /// </summary>
    public sealed class TerrainForestTests
    {
        const int Points = 4096;

        [SetUp]
        public void NeedsCompute()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
        }

        static Vector4[] Run(Vector4[] points, Vector4[] ground, Vector3 snow = default, Vector2 storm = default,
            string kernelName = "Forest")
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/ForestCheck.compute");
            int n = points.Length, kernel = cs.FindKernel(kernelName);
            using var in0 = new ComputeBuffer(n, 16);
            using var in1 = new ComputeBuffer(n, 16);
            using var to = new ComputeBuffer(n, 16);
            in0.SetData(points);
            in1.SetData(ground);
            cs.SetBuffer(kernel, "In0", in0);
            cs.SetBuffer(kernel, "In1", in1);
            cs.SetBuffer(kernel, "Out", to);
            cs.SetVector("_TreeSnow", snow);
            cs.SetVector("_TreeStorm", storm);
            cs.SetVector("_TreeGhostZ", new Vector2(3000, 3200));
            cs.Dispatch(kernel, (n + 63) / 64, 1, 1);
            var got = new Vector4[n];
            to.GetData(got);
            return got;
        }

        /// <summary>points over 16 km of slopes of 27 degrees facing every way, seen at <paramref name="pixel"/> m a pixel</summary>
        static Vector4[] Hills(float share, float pixel)
        {
            var random = new System.Random(3);
            float Next(float lo, float hi) => lo + (float)random.NextDouble() * (hi - lo);
            var points = new Vector4[Points];
            var ground = new Vector4[Points];
            for (int i = 0; i < Points; i++)
            {
                float turn = Next(0, 2 * Mathf.PI);
                points[i] = new Vector4(Next(-8000, 8000), Next(-8000, 8000), Next(2500, 3500), share);
                ground[i] = new Vector4(0.5f * Mathf.Cos(turn), 0.5f * Mathf.Sin(turn), pixel);
            }
            return Run(points, ground);
        }

        [Test]
        public void ABrokenForestKeepsItsShare([Values(0f, 0.2f, 0.5f, 0.8f, 1f)] float share, [Values(5f, 30f, 200f)] float pixel) =>
            Assert.AreEqual(share, Hills(share, pixel).Average(p => p.x), 0.1, "the mean share under crowns");

        [Test]
        public void OpenGroundGrowsNoTreeAndAClosedStandHasNoHole([Values(5f, 30f, 200f)] float pixel)
        {
            Assert.AreEqual(0, Hills(0, pixel).Max(p => p.x), "no cover, no tree");
            Assert.Greater(Hills(1, pixel).Min(p => p.x), 0.7, "a gap in a closed stand shows some snow, never a clearing");
        }

        [Test]
        public void AFarRunIsACutAndTheStandBesideItIsWhole()
        {
            // a run's middle in the mid cover, its edge, the stand
            var cells = new[] { 0.2f, 0.35f, 0.6f, 0.85f }.Select(s => new Vector4(0, 0, 0, s)).ToArray();
            float[] stands = Run(cells, new Vector4[cells.Length], kernelName: "Cut").Select(c => c.x).ToArray();
            Assert.AreEqual(0, stands[0], "no tree on the run");
            Assert.That(stands[1], Is.InRange(0.1f, 0.5f), "most of a narrow run is open");
            Assert.AreEqual(1, stands[2], "the stand keeps its forest");
            Assert.AreEqual(1, stands[3]);
        }

        [Test]
        public void AThinForestIsTreesAndSnowWhileAPixelCanShowThem()
        {
            float[] near = Hills(0.5f, 5).Select(p => p.x).ToArray(), far = Hills(0.5f, 200).Select(p => p.x).ToArray();
            Assert.Greater(near.Count(s => s < 0.1f), Points / 5, "open snow between the trees");
            Assert.Greater(near.Count(s => s > 0.9f), Points / 5, "and stands with none");
            Assert.Greater(far.Min(), 0.2, "far off it is one even mix, so nothing is finer than a pixel");
            Assert.Less(far.Max(), 0.8);
        }

        [Test]
        public void TheStreaksTurnWithTheSlopeWithoutAJump()
        {
            var points = new Vector4[721];
            var ground = new Vector4[721];
            for (int i = 0; i < points.Length; i++)
            {
                float turn = i / 2f * Mathf.Deg2Rad;
                points[i] = new Vector4(1234, -567, 3000, 0.5f);
                ground[i] = new Vector4(0.5f * Mathf.Cos(turn), 0.5f * Mathf.Sin(turn), 5);
            }
            var got = Run(points, ground);
            for (int i = 1; i < got.Length; i++) Assert.AreEqual(got[i - 1].y, got[i].y, 0.08, $"half a degree on from {(i - 1) / 2f}");
            Assert.Greater(got.Max(p => p.y) - got.Min(p => p.y), 0.05, "there are streaks to turn");
        }

        [Test]
        public void FlatGroundHasNoStreaks() =>
            Assert.AreEqual(0, Run(new[] { new Vector4(1234, -567, 3000, 0.5f) }, new[] { new Vector4(0, 0, 5) })[0].y);

        [Test]
        public void ItsSnowIsTheDrawnTrees()
        {
            float Load(Vector3 snow, Vector2 storm, float height) =>
                Run(new[] { new Vector4(0, 0, height, 1) }, new[] { new Vector4(0, 0, 5) }, snow, storm)[0].w;
            Assert.AreEqual(0, Load(default, default, 2500), "no trees set anything yet: bare needles");
            Assert.AreEqual(0.35, Load(new Vector3(0.35f, 0, 0), default, 2500), 1e-5, "an ordinary day");
            Assert.AreEqual(1, Load(new Vector3(1, 0, 0), new Vector2(0.6f, 1), 2500), 1e-5, "a powder day");
            Assert.AreEqual(0.7, Load(new Vector3(1, 0, 0), new Vector2(0.6f, 0.5f), 2500), 1e-5, "half the storm shed");
            Assert.AreEqual(1, Load(new Vector3(0.2f, 0, 1), default, 3300), 1e-5, "snow ghosts over their line");
            Assert.AreEqual(0.2, Load(new Vector3(0.2f, 0, 1), default, 2900), 1e-5, "and none under it");
        }
    }
}
