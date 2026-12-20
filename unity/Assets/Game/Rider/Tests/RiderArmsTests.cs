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
    /// glide, low cruising, raised on a charge; two raises in a row and the two arms differ; the same ride draws the same.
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

        RiderView View()
        {
            var root = new GameObject("arms check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        /// <summary>a rider on a flat plane at `speed` straight along +y, the sim not stepped: only the view and the place move</summary>
        static Rider Held(double speed)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = speed; r.Speed = speed;
            return r;
        }

        static void Ride(Rider r, RiderView view, float seconds)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                r.Y += r.Vy * Dt;
                view.Update(r, Dt, false, false);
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
        public void HandsBehindTheBackOnACalmGlide()
        {
            var r = Held(4);
            var view = View();
            Ride(r, view, 3);
            Assert.AreEqual(Carriage.Back, view.ArmsCarriage);
            int back = 0;
            for (int a = 0; a < 2; a++)
            {
                float behind = Behind(view, a);
                TestContext.WriteLine($"arm {a}: heading {view.ArmCarriageOf(a)}, hand {behind:F2} m behind the chest bone");
                if (view.ArmCarriageOf(a) != Carriage.Back) continue;
                back++;
                Assert.Greater(behind, 0.17f, "the hand behind the back, clear of the jacket");
            }
            Assert.Greater(back, 0, "at least one hand behind the back");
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
            Assert.Greater(view.ArmsUp, 0.9f, "out for balance before a takeoff");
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
    }
}
