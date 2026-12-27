using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The modelled rider keeps a person's volume under his clothes: a ring of cloth round each knee, elbow, hip and shoulder,
    /// as skinned, holds its size however far the joint bends or twists. tools/rider_model/volume.py measures the same in
    /// every pose of the game; this holds the shipped rig to it.
    /// </summary>
    public sealed class RiderVolumeTests
    {
        readonly List<Object> made = new List<Object>();
        RiderRig rig;

        /// <summary>where a ring crosses a mesh edge: its two vertices and how far between them</summary>
        struct Edge
        {
            public SkinnedMeshRenderer skin;
            public int a, b;
            public float t;
        }

        /// <summary>the near body's renderers, all in the body's frame</summary>
        IEnumerable<SkinnedMeshRenderer> Near => rig.body.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name != "body far");

        [SetUp]
        public void SetUp()
        {
            var root = new GameObject("volume check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            rig = new RiderRig(root.transform, mats, false, look: RiderLook.Default.WithModel(RiderModel.V4));
        }

        [TearDown]
        public void TearDown()
        {
            rig.Destroy();
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
        }

        // the most each joint does riding (volume.py): the squat's and the landing's knee, the carried board's elbow, the deep
        // carve's hips, a press's and a windmill's arms; and the ragdoll's twist at its hold
        [TestCase(B.LeftLeg, M.Pants, -154, 0, 0.75f, TestName = "a knee folded to 154 degrees")]
        [TestCase(B.RightLeg, M.Pants, -110, 15, 0.75f, TestName = "a knee bent and turned")]
        [TestCase(B.LeftForeArm, M.Jacket, 130, 0, 0.75f, TestName = "an elbow folded to 130 degrees")]
        [TestCase(B.RightForeArm, M.Jacket, 90, 80, 0.75f, TestName = "an elbow bent and turned in a crash")]
        [TestCase(B.RightUpLeg, M.Pants, 100, 0, 0.75f, TestName = "a hip folded to 100 degrees")]
        [TestCase(B.LeftArm, M.Jacket, 130, 0, 0.7f, TestName = "an arm raised to 130 degrees")]
        [TestCase(B.RightArm, M.Jacket, 90, 70, 0.7f, TestName = "an arm raised and turned in a crash")]
        public void AJointKeepsItsVolume(B joint, M slot, float bend, float twist, float least)
        {
            var cut = Ring(joint, slot);
            float rest = Area(cut);
            Assert.Greater(rest, 0.008f, "a ring right round the limb");
            rig[joint].localRotation = Quaternion.AngleAxis(-bend, Vector3.right) * Quaternion.AngleAxis(twist, Vector3.up);
            Assert.Greater(Area(cut) / rest, least, "of the cloth's section halfway through the joint");
        }

        /// <summary>a leg in loose pants is widest at the thigh, not at its knee or its boot (volume.py's legs.py measures the bends too)</summary>
        [Test]
        public void HisLegsAreThickestAtTheThigh([Values(1, -1)] int side)
        {
            var cloth = Near.SelectMany(r =>
            {
                var at = r.sharedMesh.vertices;
                return r.sharedMesh.GetTriangles((int)M.Pants).Distinct().Select(i => at[i]);
            }).ToArray();
            float Size(float height)
            {
                var ring = cloth.Where(v => Mathf.Abs(v.y - height) < 0.015f && v.x * side > 0).ToArray();
                Assert.Greater(ring.Length, 12, $"the leg at {height} m");
                return (ring.Max(v => v.x) - ring.Min(v => v.x) + ring.Max(v => v.z) - ring.Min(v => v.z)) / 2;
            }
            float thigh = Size(0.68f);
            Assert.Less(Size(0.49f) / thigh, 0.95f, "the knee");
            Assert.Less(Size(0.36f) / thigh, 0.95f, "the calf");
        }

        /// <summary>
        /// the segments the middle of `joint` cuts the clothes in: where the joint's own bone and those past it carry half of
        /// the cloth. The torso's and the limbs' meshes meet there, so a shoulder's or a hip's ring is in both
        /// </summary>
        List<(Edge from, Edge to)> Ring(B joint, M slot)
        {
            var ring = new List<(Edge, Edge)>();
            foreach (var skin in Near) Cut(skin, joint, slot, ring);
            return ring;
        }

        void Cut(SkinnedMeshRenderer skin, B joint, M slot, List<(Edge, Edge)> ring)
        {
            var mesh = skin.sharedMesh;
            var past = skin.bones.Select(b => Past(b, joint)).ToArray();
            var share = mesh.boneWeights.Select(w => past[w.boneIndex0] * w.weight0 + past[w.boneIndex1] * w.weight1
                + past[w.boneIndex2] * w.weight2 + past[w.boneIndex3] * w.weight3 - 0.5f).ToArray();
            var tris = mesh.GetTriangles((int)slot);
            for (int i = 0; i < tris.Length; i += 3)
            {
                Edge? up = null, down = null;
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[i + k], b = tris[i + (k + 1) % 3];
                    if (share[a] < 0 == share[b] < 0) continue;
                    var at = new Edge { skin = skin, a = a, b = b, t = share[a] / (share[a] - share[b]) };
                    if (share[a] < 0) up = at; else down = at;
                }
                if (up.HasValue && down.HasValue) ring.Add((up.Value, down.Value));
            }
        }

        /// <summary>how far a skin bone turns with `joint`: 1 for it and those past it, a step's share for the bones between</summary>
        float Past(Transform bone, B joint)
        {
            if (!bone.IsChildOf(rig[joint])) return 0;
            string own = $"{joint} ";
            // a cloth bone is named after its joint too, and hangs past it
            return bone.name.StartsWith(own, StringComparison.Ordinal) && int.TryParse(bone.name.Substring(own.Length), out int step) ? step / 4f : 1;
        }

        /// <summary>
        /// a ring's area as skinned now (m^2): half the sum of its segments' cross products, which needs no order; a jacket's
        /// lining turns the other way and takes its own section off, in both poses alike
        /// </summary>
        float Area(List<(Edge from, Edge to)> ring)
        {
            rig.FinishPose();
            var posed = Near.ToDictionary(skin => skin, skin =>
            {
                var baked = new Mesh();
                made.Add(baked);
                skin.BakeMesh(baked, true);
                return baked.vertices;
            });
            Vector3 At(Edge e) => Vector3.Lerp(posed[e.skin][e.a], posed[e.skin][e.b], e.t);
            var o = At(ring[0].from);
            var sum = Vector3.zero;
            foreach (var (from, to) in ring) sum += Vector3.Cross(At(from) - o, At(to) - o);
            return sum.magnitude / 2;
        }
    }
}
