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
    /// Skating one-footed as drawn, regular, goofy, switch and both: the planted boot against the snow, the weight, the hand at
    /// the strap and the boot on the board in a glide, all on the bones after the whole pose
    /// </summary>
    public sealed class RiderSkateTests
    {
        const double Dt = 1 / 60.0;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        sealed class Run
        {
            public readonly Rider R;
            public readonly RiderView View;
            public readonly Sim.Input In = new Sim.Input();
            /// <summary>the foot that is out: 0 the left, 1 the right</summary>
            public readonly int Back;

            public Run(Transform root, bool goofy, bool ridesSwitch, double speed)
            {
                var g = new PlaneGround(0);
                R = new Rider(g, null) { SkateTune = SkateTune.Real, JumpMode = JumpMode.Real, Goofy = goofy };
                R.Surface.Groomed = 1;
                R.Reset(0, 0, 0);
                R.Switch = ridesSwitch;
                R.Vy = R.Speed = speed;
                View = new RiderView(root) { Ground = g };
                Back = goofy != ridesSwitch ? 0 : 1;
            }

            public Run Ride(double seconds, Action each = null)
            {
                for (int n = (int)Math.Round(seconds / Dt); n > 0; n--)
                {
                    R.Update(Dt, In);
                    R.ApplyRenderPose();
                    View.Update(R, (float)Dt, false, false);
                    R.RestoreSimPose();
                    each?.Invoke();
                }
                return this;
            }

            public Vector3 Foot(int foot) => View.Rig[RiderIK.Foot[foot]].position;
            public Vector3 Binding(int foot) => (foot == 0 ? View.Rig.ankleL : View.Rig.ankleR).position;
            public float Off(int foot) => Vector3.Distance(Foot(foot), Binding(foot));
            /// <summary>a spot in the board's frame: x to its toe edge, y up, z along it toward the rig's nose</summary>
            public Vector3 OnBoard(Vector3 p) => View.Rig.board.InverseTransformPoint(p);
        }

        Run Go(bool goofy = false, bool ridesSwitch = false, double speed = 0)
        {
            var root = new GameObject("skate check");
            made.Add(root);
            return new Run(root.transform, goofy, ridesSwitch, speed);
        }

        [Test]
        public void ThePlantedBootStaysPutWhileTheBoardRunsPast([Values] bool goofy, [Values] bool ridesSwitch,
            [Values(1.5, 4.5)] double speed)
        {
            var q = Go(goofy, ridesSwitch, speed);
            q.In.Skate = true;
            Vector3 foot = default, board = default;
            float slip = 0, ran = 0;
            int plants = 0;
            q.Ride(6, () =>
            {
                Assert.That(q.Off(1 - q.Back), Is.LessThan(0.01f), "the front boot stays in its binding");
                var s = q.View.Stride;
                if (s.Landed) { foot = q.Foot(q.Back); board = q.View.Rig.board.position; plants++; }
                else if (s.Planted)
                {
                    var d = q.Foot(q.Back) - foot; d.y = 0;
                    slip = Mathf.Max(slip, d.magnitude);
                    ran = Mathf.Max(ran, Vector3.Distance(q.View.Rig.board.position, board));
                    Assert.That(q.OnBoard(q.Foot(q.Back)).x, Is.LessThan(-0.17f), "out past the heel edge");
                    Assert.That(q.View.FootGap, Is.LessThan(0.02f), "the leg reaches");
                }
            });
            TestContext.WriteLine($"{plants} plants, ankle moved {slip * 100:F1} cm at most as the board ran {ran * 100:F0} cm");
            Assert.That(plants, Is.GreaterThan(5));
            Assert.That(ran, Is.GreaterThan(0.25f));
            Assert.That(slip, Is.LessThan(0.03f), "the ankle rolls over a boot that does not slide");
        }

        [Test]
        public void HisWeightIsOnTheFrontFootBeforeTheBackOneLeaves([Values] bool goofy, [Values] bool ridesSwitch)
        {
            var q = Go(goofy, ridesSwitch);
            q.In.Skate = true;
            float hips = float.NaN, hand = 9, shin = 0;
            q.Ride(0.7, () =>
            {
                var strap = q.Binding(q.Back);
                var fist = q.View.Rig[q.Back == 0 ? B.LeftHand : B.RightHand].position;
                if (q.R.Skate == SkateState.Unclip && q.Off(q.Back) < 0.02f && Vector3.Distance(fist, strap) < hand)
                {
                    hand = Vector3.Distance(fist, strap);
                    Vector3 knee = q.View.Rig[RiderIK.Leg[q.Back]].position, leg = strap - knee;
                    shin = Vector3.Distance(fist, knee + leg * Mathf.Clamp01(Vector3.Dot(fist - knee, leg) / leg.sqrMagnitude));
                }
                if (float.IsNaN(hips) && q.Off(q.Back) > 0.02f)
                    hips = Mathf.Abs(q.OnBoard(q.View.Rig[B.Hips].position).z - q.OnBoard(q.Binding(1 - q.Back)).z);
            });
            TestContext.WriteLine($"hips {hips:F2} m from over the front foot as the back one leaves, "
                + $"hand {hand:F2} m from its ankle at the closest, {shin:F2} m from the middle of the shin");
            Assert.That(hips, Is.LessThan(0.13f), "his weight is over");
            Assert.That(hand, Is.LessThan(0.28f), "his hand opened the strap first: the wrist, the fingers a hand's length nearer");
            Assert.That(shin, Is.GreaterThan(0.08f), "beside the leg, not inside the trousers");
        }

        [Test]
        public void GlidingTheBootStandsOnTheBoardByItsBinding([Values] bool goofy, [Values] bool ridesSwitch)
        {
            var q = Go(goofy, ridesSwitch);
            q.In.Ahead = 1;
            double held = 0;
            int seen = 0;
            q.Ride(12, () =>
            {
                held = q.R.SkateGliding ? held + Dt : 0;
                if (held < 0.6) return;
                seen++;
                var foot = q.OnBoard(q.Foot(q.Back));
                Assert.That(Mathf.Abs(foot.x), Is.LessThan(0.11f), "over the deck");
                Assert.That(Mathf.Abs(foot.y - q.OnBoard(q.Foot(1 - q.Back)).y), Is.LessThan(0.04f), "standing on it");
                Assert.That(q.Off(q.Back), Is.InRange(0.1f, 0.25f), "against the binding");
            });
            Assert.That(seen, Is.GreaterThan(10), "he glided");
        }

        [Test]
        public void LettingGoHeClipsInAndRidesWithBothFeetIn([Values] bool goofy, [Values] bool ridesSwitch,
            [Values(1.0, 1.3, 2.2)] double after)
        {
            var q = Go(goofy, ridesSwitch, 2);
            q.In.Skate = true;
            q.Ride(after);
            q.In.Skate = false;
            var last = q.OnBoard(q.Foot(q.Back));
            q.Ride(0.5, () =>
            {
                var foot = q.OnBoard(q.Foot(q.Back));
                Assert.That(Vector3.Distance(foot, last), Is.LessThan(0.16f), "one motion, no jump");
                last = foot;
            });
            Assert.That(q.R.Skate, Is.EqualTo(SkateState.None));
            Assert.That(q.Off(q.Back), Is.LessThan(0.01f));
        }

        [Test]
        public void ComingRoundTheSameFootStaysOut()
        {
            var q = Go(speed: 2);
            q.In.Skate = true;
            q.Ride(2);
            float faced = q.View.Facing;
            (q.R.Vx, q.R.Vy) = (-q.R.Vx, -q.R.Vy); // tail first, so round he stays
            q.R.TurnRound();
            q.Ride(0.2, () =>
            {
                Assert.That(q.Off(0), Is.LessThan(0.02f), "the strapped one stays in");
                Assert.That(q.Off(1), Is.GreaterThan(0.05f));
            });
            Assert.That(q.View.Facing, Is.EqualTo(-faced), "drawn turned round");
        }

        [Test]
        public void ARewindAResetOrAReplayShowsBothFeetIn([Values(0, 1, 2)] int what)
        {
            var q = Go(speed: 2);
            q.In.Skate = true;
            q.Ride(2);
            q.In.Skate = false;
            var rp = new Replay();
            if (what == 0) q.R.EndSkate();
            else if (what == 1) q.R.Reset(5, 5, 0);
            else rp.overlay(q.R, new ReplaySample { f = 1, vy = 3 }, new PlaneGround(0));
            q.View.Update(q.R, (float)Dt, false, false);
            for (int foot = 0; foot < 2; foot++) Assert.That(q.Off(foot), Is.EqualTo(0).Within(0.01f), $"foot {foot}");
            Assert.That(q.View.Stride.Planted, Is.False);
        }

        /// <summary>a hole under the boot, or off the snow with the foot out: the leg reaches no further than a leg</summary>
        [Test]
        public void OffTheSnowTheBootKeepsToTheBoard()
        {
            var q = Go(speed: 2);
            q.In.Skate = true;
            q.Ride(1.4);
            q.R.Z += 2; q.R.LeaveSnow(Tuning.LateNever);
            q.Ride(0.4, () =>
            {
                Assert.That(q.View.FootGap, Is.LessThan(0.02f));
                Assert.That(q.Off(q.Back), Is.LessThan(0.7f));
            });
            Assert.That(q.R.OnGround, Is.False);
        }

        /// <summary>the camera is at his eyes: he may dip to look at the strap, not plunge</summary>
        [Test]
        public void InFirstPersonTheEyeStaysUp([Values] bool goofy)
        {
            var q = Go(goofy);
            q.View.FirstPerson = true;
            q.Ride(1);
            float stands = q.View.Eye().y, low = 9, last = stands, step = 0;
            q.In.Skate = true;
            q.Ride(3, () =>
            {
                float y = q.View.Eye().y;
                low = Mathf.Min(low, y); step = Mathf.Max(step, Mathf.Abs(y - last)); last = y;
            });
            TestContext.WriteLine($"eye {stands:F2} m standing, {low:F2} m at the lowest, {step * 100:F1} cm a frame at most");
            Assert.That(stands - low, Is.LessThan(0.35f));
            Assert.That(step, Is.LessThan(0.03f));
        }
    }
}
