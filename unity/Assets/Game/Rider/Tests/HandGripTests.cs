using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;
using Rider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The rider on foot with his gear, through the shipped RiderView: the edge he carries it by is in the crook of his
    /// fingers with the board between them and his palm, the wrist bends no further than a wrist does, the sleeve is not
    /// wrung at the shoulder, the hand opens to it and is a fist again on the board.
    /// </summary>
    public sealed class HandGripTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        (Rider rider, RiderView view) OnFoot(string model, Discipline gear = Discipline.Board)
        {
            var root = new GameObject("grip check");
            made.Add(root);
            var view = new RiderView(root.transform) { Ground = new PlaneGround(0) };
            view.SetLook(RiderLook.FromOutfit(new Dictionary<string, object> { ["model"] = model }));
            var r = new Rider(new PlaneGround(0), null) { Discipline = gear };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.IsOnFoot = true;
            Settle(r, view);
            return (r, view);
        }

        static void Settle(Rider r, RiderView view)
        {
            for (int i = 0; i < 180; i++) view.Update(r, Dt, false, false);
        }

        /// <summary>the turn of a bone about its own length from its parent (deg)</summary>
        static float Turned(Transform bone) =>
            Mathf.Abs(Mathf.DeltaAngle(0, 2 * Mathf.Atan2(bone.localRotation.y, bone.localRotation.w) * Mathf.Rad2Deg));

        static void Holds(RiderView view, Grip grip, string what)
        {
            var hand = view.Rig[B.RightHand];
            var edge = hand.InverseTransformPoint(view.Rig.board.TransformPoint(grip.Edge));
            float palm = Vector3.Angle(view.Rig.board.TransformDirection(grip.Palm), -hand.right);
            float bend = Vector3.Angle(hand.up, view.Rig[B.RightForeArm].up);
            float shoulder = Turned(view.Rig[B.RightArm]);
            TestContext.WriteLine($"{what}: edge at {edge:F3} in the hand, palm {palm:F0} deg off, wrist bent {bend:F0}, shoulder turned {shoulder:F0}");
            Assert.Less(Mathf.Abs(edge.x), 0.035f, "the edge is at the palm's face, not off the hand");
            Assert.That(edge.y, Is.InRange(-0.12f, -0.06f), "and across the fingers, not at the wrist or past the tips");
            Assert.Less(palm, 25, "the palm is on the face it holds");
            Assert.LessOrEqual(bend, 65.5f, "a wrist bends no further");
            Assert.Less(shoulder, 60, "the sleeve is not wrung out of the armpit");
        }

        [Test]
        public void TheHandIsOnTheBoardsEdge([Values("original", "v4")] string model)
        {
            var (r, view) = OnFoot(model);
            Holds(view, GearCarry.Board.RightGrip, "standing");
            Assert.AreEqual(1, view.Rig.HandOpen[1], "the hand is open round it");
            Assert.AreEqual(0, view.Rig.HandOpen[0], "the free hand is not");
            r.Sprinting = true;
            Settle(r, view);
            Holds(view, GearCarry.ShoulderGrip, "sprinting");
            r.Sprinting = false;
            r.Crawling = true;
            Settle(r, view);
            Holds(view, GearCarry.Board.RightGrip, "scrambling");
        }

        [Test]
        public void AndOnTheSkis()
        {
            var (_, view) = OnFoot("v4", Discipline.Ski);
            Holds(view, GearCarry.Ski.RightGrip, "skis");
        }

        [Test]
        public void TheGripIsOnTheGlovesAndTheMittsAndLetsGoOnTheBoard([Values("gloves", "mitts")] string hands)
        {
            var (r, view) = OnFoot("v4");
            view.SetLook(RiderLook.FromOutfit(new Dictionary<string, object> { ["model"] = "v4", ["hands"] = hands }));
            view.Update(r, Dt, false, false);
            var limbs = view.Rig.body.Find("body limbs").GetComponent<SkinnedMeshRenderer>();
            int grip = limbs.sharedMesh.GetBlendShapeIndex("Grip_R");
            Assert.GreaterOrEqual(grip, 0, "the open hand's key");
            Assert.AreEqual(100, limbs.GetBlendShapeWeight(grip), 0.1f);
            r.IsOnFoot = false;
            Settle(r, view);
            Assert.AreEqual(0, limbs.GetBlendShapeWeight(grip), 0.1f, "a fist again");
            Assert.AreEqual(0, Quaternion.Angle(Quaternion.identity, view.Rig[B.RightHand].localRotation), 0.01f, "straight on the arm again");
        }
    }
}
