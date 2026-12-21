using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The eye camera's keys, mouse and stick on its pose (TS ChaseCamera.updateEye).</summary>
    public sealed class EyeWalkTests
    {
        static EyePose At(double h = 0, double pitch = 0, double eye = 1.7, double fov = 75) =>
            new EyePose { x = 100, y = 200, h = h, pitch = pitch, fov = fov, eye = eye };

        [Test]
        public void WalkFollowsTheHeading()
        {
            var east = EyeWalk.Step(At(h: 90), 1, new EyeKeys { Forward = true }, 0, 0);
            Assert.AreEqual(102, east.x, 1e-9, "W at heading 90 walks east, 2 m/s");
            Assert.AreEqual(200, east.y, 1e-9);
            var right = EyeWalk.Step(At(h: 0), 1, new EyeKeys { Right = true, Fast = true }, 0, 0);
            Assert.AreEqual(115, right.x, 1e-9, "D facing north steps east, 15 m/s with Shift");
            Assert.AreEqual(200, right.y, 1e-9);
        }

        [Test]
        public void TheMouseAndArrowsTurnAndTheHeadingWraps()
        {
            var p = EyeWalk.Step(At(h: 359), 0, default, 2 * System.Math.PI / 180 / 0.002, 0);
            Assert.AreEqual(1, p.h, 1e-9, "past north it comes back in 0..360");
            var turned = EyeWalk.Step(At(h: 10), 1, new EyeKeys { TurnLeft = true }, 0, 0);
            Assert.AreEqual(10 - 0.12 * 180 / System.Math.PI, turned.h, 1e-9, "the left arrow at 0.12 rad/s");
            var up = EyeWalk.Step(At(), 0, default, 0, -10);
            Assert.AreEqual(0.02 * 180 / System.Math.PI, up.pitch, 1e-9, "mouse up looks up, 0.002 rad a px");
        }

        [Test]
        public void PitchStopsAtTheClamp()
        {
            var p = EyeWalk.Step(At(pitch: 80), 10, new EyeKeys { LookUp = true }, 0, 0);
            Assert.AreEqual(1.5 * 180 / System.Math.PI, p.pitch, 1e-9);
            var scripted = EyeWalk.Step(At(pitch: -90), 0, default, 0, 0);
            Assert.AreEqual(-1.5 * 180 / System.Math.PI, scripted.pitch, 1e-9, "as TS, the clamp holds with no input too");
        }

        [Test]
        public void TheKeysStopAtTwoHundredButAScriptedHeightStays()
        {
            Assert.AreEqual(0.3, EyeWalk.Step(At(eye: 1), 10, new EyeKeys { Lower = true }, 0, 0).eye, 1e-9);
            Assert.AreEqual(200, EyeWalk.Step(At(eye: 199), 10, new EyeKeys { Rise = true }, 0, 0).eye, 1e-9);
            Assert.AreEqual(700, EyeWalk.Step(At(eye: 700), 10, new EyeKeys { Rise = true }, 0, 0).eye, 1e-9, "E leaves 700 m alone");
            Assert.AreEqual(680, EyeWalk.Step(At(eye: 700), 10, new EyeKeys { Lower = true }, 0, 0).eye, 1e-9, "Q lowers it");
            Assert.AreEqual(700, EyeWalk.Step(At(eye: 700), 1, default, 0, 0).eye, 1e-9, "no key, no clamp");
        }

        [Test]
        public void ZoomIsClamped()
        {
            Assert.AreEqual(95, EyeWalk.Step(At(), 1, new EyeKeys { Wider = true }, 0, 0).fov, 1e-9, "] widens 20 deg/s");
            Assert.AreEqual(120, EyeWalk.Step(At(), 10, new EyeKeys { Wider = true }, 0, 0).fov, 1e-9);
            Assert.AreEqual(10, EyeWalk.Step(At(), 10, new EyeKeys { Narrower = true }, 0, 0).fov, 1e-9);
        }

        [Test]
        public void ABadFrameLeavesThePose()
        {
            var p = At(h: 45, pitch: -95);
            var keys = new EyeKeys { Forward = true, Rise = true };
            Assert.AreEqual(p, EyeWalk.Step(p, double.NaN, keys, 0, 0));
            Assert.AreEqual(p, EyeWalk.Step(p, 0.1, keys, double.PositiveInfinity, 0));
            Assert.AreEqual(p, EyeWalk.Step(p, 0.1, keys, 0, double.NaN));
        }
    }
}
