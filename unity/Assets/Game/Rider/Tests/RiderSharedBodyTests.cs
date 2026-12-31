using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>One modelled body for every rig that asks for a shared one in its look (RiderRigShared.cs): the menu's ghosts</summary>
    public sealed class RiderSharedBodyTests
    {
        static readonly string[] Parts = { "body head", "body core", "body limbs", "body far" };

        readonly List<Object> made = new List<Object>();
        readonly List<RiderRig> rigs = new List<RiderRig>();

        [TearDown]
        public void TearDown()
        {
            foreach (var r in rigs) r.Destroy();
            foreach (var o in made) Object.DestroyImmediate(o);
            rigs.Clear(); made.Clear();
        }

        RiderRig Rig(bool shared = true, HeadPiece head = HeadPiece.Helmet, Discipline gear = Discipline.Board)
        {
            var root = new GameObject("shared body check");
            var mats = RiderRig.DefaultMaterials("RiderGhost");
            made.Add(root);
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, gear, new RiderLook(head, HandPiece.Gloves), shared: shared);
            rigs.Add(rig);
            return rig;
        }

        void Destroy(RiderRig rig)
        {
            rigs.Remove(rig);
            rig.Destroy();
        }

        static SkinnedMeshRenderer Part(RiderRig rig, string name) => rig.body.Find(name).GetComponent<SkinnedMeshRenderer>();
        static Mesh[] Meshes(RiderRig rig) => Parts.Select(n => Part(rig, n).sharedMesh).ToArray();

        [Test]
        public void ASharedBodyIsTheSameBody()
        {
            Rig();
            RiderRig second = Rig(gear: Discipline.Ski), own = Rig(shared: false, gear: Discipline.Ski);
            foreach (string name in Parts.Concat(new[] { "boots", "boots far" }))
            {
                SkinnedMeshRenderer a = Part(second, name), b = Part(own, name);
                CollectionAssert.AreEqual(b.bones.Select(t => t.name), a.bones.Select(t => t.name), $"{name}: the bones");
                Assert.AreEqual(b.sharedMaterials.Length, a.sharedMaterials.Length, $"{name}: a material a slot");
                Mesh m = a.sharedMesh, want = b.sharedMesh;
                CollectionAssert.AreEqual(want.vertices, m.vertices, $"{name}: the vertices");
                CollectionAssert.AreEqual(want.triangles, m.triangles, $"{name}: the triangles");
                CollectionAssert.AreEqual(want.boneWeights, m.boneWeights, $"{name}: the weights");
                CollectionAssert.AreEqual(want.colors, m.colors, $"{name}: the sway and the wind's reach");
                CollectionAssert.AreEqual(want.bindposes, m.bindposes, $"{name}: the bind poses");
            }
            Assert.AreEqual(7, own.Flaps.Count, "the hem's four chains, two cuffs and the hood");
            CollectionAssert.AreEqual(own.Flaps.Select(f => (f.Parent.name, f.Segment(1).position)),
                second.Flaps.Select(f => (f.Parent.name, f.Segment(1).position)), "the cloth's chains");
            Assert.AreEqual(own.body.GetComponent<LODGroup>().lodCount, second.body.GetComponent<LODGroup>().lodCount, "the far body");
        }

        [Test]
        public void OnlyTheSameLookShares()
        {
            RiderRig first = Rig(), same = Rig(), beanie = Rig(head: HeadPiece.Beanie), own = Rig(shared: false);
            CollectionAssert.AreEqual(Meshes(first), Meshes(same), "one body");
            CollectionAssert.IsEmpty(Meshes(first).Intersect(Meshes(beanie)), "another look, another body");
            CollectionAssert.IsEmpty(Meshes(first).Intersect(Meshes(Rig(gear: Discipline.Ski))), "a skier's has no boots of its own");
            CollectionAssert.IsEmpty(Meshes(first).Intersect(Meshes(own)), "a rig that did not ask has its own, for the wind to fit");
        }

        [Test]
        public void TheLastRigFreesTheBody()
        {
            RiderRig first = Rig(), last = Rig();
            var body = Meshes(first);
            Destroy(first);
            Assert.True(body.All(m => m != null), "the other rider still wears it");
            last.body.parent.gameObject.SetActive(false); // a ghost out of its window
            Destroy(last);
            Assert.True(body.All(m => m == null), "nobody does");
            Assert.True(Meshes(Rig()).All(m => m != null), "and the next is built again");
        }

        [Test]
        public void AGoneBodyIsBuiltAgain()
        {
            var old = Rig();
            foreach (var m in Meshes(old)) Object.DestroyImmediate(m);
            var fresh = Rig();
            Assert.True(Meshes(fresh).All(m => m != null), "not the meshes that went");
            Destroy(old);
            Assert.True(Meshes(fresh).All(m => m != null), "nor does the old rig take the new ones with it");
            CollectionAssert.AreEqual(Meshes(fresh), Meshes(Rig()), "which the next rider wears");
        }

        static float Grip(RiderRig rig)
        {
            var limbs = Part(rig, "body limbs");
            return limbs.GetBlendShapeWeight(limbs.sharedMesh.GetBlendShapeIndex("Grip_R"));
        }

        [Test]
        public void EachOpensItsOwnHands()
        {
            RiderRig open = Rig(), shut = Rig();
            open.HandOpen[1] = 1;
            open.FinishPose();
            shut.FinishPose();
            Assert.AreEqual(100, Grip(open), 0.1f, "open");
            Assert.AreEqual(0, Grip(shut), 0.1f, "a fist");
        }

        [Test]
        public void AHiddenRiderKeepsItsHands()
        {
            var root = new GameObject("hidden");
            made.Add(root);
            var view = new RiderView(root.transform, RiderRig.DefaultMaterials("RiderGhost"),
                RiderLook.Default.WithModel(RiderModel.Original), shared: true);
            view.Group.gameObject.SetActive(false);
            view.SetLook(RiderLook.Default); // picked in Settings while he is out of sight
            view.Group.gameObject.SetActive(true);
            view.Rig.HandOpen[1] = 1;
            view.Rig.FinishPose();
            Assert.AreEqual(100, Grip(view.Rig), 0.1f);
            view.Destroy();
        }
    }
}
