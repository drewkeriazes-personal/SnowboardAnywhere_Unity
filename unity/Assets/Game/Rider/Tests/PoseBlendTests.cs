using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// PoseBlend, the drawn pose's ease toward the target: the same pose at 60 and 144 Hz, a table switch leaving the old
    /// pose with no jump in speed, a turn round inertialized like a branch change, the offset cleared and reset, and a
    /// long frame staying between the old pose and the new.
    /// </summary>
    public sealed class PoseBlendTests
    {
        /// <summary>
        /// the snow table for 0.5 s, then the air table for 0.5 s, stepped at `hz`; the pose at every 1/12 s (a mark both
        /// rates hit)
        /// </summary>
        static Dictionary<int, Pose> TakeOff(int hz, float rate = 10)
        {
            var blend = new PoseBlend(Poses.Board.neutral);
            var marks = new Dictionary<int, Pose>();
            float dt = 1f / hz;
            for (int i = 1; i <= hz; i++)
            {
                bool air = i > hz / 2;
                blend.Step(air ? Poses.Board.air : Poses.Board.neutral, air ? PoseBranch.Air : PoseBranch.Snow, 1, rate, dt);
                if (i * 12 % hz == 0) marks[i * 12 / hz] = new Pose().Copy(blend.Current);
            }
            return marks;
        }

        static float Diff(Pose a, Pose b) =>
            Mathf.Max(Mathf.Abs(a.hipsY - b.hipsY), Mathf.Max((a.torso - b.torso).magnitude, Mathf.Max((a.head - b.head).magnitude,
                Mathf.Max((a.lShoulder - b.lShoulder).magnitude, Mathf.Max((a.rShoulder - b.rShoulder).magnitude, Mathf.Abs(a.lElbow - b.lElbow) * RigMath.D2R)))));

        [TestCase(10f, TestName = "a take-off blends the same at 60 and 144 Hz")]
        [TestCase(6f, TestName = "a crash's slower blend is the same at 60 and 144 Hz")]
        public void SameAt60And144Hz(float rate)
        {
            var a = TakeOff(60, rate);
            var b = TakeOff(144, rate);
            Assert.AreEqual(12, a.Count);
            // TS's min(1, dt * k) differs by about 0.02 rad of a 1 rad switch here; a per-frame low-pass of the offset by 0.015
            foreach (var kv in a)
                Assert.Less(Diff(kv.Value, b[kv.Key]), 1e-3f, $"at {kv.Key}/12 s");
        }

        [Test]
        public void SwitchHasNoVelocityKick()
        {
            const float dt = 1 / 60f;
            var blend = new PoseBlend(Poses.Board.neutral);
            for (int i = 0; i < 60; i++) blend.Step(Poses.Board.neutral, PoseBranch.Snow, 1, 10, dt);
            var before = new Pose().Copy(blend.Current);
            blend.Step(Poses.Board.air, PoseBranch.Air, 1, 10, dt);
            float inertial = Diff(blend.Current, before);
            // the plain low-pass's first step is 1 - e^(-10/60) of the switch, about 0.15 of it
            var plain = new Pose().Copy(before);
            plain.LerpTo(Poses.Board.air, RigMath.Ease(10, dt));
            float lowPass = Diff(plain, before);
            Assert.Greater(lowPass, 0.05f);
            Assert.Less(inertial, 0.1f * lowPass, "the switch's first frame moves at a tenth of the plain ease or less");
            // and it still arrives: a second on, within 1 % of the switch
            for (int i = 0; i < 60; i++) blend.Step(Poses.Board.air, PoseBranch.Air, 1, 10, dt);
            Assert.Less(Diff(blend.Current, Poses.Board.air), 0.01f * Diff(Poses.Board.air, Poses.Board.neutral));
        }

        [Test]
        public void TurnRoundIsASwitch()
        {
            const float dt = 1 / 60f;
            var blend = new PoseBlend(Poses.Board.neutral);
            var turned = new Pose().Copy(Poses.Board.neutral);
            turned.torso.y = -turned.torso.y; turned.head.y = -turned.head.y; // BlendPose's drawn-turned-round target
            for (int i = 0; i < 30; i++) blend.Step(Poses.Board.neutral, PoseBranch.Snow, 1, 10, dt);
            blend.Step(turned, PoseBranch.Snow, -1, 10, dt);
            Assert.Greater(blend.Offset.torso.magnitude, 0.5f, "the facing change stored an offset");
        }

        [Test]
        public void ClearForgetsTheLastTarget()
        {
            const float dt = 1 / 60f;
            var blend = new PoseBlend(Poses.Board.neutral);
            blend.Step(Poses.Board.air, PoseBranch.Air, 1, 10, dt);
            blend.Clear();
            blend.Step(Poses.Board.neutral, PoseBranch.Snow, 1, 10, dt);
            Assert.Less(Diff(blend.Offset, new Pose()), 1e-6f, "no offset after Clear, even on a new branch");
            blend.Step(Poses.Board.air, PoseBranch.Air, 1, 10, dt);
            blend.Reset(Poses.Ski.neutral);
            Assert.Less(Diff(blend.Offset, new Pose()), 1e-6f);
            Assert.Less(Diff(blend.Current, Poses.Ski.neutral), 1e-6f, "Reset starts from the given pose");
        }

        [Test]
        public void BigStepStaysBetween()
        {
            var blend = new PoseBlend(Poses.Board.neutral);
            blend.Step(Poses.Board.neutral, PoseBranch.Snow, 1, 10, 1 / 60f);
            blend.Step(Poses.Board.squat, PoseBranch.Snow, 1, 10, 0.5f);
            float lo = Mathf.Min(Poses.Board.neutral.hipsY, Poses.Board.squat.hipsY), hi = Mathf.Max(Poses.Board.neutral.hipsY, Poses.Board.squat.hipsY);
            Assert.That(blend.Current.hipsY, Is.InRange(lo, hi));
            blend.Step(Poses.Board.air, PoseBranch.Air, 1, 10, 0.5f);
            Assert.IsFalse(float.IsNaN(blend.Current.hipsY));
            Assert.That(blend.Current.hipsY, Is.InRange(Math.Min(lo, Poses.Board.air.hipsY) - 0.05f, Math.Max(hi, Poses.Board.air.hipsY) + 0.05f));
        }
    }
}
