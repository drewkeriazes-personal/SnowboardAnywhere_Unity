using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The pose blend through the shipped RiderView: a held rider leaving the snow blends the same at 60 and 144 Hz, a
    /// turn round and a take-off store a switch offset, the ragdoll's recovery starts from the tumble with no offset, and
    /// a gear change starts the new rig afresh.
    /// </summary>
    public sealed class RiderViewBlendTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("blend check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        /// <summary>a rider held on a flat plane at 8 m/s, the sim not stepped: only the view moves</summary>
        static Rider Held()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 8; r.Speed = 8;
            return r;
        }

        Dictionary<int, Pose> TakeOff(int hz)
        {
            var r = Held();
            var view = View();
            float dt = 1f / hz;
            var marks = new Dictionary<int, Pose>();
            for (int i = 1; i <= hz; i++)
            {
                if (i == hz / 2 + 1) { r.OnGround = false; r.Z += 1; r.Vz = 3; }
                view.Update(r, dt, false, false);
                if (i * 12 % hz == 0) marks[i * 12 / hz] = new Pose().Copy(view.BlendedPose);
            }
            return marks;
        }

        [Test]
        public void TakeOffSameAt60And144Hz()
        {
            var a = TakeOff(60);
            var b = TakeOff(144);
            foreach (var kv in a)
            {
                Pose p = kv.Value, q = b[kv.Key];
                float d = Mathf.Max(Mathf.Abs(p.hipsY - q.hipsY), Mathf.Max((p.torso - q.torso).magnitude,
                    Mathf.Max((p.lShoulder - q.lShoulder).magnitude, (p.rShoulder - q.rShoulder).magnitude)));
                Assert.Less(d, 3e-3f, $"at {kv.Key}/12 s");
            }
            // the switch happened and moved the pose a long way
            Assert.Greater((a[11].lShoulder - a[5].lShoulder).magnitude, 0.3f);
        }

        [Test]
        public void TakeOffAndTurnRoundStoreAnOffset()
        {
            var r = Held();
            var view = View();
            for (int i = 0; i < 30; i++) view.Update(r, 1 / 60f, false, false);
            Assert.Less(view.Blend.Offset.lShoulder.magnitude, 1e-5f);
            r.Switch = !r.Switch; // TS TurnRound: drawn turned round, the target's torso and head yaw flip
            view.Update(r, 1 / 60f, false, false);
            Assert.Greater(view.Blend.Offset.torso.magnitude, 0.3f, "a turn round is a switch");
            for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
            r.OnGround = false; r.Z += 1; r.Vz = 3;
            view.Update(r, 1 / 60f, false, false);
            Assert.Greater(view.Blend.Offset.lShoulder.magnitude, 0.3f, "a take-off is a switch");
        }

        [Test]
        public void RagdollRecoveryStartsFromTheTumble()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            var view = View();
            view.Tumble.random = new System.Random(7).NextDouble;
            var input = new Sim.Input();
            void Step()
            {
                r.Update(1 / 60.0, input);
                r.ApplyRenderPose();
                view.Update(r, 1 / 60f, false, false);
                r.RestoreSimPose();
            }
            for (int i = 0; i < 10; i++) Step();
            // air before the crash, so the last target before it is on another branch than the get-up
            r.OnGround = false; r.Z += 1;
            view.Update(r, 1 / 60f, false, false);
            r.OnGround = true; r.Z -= 1;
            r.Vx = 0; r.Vy = 15;
            r.Crash(1.3);
            Quaternion last = Quaternion.identity;
            bool stopped = false;
            for (int i = 0; i < 600 && !stopped; i++)
            {
                bool was = view.Tumble.active;
                if (was) last = view.Rig[B.Spine].localRotation;
                Step();
                if (was && !view.Tumble.active)
                {
                    stopped = true;
                    Assert.Less(Quaternion.Angle(last, view.Rig[B.Spine].localRotation), 2f, "the first frame up is the tumble's pose");
                    Assert.Less(view.Blend.Offset.lShoulder.magnitude + view.Blend.Offset.torso.magnitude, 1e-5f, "no offset on the get-up");
                }
            }
            Assert.IsTrue(stopped, "the rider got up");
        }

        [Test]
        public void GearChangeStartsAfresh()
        {
            var r = Held();
            var view = View();
            for (int i = 0; i < 30; i++) view.Update(r, 1 / 60f, false, false);
            r.OnGround = false; r.Z += 1; r.Vz = 3;
            view.Update(r, 1 / 60f, false, false);
            Assert.Greater(view.Blend.Offset.lShoulder.magnitude, 0.3f);
            r.Discipline = Discipline.Ski;
            view.Update(r, 1 / 60f, false, false);
            Assert.Less(view.Blend.Offset.lShoulder.magnitude, 1e-5f, "the rebuild cleared the offset");
            Assert.Less(Mathf.Abs(view.BlendedPose.hipsRot.y - Poses.Ski.neutral.hipsRot.y), 0.05f, "the new rig started from the ski table");
        }

        [Test]
        public void ArmsRestLowRidingStraightAndRiseInTheAir()
        {
            var r = Held();
            var view = View();
            // the upper arm's angle off straight down (deg), each side, as drawn
            float Out(B arm, B fore) => Vector3.Angle(view.Rig[fore].position - view.Rig[arm].position, -view.Group.up);
            float Arms() => Mathf.Max(Out(B.LeftArm, B.LeftForeArm), Out(B.RightArm, B.RightForeArm));
            for (int i = 0; i < 120; i++) view.Update(r, 1 / 60f, false, false);
            float rest = Arms();
            TestContext.WriteLine($"straight: arms up {view.ArmsUp:F3}, upper arms {rest:F1} deg off straight down");
            Assert.Less(view.ArmsUp, 0.02f, "nothing calls for the arms riding straight");
            Assert.Less(rest, 30, "the arms hang at the sides");
            r.OnGround = false; r.Z += 1; r.Vz = 3;
            view.Update(r, 1 / 60f, false, false);
            float first = Arms() - rest;
            for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
            TestContext.WriteLine($"air: first frame {first:F2} deg, after 1 s {Arms():F1} deg");
            Assert.Less(first, 3, "the arms come up slowly, not in a frame");
            Assert.Greater(Arms(), 60, "the arms out in the air");
        }

        [Test]
        public void FastEdgeRockSwaysWithBoundedPerFrameChange()
        {
            var ground = new PlaneGround(12);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 12; r.Speed = 12;
            r.Z = ground.groundHeight(r.X, r.Y);
            r.Vz = -System.Math.Tan(12 * System.Math.PI / 180) * 12;
            var view = View();
            var input = new Sim.Input();
            float lean = 0, torso = 0, hips = 0, swing = 0;
            Pose prev = null;
            for (int i = 0; i < 180; i++)
            {
                input.Steer = i < 30 ? 0 : (i / 4) % 2 == 0 ? 1 : -1; // flip the steer every 4 frames
                float was = view.LeanAngle;
                r.Update(1 / 60.0, input);
                r.ApplyRenderPose();
                view.Update(r, 1 / 60f, false, false);
                r.RestoreSimPose();
                var p = view.BlendedPose;
                if (i > 30 && prev != null)
                {
                    lean = Mathf.Max(lean, Mathf.Abs(view.LeanAngle - was));
                    torso = Mathf.Max(torso, (p.torso - prev.torso).magnitude);
                    hips = Mathf.Max(hips, Mathf.Abs(p.hipsY - prev.hipsY));
                    swing = Mathf.Max(swing, Mathf.Abs(view.LeanAngle));
                }
                prev = new Pose().Copy(p);
            }
            TestContext.WriteLine($"per frame at most: lean {lean * Mathf.Rad2Deg:F2} deg, torso {torso * Mathf.Rad2Deg:F2} deg, " +
                $"hips {hips * 100:F2} cm; lean reached {swing * Mathf.Rad2Deg:F1} deg");
            Assert.LessOrEqual(lean, 8 / 60f + 1e-4f, "the lean sways at no more than 8 rad/s");
            Assert.Less(torso, 3 * Mathf.Deg2Rad, "the torso moves under 3 deg a frame");
            Assert.Less(hips, 0.01f, "the hips move under 1 cm a frame");
        }
    }
}
