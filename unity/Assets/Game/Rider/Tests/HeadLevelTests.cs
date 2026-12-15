using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The head held near level, through the shipped RiderView: in a hard carve on the 15 degree groomed plane the head's
    /// roll from the horizon, read off the head bone, is well under the lean, within the neck's reach; a straight run's
    /// landing keeps it level.
    /// </summary>
    public sealed class HeadLevelTests
    {
        const double Dt = 1 / 60.0;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("head check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        /// <summary>the head's roll from the horizon about its own look axis (deg, unsigned)</summary>
        static float HeadRoll(RiderView view)
        {
            var head = view.Rig[B.Head];
            var fwd = head.rotation * Vector3.forward;
            var level = Vector3.Cross(Vector3.up, fwd).normalized;
            return Mathf.Abs(Vector3.SignedAngle(head.rotation * Vector3.right, level, fwd));
        }

        static Rider OnThePlane(double deg, double v)
        {
            var ground = new PlaneGround(deg);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = v;
            r.Z = ground.groundHeight(r.X, r.Y);
            r.Vz = -Math.Tan(deg * Math.PI / 180) * v;
            return r;
        }

        static void Step(Rider r, RiderView view, Sim.Input input)
        {
            r.Update(Dt, input);
            r.ApplyRenderPose();
            view.Update(r, (float)Dt, false, false);
            r.RestoreSimPose();
        }

        [TestCase(1.0, TestName = "toeside hard carve: the head stays near level")]
        [TestCase(-1.0, TestName = "heelside hard carve: the head stays near level")]
        public void CarveHoldsHeadNearLevel(double steer)
        {
            var r = OnThePlane(15, 15);
            var view = View();
            var input = new Sim.Input { Steer = steer };
            int measured = 0;
            for (int i = 0; i < 90; i++)
            {
                input.Squat = i * Dt >= 0.25;
                Step(r, view, input);
                float lean = Mathf.Abs(view.LeanAngle) * Mathf.Rad2Deg;
                if (r.Crashed > 0 || lean < 45 || i < 40) continue;
                measured++;
                float roll = HeadRoll(view);
                Assert.LessOrEqual(Mathf.Abs(view.HeadLevelAngle) * Mathf.Rad2Deg, 30.01f, "within the neck's reach");
                Assert.Less(roll, lean - 15, $"frame {i}: the head's roll {roll:F0} deg against a {lean:F0} deg lean");
            }
            Assert.Greater(measured, 5, "the carve laid over 45 degrees");
        }

        [Test]
        public void LandingKeepsHeadLevel()
        {
            var r = OnThePlane(0, 8);
            var view = View();
            var input = new Sim.Input();
            for (int i = 0; i < 30; i++) Step(r, view, input);
            // the land pose bends the torso forward (as TS), which a side-on head sees as roll; the head takes back
            // 0.75 of it, so a quarter is left once the 0.08 s lag has settled
            r.LandingShock = 0.8;
            for (int i = 0; i < 60; i++)
            {
                view.Update(r, (float)Dt, false, false);
                if (i < 30) continue;
                float left = HeadRoll(view), posed = left + Mathf.Abs(view.HeadLevelAngle) * Mathf.Rad2Deg;
                Assert.Greater(posed, 5, $"frame {i}: the land pose rolls the head, or this checks nothing");
                Assert.LessOrEqual(left, 0.25f * posed + 1, $"frame {i}: {left:F1} of {posed:F1} deg left");
            }
        }
    }
}
