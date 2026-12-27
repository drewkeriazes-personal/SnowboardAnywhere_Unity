using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The boughs swinging back behind a rider (TreeNudge.hlsl), on the GPU, along a trail as BoughTrail keeps it: a rider
    /// going east at 15 m/s who is at x = 0 now.
    /// </summary>
    public sealed class TreeNudgeTests
    {
        const float Speed = 15, Every = (float)BoughTrail.Every;
        static readonly int Points = BoughTrail.Max;

        [SetUp]
        public void NeedsAGpu()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
        }

        [Test]
        public void ABrushedBoughIsPushedAwayAndAlong()
        {
            var m = Run(Points, new Vector4(0, 1, 0.6f, 1))[0];
            Assert.That(m.z, Is.GreaterThan(0.1f), "away from the rider");
            Assert.That(m.x, Is.GreaterThan(0.1f), "along with them");
            Assert.That(new Vector2(m.x, m.z).magnitude, Is.InRange(0.15f, 0.35f), "a visible swing, not a break");
        }

        [Test]
        public void ABrushedBoughIsStillInASecond()
        {
            var boughs = new Vector4[60];
            for (int i = 0; i < boughs.Length; i++) boughs[i] = new Vector4(-Speed * i * 0.02f, 1, 0.6f, 1);
            var got = Run(Points, boughs);
            bool back = false;
            for (int i = 0; i < boughs.Length; i++)
            {
                if (got[i].z < -0.01f) back = true;
                if (i * 0.02f >= 1) Assert.That(((Vector3)got[i]).magnitude, Is.LessThan(0.01f), $"{i * 0.02f:F2} s after the pass");
                if (i > 0) Assert.That(((Vector3)(got[i] - got[i - 1])).magnitude, Is.LessThan(0.09f), $"no jump at {i * 0.02f:F2} s");
            }
            Assert.That(back, "it swings back past where it hung");
        }

        [Test]
        public void TheTrunkStandsStill() => Assert.That((Vector3)Run(Points, new Vector4(0, 1, 0.6f, 0))[0], Is.EqualTo(Vector3.zero));

        [Test]
        public void NobodyNearMovesNothing()
        {
            var got = Run(Points, new Vector4(-5, 1, 2.1f, 1), new Vector4(-5, 1, 40, 1), new Vector4(60, 1, 0, 1));
            foreach (var g in got) Assert.That((Vector3)g, Is.EqualTo(Vector3.zero), "past 2 m");
            Assert.That(got[1].w, Is.Zero, "a tree 40 m off skips the trail");
            Assert.That(got[2].w, Is.Zero, "and one 60 m ahead");
            Assert.That(got[0].w, Is.EqualTo(1), "a tree beside the trail does not");
            Assert.That((Vector4)Run(0, new Vector4(0, 1, 0.6f, 1))[0], Is.EqualTo(Vector4.zero), "no ride: nothing at all");
        }

        static Vector4[] Run(int points, params Vector4[] boughs)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            Assert.IsNotNull(cs, "TreeSnowCheck.compute");
            var trail = new Vector4[2 * Points];
            for (int i = 0; i < points; i++)
            {
                trail[2 * i] = new Vector4(-Speed * Every * i, 1, 0, Every * i);
                trail[2 * i + 1] = new Vector4(1, 0, 1, 0);
            }
            using var bb = new ComputeBuffer(boughs.Length, 16);
            using var bo = new ComputeBuffer(boughs.Length, 16);
            bb.SetData(boughs);
            int k = cs.FindKernel("Nudge");
            cs.SetVectorArray("_TreeNudge", trail);
            cs.SetFloat("_TreeNudgeN", points);
            cs.SetBuffer(k, "Boughs", bb); cs.SetBuffer(k, "NudgeOut", bo);
            cs.Dispatch(k, (boughs.Length + 63) / 64, 1, 1);
            var got = new Vector4[boughs.Length];
            bo.GetData(got);
            return got;
        }
    }
}
