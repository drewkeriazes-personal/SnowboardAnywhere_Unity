using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The clothes' spring chains through the shipped RiderView on a held rider (the sim not stepped, its fields set): the
    /// chains and bones the rig builds, the hem swinging out of a turn riding regular or switch, a landing jolting them,
    /// and every path that puts them at rest or holds them: a new rig, a teleport, first person, a crash and the get-up,
    /// and ghosts far from the camera.
    /// </summary>
    public sealed class RiderClothTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>the code-built body unless told: its hem, cuffs and hood are what the chains are counted on</summary>
        RiderView View(RiderLook look = null)
        {
            var root = new GameObject("cloth check");
            made.Add(root);
            var view = new RiderView(root.transform);
            view.SetLook(look ?? RiderLook.Default.WithModel(RiderModel.Original));
            return view;
        }

        static Rider Held()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 12; r.Speed = 12;
            return r;
        }

        static void Run(RiderView view, Rider r, float seconds)
        {
            for (float t = 0; t < seconds; t += Dt) view.Update(r, Dt, false, false);
        }

        /// <summary>a chain's tip now and at rest, in the world</summary>
        static (Vector3 now, Vector3 rest) Tip(RiderRig.ClothFlap f)
        {
            var c = f.Chain;
            int n = c.Joints;
            return (f.Parent.TransformPoint((float)c.X(n), (float)c.Y(n), (float)c.Z(n)),
                f.Parent.TransformPoint((float)c.RestX(n), (float)c.RestY(n), (float)c.RestZ(n)));
        }

        /// <summary>a chain's tip in its parent's frame</summary>
        static Vector3 Hang(RiderRig.ClothFlap f)
        {
            var c = f.Chain;
            return new Vector3((float)c.X(c.Joints), (float)c.Y(c.Joints), (float)c.Z(c.Joints));
        }

        static float Off(RiderRig.ClothFlap f)
        {
            var (now, rest) = Tip(f);
            return Vector3.Distance(now, rest);
        }

        static IEnumerable<RiderRig.ClothFlap> Hem(RiderView v) => v.Rig.Flaps.Where(f => f.Parent == v.Rig[B.Hips]);

        static IEnumerable<RiderRig.ClothFlap> Cuffs(RiderView v) =>
            v.Rig.Flaps.Where(f => f.Parent == v.Rig[B.LeftLeg] || f.Parent == v.Rig[B.RightLeg]);

        static bool AtRest(RiderRig.ClothFlap f)
        {
            for (int j = 0; j < f.Chain.Joints; j++)
                if (Quaternion.Angle(f.Segment(j).localRotation, Quaternion.identity) > 1e-3f) return false;
            return Off(f) < 1e-5f;
        }

        [Test]
        public void ChainsAndBonesOnTheRig()
        {
            var view = View();
            Assert.AreEqual(4, Hem(view).Count(), "the hem in four quadrants");
            Assert.AreEqual(2, Cuffs(view).Count(), "a cuff a leg");
            Assert.AreEqual(6, view.Rig.Flaps.Count, "no hood chain on the shell");
            Assert.True(view.Rig.Flaps.All(f => f.Chain.Joints == 2), "two joints a chain");
            Assert.AreEqual(20, view.Rig.bones.Length, "the ragdoll's 18 and the collar bones");
            var core = view.Rig.core;
            Assert.AreEqual(20 + 12, core.bones.Length, "the cloth bones after the 20 in the skinned bone list");
            Assert.AreEqual(core.bones.Length, core.sharedMesh.bindposes.Length, "a bind pose each");
            var hoodie = View(new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, TopFit.Hoodie, BottomFit.Baggy,
                model: RiderModel.Original));
            Assert.AreEqual(7, hoodie.Rig.Flaps.Count, "the hoodie's hood hangs on one more");
            Assert.AreEqual(1, hoodie.Rig.Flaps.Count(f => f.Parent == hoodie.Rig[B.Spine2]), "from the chest");
        }

        [Test]
        public void HemAndCuffVerticesRideTheirChains()
        {
            var view = View();
            var weights = view.Rig.core.sharedMesh.boneWeights;
            var core = view.Rig.core.bones;
            int onCloth = weights.Count(w => core[w.boneIndex0].name.Contains("cloth") || core[w.boneIndex1].name.Contains("cloth"));
            Assert.Greater(onCloth, 0, "hem vertices hang on the hem's chains");
            foreach (var w in weights)
                foreach (var (b, k) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                    if (k > 0 && core[b].name.Contains("cloth"))
                        Assert.AreEqual("Hips", core[b].parent.name, "the jacket's cloth bones are the hem's");
            var limbs = view.Rig.body.Find("body limbs").GetComponent<SkinnedMeshRenderer>();
            Assert.True(limbs.sharedMesh.boneWeights.Any(w => limbs.bones[w.boneIndex0].name.Contains("cloth")), "the cuffs hang on theirs");
        }

        [TestCase(false, TestName = "the hem swings out of the turn riding regular")]
        [TestCase(true, TestName = "the hem swings out of the turn riding switch")]
        public void HemSwingsOutOfTheTurn(bool sw)
        {
            var r = Held();
            r.Switch = sw;
            r.LateralG = 1; // the turn pulls toward the heading's right (east at heading 0): its outside is west
            var view = View();
            Run(view, r, 1);
            var right = WorldRight(r);
            float outward = Hem(view).Average(f => Vector3.Dot(Tip(f).now - Tip(f).rest, -right));
            TestContext.WriteLine($"switch {sw}: the hem's tips moved {outward * 100:F1} cm to the outside");
            Assert.Greater(outward, 0.002f, "the hem leans out of the turn, not into it");
        }

        static Vector3 WorldRight(Rider r) =>
            World.WorldFrame.Dir(System.Math.Cos(r.Heading), -System.Math.Sin(r.Heading), 0).normalized;

        [Test]
        public void LandingJoltsTheCloth()
        {
            var r = Held();
            var view = View();
            Run(view, r, 1);
            // in the parent's frame (the chain's own), so the pose's dip is not counted, from where the ride hung it
            var before = view.Rig.Flaps.Select(Hang).ToArray();
            r.LandingShock = 0.6;
            float most = 0;
            for (float t = 0; t < 0.4f; t += Dt)
            {
                view.Update(r, Dt, false, false);
                for (int i = 0; i < before.Length; i++) most = Mathf.Max(most, Vector3.Distance(before[i], Hang(view.Rig.Flaps[i])));
            }
            TestContext.WriteLine($"the landing swung the cloth up to {most * 100:F1} cm");
            Assert.Greater(most, 0.005f, "the landing swung the cloth off its hang");
        }

        [Test]
        public void RebuildResetsChains()
        {
            var r = Held();
            r.LateralG = 1;
            var view = View();
            Run(view, r, 0.5f);
            Assert.True(Hem(view).Any(f => !AtRest(f)), "swinging before");
            view.SetLook(new RiderLook(HeadPiece.Beanie, HandPiece.Mitts, model: RiderModel.Original));
            Assert.True(view.Rig.Flaps.All(AtRest), "a new rig's chains at rest");
            view.Update(r, Dt, false, false);
            Assert.True(view.Rig.Flaps.All(AtRest), "and its first frame starts them there");
        }

        [Test]
        public void TeleportResets()
        {
            var r = Held();
            r.LateralG = 1;
            var view = View();
            Run(view, r, 0.5f);
            Assert.True(Hem(view).Any(f => !AtRest(f)));
            r.X += 200; // a respawn
            view.Update(r, Dt, false, false);
            Assert.True(view.Rig.Flaps.All(AtRest), "a jump of the drawn rider puts the cloth at rest");
            view.Update(r, Dt, false, false);
            Assert.True(Hem(view).Any(f => !AtRest(f)), "and it swings again from there");
        }

        [Test]
        public void FastFrameIsNoTeleport()
        {
            var r = Held();
            r.LateralG = 1;
            r.Vy = 70; r.Speed = 70;
            var view = View();
            Run(view, r, 0.5f);
            r.Y += 7; // a 0.1 s frame at 70 m/s: past 5 m, inside the frame's own travel
            view.Update(r, 0.1f, false, false);
            Assert.True(Hem(view).Any(f => !AtRest(f)), "a long frame at speed is no teleport");
        }

        [Test]
        public void FirstPersonSkips()
        {
            var r = Held();
            r.LateralG = 1;
            var view = View();
            view.FirstPerson = true;
            Run(view, r, 0.5f);
            Assert.True(Hem(view).Any(f => !AtRest(f)), "the hem, in view on the torso, swings");
            Assert.True(Cuffs(view).Any(f => !AtRest(f)), "and the cuffs");
            view.HelmetCam = true;
            Run(view, r, 0.5f);
            Assert.True(Hem(view).All(AtRest), "the helmet cam's hidden torso's hem is held at rest");
            Assert.True(Cuffs(view).Any(f => !AtRest(f)), "the cuffs, in view, swing");
            view.FirstPerson = view.HelmetCam = false;
            view.Update(r, Dt, false, false);
            Assert.Less(Hem(view).Max(Off), 0.01f, "leaving it, the hem starts from rest");
        }

        [TestCase(RiderModel.Original)]
        [TestCase(RiderModel.V4)]
        public void TheHoodHidesWithTheHeadAndRests(RiderModel model)
        {
            var r = Held();
            r.LateralG = 1;
            var view = View(new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, TopFit.Hoodie, BottomFit.Baggy, model: model));
            var hood = view.Rig.Flaps.Where(f => f.Parent == view.Rig[B.Spine2]).ToList();
            Assert.AreEqual(1, hood.Count, "one hood");
            Run(view, r, 0.5f);
            Assert.False(AtRest(hood[0]), "it swings in the chase view");
            view.FirstPerson = true;
            Run(view, r, 0.5f);
            Assert.True(AtRest(hood[0]), "and is held at rest in first person, where it is not seen");
        }

        [Test]
        public void GhostsRunNoSprings()
        {
            var r = Held();
            r.LateralG = 1;
            var view = View();
            view.Cloth = false;
            Run(view, r, 0.5f);
            Assert.True(view.Rig.Flaps.All(AtRest), "Cloth off leaves every chain at rest");
        }

        [TestCase(5, true, TestName = "a ghost near the camera swings its clothes")]
        [TestCase(40, false, TestName = "a ghost far from the camera runs no springs")]
        public void FarGhostsRunNoSprings(float distance, bool swings)
        {
            // the test scene's own Main Camera (0, 1, -10) is within ClothRange of the ghost: untagged while this one is main
            var others = GameObject.FindGameObjectsWithTag("MainCamera");
            foreach (var o in others) o.tag = "Untagged";
            var cam = new GameObject("cloth camera") { tag = "MainCamera" };
            made.Add(cam);
            cam.AddComponent<Camera>();
            cam.transform.position = World.WorldFrame.ToUnity(0, -distance, 0);
            var parent = new GameObject("ghost check");
            made.Add(parent);
            var ghost = new GhostRider(parent.transform, new PlaneGround(0));
            try
            {
                var s = new GhostSample { x = 0, y = 0, z = 0, h = 0, lg = 1, f = 1 };
                for (int i = 0; i < 30; i++) ghost.Show(s, Dt);
                Assert.AreEqual(swings, ghost.View.Cloth);
                Assert.AreEqual(swings, ghost.View.Rig.Flaps.Any(f => !AtRest(f)));
            }
            finally
            {
                ghost.Destroy();
                foreach (var o in others) if (o != null) o.tag = "MainCamera";
            }
        }

        [Test]
        public void CrashFreezesAndTheGetUpSettles()
        {
            var r = Held();
            r.LateralG = 1;
            var view = View();
            view.Tumble.random = new System.Random(3).NextDouble;
            Run(view, r, 0.5f);
            var frozen = view.Rig.Flaps.Select(f => f.Segment(1).localRotation).ToArray();
            r.Crash(1.3);
            Run(view, r, 0.3f);
            Assert.True(view.Tumble.active, "tumbling");
            for (int i = 0; i < frozen.Length; i++)
                Assert.AreEqual(0, Quaternion.Angle(frozen[i], view.Rig.Flaps[i].Segment(1).localRotation), 1e-3f, "frozen in the tumble");
            var tips = view.Rig.Flaps.Select(f => f.Parent.InverseTransformPoint(Tip(f).now)).ToArray();
            r.Crashed = 0; r.LateralG = 0;
            view.Update(r, Dt, false, false);
            Assert.False(view.Tumble.active, "up");
            for (int i = 0; i < tips.Length; i++)
            {
                var f = view.Rig.Flaps[i];
                Assert.Less(Vector3.Distance(tips[i], f.Parent.InverseTransformPoint(Tip(f).now)), 0.01f,
                    "the get-up settles from the frozen hang, no whip");
            }
        }
    }
}
