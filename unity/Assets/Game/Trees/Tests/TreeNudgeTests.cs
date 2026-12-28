using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// What a rider does to the trees (TreeNudge.hlsl), on the GPU: the boughs swept aside along a trail as BoughTrail keeps it,
    /// a rider going east at 15 m/s who is at x = 0 now, and a tree shaken as TreeShakes sends it.
    /// </summary>
    public sealed class TreeNudgeTests
    {
        const float Speed = 15, Every = (float)BoughTrail.Every;
        static readonly int Points = BoughTrail.Max;
        /// <summary>a 1.5 m bough from a trunk north of him, reaching south across his line</summary>
        static readonly Vector3 Arm = new Vector3(0, 0, -1.5f);
        static readonly Vector4 Tree = new Vector4(20, 0, 30, 10);

        struct Bough { public Vector3 At, Arm; }

        static Bough B(float x, float y, float z) => new Bough { At = new Vector3(x, y, z), Arm = Arm };
        /// <summary>a bough's tip on <see cref="Tree"/>, this far out to the north and this high</summary>
        static Bough On(float outward, float y) =>
            new Bough { At = new Vector3(Tree.x, y, Tree.z + outward), Arm = new Vector3(0, 0, outward) };

        [SetUp]
        public void NeedsAGpu()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
        }

        [Test]
        public void ABrushedBoughIsSweptAlongAndDown()
        {
            var m = Nudge(Points, B(0, 1, 0.3f))[0];
            Assert.That(m.x, Is.GreaterThan(0.25f), "along with him");
            Assert.That(m.y, Is.LessThan(-0.2f), "and down: what the chase camera sees");
            Assert.That(((Vector3)m).magnitude, Is.InRange(0.4f, 1.1f), "plain to see, not torn off");
        }

        [Test]
        public void ABoughNeverStretches()
        {
            var boughs = Enumerable.Range(0, 60).Select(i => B(-0.3f * i, 1, 0.3f)).ToArray();
            var got = Nudge(Points, boughs);
            for (int i = 0; i < got.Length; i++)
                Assert.That((Arm + (Vector3)got[i]).magnitude, Is.EqualTo(Arm.magnitude).Within(1e-3f), $"{0.3f * i:F1} m behind him");
        }

        [Test]
        public void ABrushedBoughWhipsBackAndSettles()
        {
            var boughs = Enumerable.Range(0, 100).Select(i => B(-Speed * i * 0.02f, 1, 0.3f)).ToArray();
            var got = Nudge(Points, boughs);
            Assert.That(got.Take(25).Max(g => g.y), Is.GreaterThan(0.03f), "up past where it hung within half a second");
            for (int i = 1; i < got.Length; i++)
            {
                Assert.That(((Vector3)(got[i] - got[i - 1])).magnitude, Is.LessThan(0.2f), $"no jump at {i * 0.02f:F2} s");
                if (i * 0.02f >= 1.5f) Assert.That(((Vector3)got[i]).magnitude, Is.LessThan(0.03f), $"still at {i * 0.02f:F2} s");
            }
        }

        [Test]
        public void ABoughAtTheTrunkStandsStill() =>
            Assert.That((Vector3)Nudge(Points, new Bough { At = new Vector3(0, 1, 0.3f) })[0], Is.EqualTo(Vector3.zero));

        /// <summary>rooted in the ground, its arm straight up: the way the trunk's lever left it standing</summary>
        [Test]
        public void AShrubBendsFromItsRoot()
        {
            var got = Nudge(Points, new Bough { At = new Vector3(0, 1, 0.2f), Arm = new Vector3(0, 1, 0) },
                new Bough { At = new Vector3(0, 0.05f, 0.2f), Arm = new Vector3(0, 0.05f, 0) });
            Assert.That(new Vector2(got[0].x, got[0].z).magnitude, Is.GreaterThan(0.3f), "its top goes over");
            Assert.That(((Vector3)got[1]).magnitude, Is.LessThan(0.05f), "its foot stays");
        }

        [Test]
        public void NobodyNearMovesNothing()
        {
            var got = Nudge(Points, B(-5, 1, 1.65f), B(-5, 1, 40), B(60, 1, 0));
            foreach (var g in got) Assert.That((Vector3)g, Is.EqualTo(Vector3.zero), "past his arms");
            Assert.That(got[1].w, Is.Zero, "a tree 40 m off skips the trail");
            Assert.That(got[2].w, Is.Zero, "and one 60 m ahead");
            Assert.That(got[0].w, Is.EqualTo(1), "a tree beside the trail does not");
            Assert.That(Nudge(0, B(0, 1, 0.3f))[0], Is.EqualTo(Vector4.zero), "no ride: nothing at all");
        }

        [Test]
        public void ABrushedTreeBouncesWhereItWasTouched()
        {
            float near = 0, high = 0, trunk = 0;
            for (float t = 0.02f; t < 0.5f; t += 0.02f)
            {
                var m = Shake(t, 0, On(1.4f, 1), On(1.4f, 9), new Bough { At = new Vector3(Tree.x, 1, Tree.z) });
                near = Mathf.Max(near, Mathf.Abs(m[0].y));
                high = Mathf.Max(high, Mathf.Abs(m[1].y));
                trunk = Mathf.Max(trunk, ((Vector3)m[2]).magnitude);
            }
            Assert.That(near, Is.InRange(0.2f, 0.5f), "the boughs he touched");
            Assert.That(high, Is.LessThan(0.05f), "not those 8 m up");
            Assert.That(trunk, Is.LessThan(0.02f), "the trunk beside him hardly moves");
        }

        [Test]
        public void AHitTrunkShakesTheTop()
        {
            var top = new Bough { At = new Vector3(Tree.x, 10, Tree.z) };
            float hit = 0, brushed = 0;
            for (float t = 0.02f; t < 0.5f; t += 0.02f)
            {
                hit = Mathf.Max(hit, Mathf.Abs(Shake(t, 1, top)[0].x));
                brushed = Mathf.Max(brushed, Mathf.Abs(Shake(t, 0, top)[0].x));
            }
            Assert.That(hit, Is.InRange(0.3f, 0.8f));
            Assert.That(brushed, Is.InRange(0.1f, hit - 0.1f));
        }

        [Test]
        public void OnlyTheShakenTreeMoves()
        {
            var got = Shake(0.1f, 1, new Vector4(Tree.x + 1, 0, Tree.z, 10), On(1.4f, 1));
            Assert.That(got[0], Is.EqualTo(Vector4.zero), "its neighbour 1 m off");
        }

        static Vector4[] Nudge(int points, params Bough[] boughs)
        {
            var trail = new Vector4[2 * Points];
            for (int i = 0; i < points; i++)
            {
                trail[2 * i] = new Vector4(-Speed * Every * i, 1, 0, Every * i);
                trail[2 * i + 1] = new Vector4(1, 0, 1, 0);
            }
            return Run("Nudge", boughs, cs =>
            {
                cs.SetVectorArray("_TreeNudge", trail);
                cs.SetFloat("_TreeNudgeN", points);
            });
        }

        static Vector4[] Shake(float time, float all, params Bough[] boughs) => Shake(time, all, Tree, boughs);

        /// <summary>the tree at <see cref="Tree"/>, pushed east at 1 m up at full size this long ago, as `drawn` moves</summary>
        static Vector4[] Shake(float time, float all, Vector4 drawn, params Bough[] boughs)
        {
            var shake = new Vector4[2 * TreeShakes.Max];
            shake[0] = new Vector4(Tree.x, Tree.z, time, 1);
            shake[1] = new Vector4(1, 0, 1, all);
            return Run("Shake", boughs, cs =>
            {
                cs.SetVectorArray("_TreeShake", shake);
                cs.SetFloat("_TreeShakeN", 1);
                cs.SetVector("ShakeTree", drawn);
            });
        }

        static Vector4[] Run(string kernel, Bough[] boughs, System.Action<ComputeShader> set)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            Assert.IsNotNull(cs, "TreeSnowCheck.compute");
            using var bb = new ComputeBuffer(boughs.Length, 24);
            using var bo = new ComputeBuffer(boughs.Length, 16);
            bb.SetData(boughs);
            int k = cs.FindKernel(kernel);
            set(cs);
            cs.SetBuffer(k, "Boughs", bb); cs.SetBuffer(k, "NudgeOut", bo);
            cs.Dispatch(k, (boughs.Length + 63) / 64, 1, 1);
            var got = new Vector4[boughs.Length];
            bo.GetData(got);
            return got;
        }
    }
}
