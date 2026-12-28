using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;
using Rider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The collar bones: each shoulder rises with its raised arm and draws back with a hand behind the back, on its own side
    /// only, with no jump anywhere in an arm's swing, the arm's direction kept and an IK hand still on its place; the clothes
    /// hang on them; and through the shipped RiderView they go with the arms riding, on foot, on skis and through a crash.
    /// </summary>
    public sealed class RiderShouldersTests
    {
        const float Dt = 1 / 60f;
        static readonly B[] Arm = { B.LeftArm, B.RightArm }, Hand = { B.LeftHand, B.RightHand },
            Shoulder = { B.LeftShoulder, B.RightShoulder };
        readonly List<Object> made = new List<Object>();
        readonly List<RiderRig> rigs = new List<RiderRig>();

        [TearDown]
        public void TearDown()
        {
            foreach (var r in rigs) r.Destroy();
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            rigs.Clear();
            made.Clear();
        }

        RiderRig Rig(RiderModel model = RiderModel.Original)
        {
            var root = new GameObject("shoulder check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, Discipline.Board, RiderLook.Default.WithModel(model));
            rigs.Add(rig);
            // a leaning, twisted chest: the shoulders are measured in it, not in the world
            rig[B.Spine2].localRotation = Quaternion.Euler(25, 40, 10);
            return rig;
        }

        /// <summary>an arm's root in the chest's frame as the body was made (m), the place it had without collar bones</summary>
        static Vector3 Bind(int side) => new Vector3(side == 0 ? -0.19f : 0.19f, 0.13f, 0);

        /// <summary>an arm pointed along `way` in the chest's frame, and how far that moves its root there (m) from the bind pose</summary>
        static Vector3 Moved(RiderRig rig, int side, Vector3 way)
        {
            var chest = rig[B.Spine2];
            var arm = rig[Arm[side]];
            arm.rotation = chest.rotation * Quaternion.FromToRotation(Vector3.down, way);
            rig.CarryShoulder(side);
            Assert.Less(Vector3.Angle(chest.TransformDirection(way), -arm.up), 0.1f, "the arm still points where it did");
            return chest.InverseTransformPoint(arm.position) - Bind(side);
        }

        [Test]
        public void EachShoulderGoesUpAndBackWithItsArm([Values(0, 1)] int side)
        {
            var rig = Rig();
            float outward = side == 0 ? -1 : 1;
            Assert.Less(Moved(rig, side, Vector3.down).magnitude, 1e-4f, "a hanging arm leaves its shoulder where the body was made");
            var raised = Moved(rig, side, new Vector3(outward, 1, 0).normalized);
            var behind = Moved(rig, side, new Vector3(outward * 0.3f, -0.6f, -0.75f).normalized);
            var other = rig[Shoulder[1 - side]].localRotation;
            TestContext.WriteLine($"side {side}: raised {raised * 100:F1} cm, behind the back {behind * 100:F1} cm");
            Assert.That(raised.y, Is.InRange(0.03f, 0.1f), "up with a raised arm");
            Assert.That(-behind.z, Is.InRange(0.02f, 0.05f), "back with the hand behind the back, up to the 5 cm a shoulder blade draws");
            Assert.Greater(Moved(rig, side, Vector3.forward).z, 0.01f, "and forward with a reach ahead");
            Assert.AreEqual(Quaternion.identity, other, "the other shoulder stays");
        }

        [Test]
        public void NoJumpAnywhereInAnArmsSwing()
        {
            var rig = Rig();
            float most = 0;
            for (int turn = 0; turn < 360; turn += 15) // every way up from hanging, to just short of straight up
            {
                var axis = Quaternion.AngleAxis(turn, Vector3.up) * Vector3.right;
                Vector3? last = null;
                for (int up = 0; up <= 175; up++)
                {
                    var at = Moved(rig, 1, Quaternion.AngleAxis(up, axis) * Vector3.down);
                    if (last is Vector3 l) most = Mathf.Max(most, Vector3.Distance(l, at));
                    last = at;
                }
            }
            TestContext.WriteLine($"the most a shoulder moves in a degree of its arm: {most * 1000:F2} mm");
            Assert.Less(most, 0.002f);
        }

        [Test]
        public void AnIkHandIsStillOnItsPlace([Values(0, 1)] int side)
        {
            var rig = Rig();
            var chest = rig[B.Spine2];
            float x = side == 0 ? -1 : 1;
            var places = new[] { new Vector3(x * 0.5f, 0.45f, 0), new Vector3(x * 0.1f, -0.2f, -0.25f), new Vector3(x * 0.2f, 0, 0.4f) };
            foreach (var at in places)
            {
                var target = chest.TransformPoint(at);
                rig.ReachArm(side, target, chest.TransformDirection(new Vector3(x, -0.2f, -0.4f)).normalized);
                Assert.Less(Vector3.Distance(rig[Hand[side]].position, target), 0.001f, $"the hand at {at}");
                var was = rig[Arm[side]].position;
                rig.CarryShoulder(side);
                Assert.Less(Vector3.Distance(rig[Arm[side]].position, was), 0.002f, $"the shoulder where the arm to {at} has it");
            }
        }

        [Test]
        public void TheClothesHangOnThem([Values] RiderModel model)
        {
            var rig = Rig(model);
            // the code-built body's shoulders are the tops of its sleeves; the model's, the jacket's yoke, near and far
            foreach (var part in model == RiderModel.Original ? new[] { "body limbs" } : new[] { "body core", "body far" })
            {
                var r = rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(p => p.name == part);
                var w = r.sharedMesh.boneWeights;
                foreach (var b in Shoulder)
                {
                    int at = Array.IndexOf(r.bones, rig[b]);
                    int on = w.Count(v => (v.boneIndex0 == at && v.weight0 > 0.3f) || (v.boneIndex1 == at && v.weight1 > 0.3f));
                    TestContext.WriteLine($"{model} {part}: {on} vertices on {b}");
                    Assert.Greater(on, 0, $"{part} on {b}");
                }
            }
        }

        [Test]
        public void TheYokeFillsInUnderARaisedArm()
        {
            var rig = Rig(RiderModel.V4);
            // how far the highest of the bones between the shoulder and its arm stands over the joint, along the collar bone's up
            float Over(float out_)
            {
                Moved(rig, 1, Quaternion.AngleAxis(out_, Vector3.forward) * Vector3.down);
                rig.FinishPose();
                var arm = rig[B.RightArm];
                var up = rig[B.RightShoulder].up;
                return Enumerable.Range(1, 3).Max(k => Vector3.Dot(arm.Find($"RightArm {k}").position - arm.position, up));
            }
            Assert.Less(Over(0), 1e-4f, "none on a hanging arm: the coat hangs as it was cut");
            Assert.Less(Over(25), 1e-4f, "nor on the ride's");
            Assert.That(Over(110), Is.InRange(0.02f, 0.031f), "up beside a raised sleeve");
        }

        RiderView View(RiderModel model)
        {
            var root = new GameObject("shoulders ridden");
            made.Add(root);
            var view = new RiderView(root.transform) { Ground = new PlaneGround(0) };
            view.SetLook(RiderLook.Default.WithModel(model));
            view.Tumble.random = new System.Random(7).NextDouble;
            return view;
        }

        static Rider On(Discipline gear = Discipline.Board)
        {
            var r = new Rider(new PlaneGround(0), null) { Discipline = gear };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            return r;
        }

        /// <summary>both shoulders drawn where the arms drawn have them: nothing turned an arm and left its shoulder</summary>
        static void WithTheArms(RiderView view, string when)
        {
            var drawn = Array.ConvertAll(Shoulder, b => view.Rig[b].localRotation);
            view.Rig.CarryShoulders();
            for (int i = 0; i < 2; i++)
                Assert.Less(Quaternion.Angle(drawn[i], view.Rig[Shoulder[i]].localRotation), 1f, $"{Shoulder[i]} {when}");
        }

        [TestCase(1, 4, false, TestName = "the shoulders draw back with the hands behind the back")]
        [TestCase(0, 19, true, TestName = "the shoulders rise with the arms out wide")]
        public void Ridden(double x, double speed, bool wide)
        {
            var r = On();
            r.Reset(x, 0, 0);
            r.Vy = speed; r.Speed = speed;
            var view = View(RiderModel.V4);
            for (int i = 0; i < 240; i++)
            {
                r.Y += r.Vy * Dt;
                view.Update(r, Dt, false, false);
                WithTheArms(view, $"at frame {i}");
            }
            Assert.AreEqual(wide ? Carriage.Wide : Carriage.Back, view.ArmsCarriage, "the carriage this place draws");
            for (int a = 0; a < 2; a++)
            {
                var off = view.Rig[B.Spine2].InverseTransformPoint(view.Rig[Arm[a]].position) - Bind(a);
                TestContext.WriteLine($"{view.ArmsCarriage} arm {a}: shoulder moved {off * 100:F1} cm");
                Assert.Greater(wide ? off.y : -off.z, 0.01f, wide ? "up" : "back");
            }
        }

        [Test]
        public void OnFootAndOnSkis([Values(Discipline.Board, Discipline.Ski)] Discipline gear)
        {
            var r = On(gear);
            var view = View(RiderModel.V4);
            r.StrapState = StrapState.Off;
            for (int i = 0; i <= 40; i++) // unstrapping, his hand on its way to the gear, not only once it holds it
            {
                r.StrapT = i / 40.0 * Tuning.UnstrapTime;
                view.Update(r, Dt, false, false);
                WithTheArms(view, $"{r.FootU:P0} out of the {gear}'s bindings");
            }
            r.StrapState = StrapState.None;
            r.IsOnFoot = true;
            for (int i = 0; i < 180; i++) view.Update(r, Dt, false, false);
            WithTheArms(view, $"on foot with the {gear}");
            r.IsOnFoot = false;
            r.Vy = 8; r.Speed = 8;
            for (int i = 0; i < 180; i++) view.Update(r, Dt, i > 90, false);
            WithTheArms(view, $"riding the {gear} in a tuck");
        }

        [Test]
        public void FoldedOverTheBoard()
        {
            var r = On();
            var view = View(RiderModel.V4);
            r.Vy = 12; r.Speed = 12;
            var input = new Sim.Input { Steer = -1 };
            for (int i = 0; i < 60; i++) // a hard heelside: his weight goes back, so his back folds to bring it over the board
            {
                input.Squat = i > 15;
                r.Update(Dt, input);
                view.Update(r, Dt, false, false);
                WithTheArms(view, $"{i} frames into a hard heelside");
            }
        }

        [Test]
        public void ThroughACrash()
        {
            float most = 0;
            foreach (double speed in new[] { 8.0, 15, 25 }) // not every fall throws his arms up
            {
                var r = On();
                var view = View(RiderModel.V4);
                r.Vy = speed;
                var input = new Sim.Input();
                r.Crash(1.3);
                int down = 0;
                float fall = 0;
                for (int i = 0; i < 600 && (down == 0 || view.Tumble.active); i++)
                {
                    r.Update(Dt, input);
                    view.Update(r, Dt, false, false);
                    if (!view.Tumble.active) continue;
                    down++;
                    WithTheArms(view, $"at {speed} m/s, {down} frames into the tumble");
                    foreach (var b in Shoulder) fall = Mathf.Max(fall, Quaternion.Angle(Quaternion.identity, view.Rig[b].localRotation));
                }
                TestContext.WriteLine($"{speed} m/s: {down} frames down, a shoulder up to {fall:F0} deg from rest");
                Assert.Greater(down, 20, "he tumbled");
                most = Mathf.Max(most, fall);
            }
            Assert.Greater(most, 5, "his arms took the shoulders with them");
        }
    }
}
