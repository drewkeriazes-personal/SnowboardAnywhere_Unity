using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// <see cref="RiderView.SplitCopy"/> (TS RiderView.splitPart): each half folds the other half's bones away and hides
    /// its parts, keeps the live pose, leaves the live rider alone, and the top half's head shows even after first person.
    /// </summary>
    public sealed class RiderSplitTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        static Transform Bone(Transform copy, B b) => copy.GetComponentsInChildren<Transform>(true).First(t => t.name == b.ToString());

        static SkinnedMeshRenderer Part(Transform copy, SkinnedMeshRenderer live) =>
            copy.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == live.name);

        [Test]
        public void EachHalfHidesTheOtherHalfsBones()
        {
            var root = new GameObject("split check");
            made.Add(root);
            var view = new RiderView(root.transform) { FirstPerson = true, HelmetCam = true };
            view.Rig[B.LeftArm].localRotation = Quaternion.Euler(0, 0, 40); // a pose the copy must keep
            var top = view.SplitCopy(RiderHalf.Top, root.transform, out var topGrip);
            var legs = view.SplitCopy(RiderHalf.Legs, root.transform, out var legsGrip);

            Assert.AreEqual(B.Spine1.ToString(), topGrip.name, "the top is held by the chest");
            Assert.AreEqual(B.Hips.ToString(), legsGrip.name, "the legs by the hips");
            Assert.That(topGrip.IsChildOf(top) && legsGrip.IsChildOf(legs), "each grip is the copy's own bone");
            Assert.AreEqual(Vector3.one * 0.001f, Bone(top, B.LeftUpLeg).localScale, "the top folds the legs away");
            Assert.AreEqual(Vector3.one * 0.001f, Bone(top, B.RightUpLeg).localScale);
            Assert.AreEqual(Vector3.one, Bone(top, B.Spine).localScale);
            Assert.AreEqual(Vector3.one * 0.001f, Bone(legs, B.Spine).localScale, "the legs fold the spine away");
            Assert.AreEqual(Vector3.one, Bone(legs, B.LeftUpLeg).localScale);
            Assert.False(top.GetComponentsInChildren<Transform>(true).First(t => t.name == view.Rig.board.name).gameObject.activeSelf,
                "the top half has no board");
            Assert.True(legs.GetComponentsInChildren<Transform>(true).First(t => t.name == view.Rig.board.name).gameObject.activeSelf,
                "the legs keep it");
            foreach (var live in new[] { view.Rig.head, view.Rig.core })
            {
                var t = Part(top, live);
                Assert.True(t.enabled, $"{live.name} on the top half");
                Assert.AreEqual(ShadowCastingMode.On, t.shadowCastingMode, $"{live.name} drawn, though the catch was in the helmet cam");
                Assert.False(Part(legs, live).enabled, $"{live.name} off on the legs");
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, live.shadowCastingMode, $"the live {live.name} untouched");
            }
            Assert.AreEqual(view.Rig[B.LeftArm].localRotation, Bone(top, B.LeftArm).localRotation, "the live pose");
            Assert.AreEqual(Vector3.one, view.Rig[B.Spine].localScale, "the live rider's bones untouched");
            Assert.AreEqual(Vector3.one, view.Rig[B.LeftUpLeg].localScale);
            var skin = Part(top, view.Rig.core);
            Assert.That(skin.bones.All(b => b.IsChildOf(top)), "the copy's skin rides the copy's bones");
        }
    }
}
