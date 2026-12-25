using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The snowboarder's arm carriages through the shipped RiderView: the T flat out, hands behind the back on a calm
    /// glide and in a straight tuck, hands and elbows clear of the modelled jacket, low cruising, raised on a charge; two
    /// raises in a row and the two arms differ; the same ride draws the same; the arm's IK keeps the pose's elbow hinge;
    /// toeside and heelside share the raise between the arms the other way; a raise overshoots a little, at any frame rate.
    /// </summary>
    public sealed class RiderArmsTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View(string model = null)
        {
            var root = new GameObject("arms check");
            made.Add(root);
            var view = new RiderView(root.transform);
            if (model != null) view.SetLook(RiderLook.FromOutfit(new Dictionary<string, object> { ["model"] = model }));
            return view;
        }

        /// <summary>a rider on a flat plane at `speed` along +y from x, the sim not stepped: only the view and the place move</summary>
        static Rider Held(double speed, double x = 0)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(x, 0, 0);
            r.Vy = speed; r.Speed = speed;
            return r;
        }

        static void Ride(Rider r, RiderView view, float seconds, bool tuck = false)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                r.Y += r.Vy * Dt;
                view.Update(r, Dt, tuck, false);
            }
        }

        /// <summary>an upper arm's angle off straight down (deg), as drawn</summary>
        static float Out(RiderView view, int arm)
        {
            B up = arm == ArmCarriage.Left ? B.LeftArm : B.RightArm, fore = arm == ArmCarriage.Left ? B.LeftForeArm : B.RightForeArm;
            return Vector3.Angle(view.Rig[fore].position - view.Rig[up].position, -view.Group.up);
        }

        /// <summary>how far a hand sits behind the chest bone (m; three.js +z is back, Unity's local -z)</summary>
        static float Behind(RiderView view, int arm) =>
            -view.Rig[B.Spine2].InverseTransformPoint(view.Rig[arm == ArmCarriage.Left ? B.LeftHand : B.RightHand].position).z;

        [Test]
        public void TheTFlatOutStraight()
        {
            var r = Held(19);
            var view = View();
            Ride(r, view, 2);
            TestContext.WriteLine($"19 m/s: {view.ArmsCarriage}, upper arms {Out(view, 0):F0} and {Out(view, 1):F0} deg off down");
            Assert.AreEqual(Carriage.Wide, view.ArmsCarriage);
            Assert.Greater(Mathf.Min(Out(view, 0), Out(view, 1)), 60, "both arms out wide");
        }

        [Test]
        public void LowWhileCruisingAndRaisedOnACharge()
        {
            var r = Held(9);
            var view = View();
            Ride(r, view, 2);
            Assert.AreEqual(Carriage.Low, view.ArmsCarriage);
            Assert.Less(Mathf.Max(Out(view, 0), Out(view, 1)), 30, "low at the sides");
            r.JumpCharge = 1;
            Ride(r, view, 1);
            Assert.Greater(view.ArmsUp, 0.55f, "out for balance before a takeoff, as far as this raise reaches");
        }

        /// <summary>both upper arms' angles 0.3 s into a raise by a charge, after a calm second</summary>
        static Vector2 Raise(Rider r, RiderView view)
        {
            r.JumpCharge = 0;
            Ride(r, view, 1.5f);
            r.JumpCharge = 1;
            Ride(r, view, 0.3f);
            return new Vector2(Out(view, 0), Out(view, 1));
        }

        [Test]
        public void TwoRaisesInARowDiffer()
        {
            var r = Held(9);
            var view = View();
            Vector2 a = Raise(r, view), b = Raise(r, view);
            TestContext.WriteLine($"raise 1: {a.x:F1} / {a.y:F1} deg, raise 2: {b.x:F1} / {b.y:F1} deg");
            Assert.Greater((a - b).magnitude, 1, "the second raise is not the first");
            Assert.Greater(Mathf.Abs(a.x - a.y), 1, "the two arms are not mirrored");
        }

        [Test]
        public void TheSameRideDrawsTheSameArms()
        {
            Vector2 Run()
            {
                var r = Held(9);
                var view = View();
                Raise(r, view);
                return Raise(r, view);
            }
            Vector2 a = Run(), b = Run();
            Assert.Less((a - b).magnitude, 1e-3f);
        }
        /// <summary>
        /// the gap (m) from a bone's joint to the nearest of the modelled jacket's posed vertices, negative when the joint is
        /// on the inside of that vertex's surface
        /// </summary>
        static float ClearOfTheJacket(RiderView view, B bone)
        {
            var core = view.Rig.body.Find("body core").GetComponent<SkinnedMeshRenderer>();
            var baked = new Mesh();
            core.BakeMesh(baked, true);
            var pos = baked.vertices;
            var nrm = baked.normals;
            var toWorld = core.transform.localToWorldMatrix;
            var hand = view.Rig[bone].position;
            float best = float.MaxValue, side = 1;
            foreach (int i in new HashSet<int>(baked.GetTriangles((int)RiderRig.M.Jacket)))
            {
                var v = toWorld.MultiplyPoint3x4(pos[i]);
                float d = Vector3.Distance(v, hand);
                if (d >= best) continue;
                best = d;
                side = Mathf.Sign(Vector3.Dot(toWorld.MultiplyVector(nrm[i]), hand - v));
            }
            Object.DestroyImmediate(baked);
            return side * best;
        }

        [TestCase(4, 1, false, TestName = "hands behind the back on a glide, clear of the jacket")]
        [TestCase(20, 2, true, TestName = "hands behind the back in a straight tuck, clear of the jacket")]
        public void HandsBehindTheBackClearOfTheJacket(double speed, double x, bool tuck)
        {
            var r = Held(speed, x);
            var view = View("v4");
            Ride(r, view, 4, tuck);
            Assert.AreEqual(Carriage.Back, view.ArmsCarriage, "this place draws the hands behind the back");
            var spine = view.Rig[B.Spine];
            for (int a = 0; a < 2; a++)
            {
                B up = a == ArmCarriage.Left ? B.LeftArm : B.RightArm, lo = a == ArmCarriage.Left ? B.LeftForeArm : B.RightForeArm;
                B hand = a == ArmCarriage.Left ? B.LeftHand : B.RightHand;
                float clear = ClearOfTheJacket(view, hand);
                // the elbow against the torso's section in the lower back's frame (tools/rider_model/cloth_cut.py TORSO_KEYS
                // at the chest: 0.226 m half width, 0.166 m behind); over 1 is outside it
                var e = spine.InverseTransformPoint(view.Rig[lo].position);
                float elbow = Mathf.Sqrt(e.x * e.x / (0.226f * 0.226f) + e.z * e.z / (0.166f * 0.166f));
                TestContext.WriteLine($"arm {a}: {view.ArmCarriageOf(a)}, raised {view.ArmsUp:F2}, in the lower back's frame shoulder " +
                    $"{spine.InverseTransformPoint(view.Rig[up].position)}, elbow {spine.InverseTransformPoint(view.Rig[lo].position)}, " +
                    $"hand {spine.InverseTransformPoint(view.Rig[hand].position)}, hand {clear:F3} m off the jacket, " +
                    $"elbow {elbow:F2} of the torso's section out");
                Assert.AreEqual(Carriage.Back, view.ArmCarriageOf(a), "both hands");
                Assert.Greater(Behind(view, a), 0.1f, "behind the back");
                Assert.Greater(clear, 0.02f, "the hand outside the jacket, not in it");
                Assert.Greater(elbow, 1.2f, "the elbow out beside the body, not in the jacket's side");
                var q = view.Rig[up].localRotation;
                float turned = Mathf.Abs(Mathf.DeltaAngle(0, 2 * Mathf.Atan2(q.y, q.w) * Mathf.Rad2Deg));
                Assert.Less(turned, 45, "the sleeve is not wrung out of the armpit");
            }
        }

        /// <summary>the rear arm's raise over the lead's after `seconds` held on `lean` (rad) at 9 m/s, from a fresh view</summary>
        float RearOverLead(float lean)
        {
            var r = Held(9, 3);
            r.Lean = r.LeanTarget = lean;
            r.Edge = r.EdgeTarget = Mathf.Sign(lean);
            var view = View();
            Ride(r, view, 1.5f);
            TestContext.WriteLine($"lean {lean}: lead {view.ArmUpOf(ArmCarriage.Left):F3}, rear {view.ArmUpOf(ArmCarriage.Right):F3}");
            return view.ArmUpOf(ArmCarriage.Right) / Mathf.Max(1e-3f, view.ArmUpOf(ArmCarriage.Left));
        }

        [Test]
        public void ToesideTheLeadHandLeadsAndHeelsideTheRearOne()
        {
            // the same place draws the same reach for each arm, so only the edge's share differs between the two rides
            float toe = RearOverLead(0.5f), heel = RearOverLead(-0.5f);
            Assert.Greater(heel, toe * 1.3f, "the rear arm rises more heelside than toeside, against the lead");
        }

        [Test]
        public void ARaiseOvershootsALittleAndSettlesTheSameAtAnyFrameRate()
        {
            // the peak comes about 0.48 s in at lag 0.22 s (pi over the damped frequency)
            float Run(float dt, float until, out float most)
            {
                var f = new Follow();
                most = 0;
                for (int i = 0, n = Mathf.RoundToInt(until / dt); i < n; i++) { f.Bouncy(1, 0.22f, 0.7f, dt); most = Mathf.Max(most, f.x); }
                return f.x;
            }
            float at60 = Run(1 / 60f, 0.25f, out _), at144 = Run(1 / 144f, 0.25f, out _), settled = Run(1 / 60f, 3, out float most);
            Assert.That(most, Is.InRange(1.01f, 1.1f), "a little past the target, not a wobble");
            Assert.AreEqual(at60, at144, 1e-3f, "the same at 60 and 144 fps");
            Assert.AreEqual(1, settled, 1e-3f, "settled");
            var a = new Follow(); var b = new Follow();
            for (int i = 0; i < 30; i++) { a.Bouncy(1, 0.22f, 1, Dt); b.Spring(1, 0.22f, Dt); }
            Assert.AreEqual(b.x, a.x, 1e-6f, "damping 1 is the plain spring");
        }

        [Test]
        public void ArmIKKeepsThePosesElbowHinge()
        {
            var view = View();
            Ride(Held(9), view, 1);
            Transform up = view.Rig[B.LeftArm], lo = view.Rig[B.LeftForeArm], hand = view.Rig[B.LeftHand];
            Quaternion upQ = up.rotation, loQ = lo.rotation;
            var target = hand.position;
            var pole = lo.position - (up.position + hand.position) / 2;
            RiderIK.TwoBoneArm(up, lo, hand, target, pole);
            TestContext.WriteLine($"arm solve: upper {Quaternion.Angle(upQ, up.rotation):F2} deg, " +
                $"forearm {Quaternion.Angle(loQ, lo.rotation):F2} deg off FK");
            Assert.Less(Quaternion.Angle(upQ, up.rotation), 1, "the arm's solve to FK's own hand is FK");
            Assert.Less(Quaternion.Angle(loQ, lo.rotation), 1);
            RiderIK.TwoBone(up, lo, hand, target, pole);
            Assert.Greater(Quaternion.Angle(upQ, up.rotation), 90, "the leg's solve turns an arm half round");
        }
    }
}
