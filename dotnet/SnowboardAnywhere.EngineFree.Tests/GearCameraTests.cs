using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The gear room's camera without the room: its arm round the rider, and when it arrives, tours and wakes.</summary>
    public class GearCameraTests
    {
        const float Dt = 1 / 60f;

        static GearDirector Director(int cued = -1) => new GearDirector(new[] { 8f, 6f, 7f }, cued);

        static void Run(GearDirector d, float seconds, bool hold = false)
        {
            for (float t = 0; t < seconds; t += Dt) d.Frame(Dt, hold);
        }

        [Test]
        public void TheWayInEasesToTheStopAndAPressCutsItShort()
        {
            var d = Director();
            d.Arrive();
            float was = 0;
            for (float t = 0; t < GearDirector.WayIn - 2 * Dt; t += Dt)
            {
                d.Frame(Dt, false);
                Assert.That(d.Arrived, Is.GreaterThanOrEqualTo(was), "it never goes back");
                was = d.Arrived;
            }
            Assert.That((d.Arriving, was > 0.99f, d.Menu), Is.EqualTo((true, true, 1f)), "the menu is there from the start");
            Run(d, 3 * Dt);
            Assert.False(d.Arriving);

            d.Arrive();
            d.Frame(Dt, false);
            Assert.False(d.Touch(false), "the mouse moving does nothing to it");
            Assert.True(d.Arriving);
            Assert.False(d.Touch(true), "a press goes on to the menu");
            Assert.False(d.Arriving, "and the camera goes straight to the stop");
        }

        [Test]
        public void TheTourComesWhenNobodyIsThereAndAnyInputEndsIt()
        {
            foreach (bool press in new[] { true, false })
            {
                var d = Director();
                Run(d, GearDirector.Idle - 1);
                Assert.False(d.Touch(press), "someone is there: it does what it does");
                Run(d, GearDirector.Idle - 1);
                Assert.False(d.Away, "and the wait starts again");
                Run(d, 1.5f);
                Assert.That((d.Away, d.Take), Is.EqualTo((true, -1)), "the menu fades first");
                Assert.That(d.Menu, Is.InRange(0.2f, 0.8f));
                Run(d, 1);
                Assert.That((d.Take, d.Menu), Is.EqualTo((0, 0f)));
                Run(d, 3);
                Assert.That((d.Take, d.Dark), Is.EqualTo((0, 0f)), "a shot is clear in its middle");
                Assert.True(d.Touch(press), "input only wakes the menu");
                Assert.That((d.Away, d.Take, d.Menu, d.Dark), Is.EqualTo((false, -1, 1f, 0f)), "all of it back at once");
                Assert.False(d.Touch(press), "the next does what it does");
            }
        }

        [Test]
        public void TheTourGoesRoundItsShotsAndCutsToOneWhoseMomentCame()
        {
            var d = Director(2);
            Run(d, GearDirector.Idle + GearDirector.FadesAway + 1);
            Assert.AreEqual(0, d.Take);
            d.Frame(Dt, false, true);
            for (float t = 0; t < GearDirector.Dip + 2 * Dt; t += Dt) d.Frame(Dt, false, true);
            Assert.AreEqual(2, d.Take, "there in time for it");
            for (float t = 0; t < 7; t += Dt) d.Frame(Dt, false, true);
            Assert.AreEqual(0, d.Take, "once, and round again");
        }

        [Test]
        public void NoTourWhileHeld()
        {
            var d = Director();
            Run(d, 60, true);
            Assert.False(d.Away, "a sheet is open, or Reduce motion is on");
            Run(d, GearDirector.Idle + 3);
            Assert.True(d.Away);
            d.Frame(Dt, true);
            Assert.False(d.Away, "and it ends one under way");
        }

        static readonly CameraView Front = new CameraView(0.3f, 1, -2.9f, 0.2f, 1, 0.5f, 50),
            Side = new CameraView(-1.1f, 1.6f, 0.2f, 0.25f, 1.6f, 0.45f, 36);

        [Test]
        public void TheArmSwingsRoundThePostAndSettlesWithoutOvershoot()
        {
            const float x = 0.25f, z = 0.45f;
            foreach (var (from, to) in new[] { (Front, Side), (Side, Front) })
            {
                var arm = new CameraArm(x, z);
                arm.Snap(from);
                float Off(CameraView v) => (float)Math.Sqrt((v.EyeX - x) * (v.EyeX - x) + (v.EyeZ - z) * (v.EyeZ - z));
                float least = Math.Min(Off(from), Off(to)), was = float.MaxValue;
                for (float t = 0; t < 0.8f; t += Dt)
                {
                    arm.Follow(to, Dt);
                    Assert.That(Off(arm.View), Is.GreaterThan(least - 0.01f), "never nearer him than either end");
                    float left = Math.Abs(arm.View.Fov - to.Fov);
                    Assert.That(left, Is.LessThanOrEqualTo(was), "no overshoot");
                    was = left;
                }
                Assert.That(Distance(arm.View, to), Is.LessThan(0.03f), "settled");
            }
        }

        [Test]
        public void TheArmGoesOnSmoothlyFromTheWayIn()
        {
            var arm = new CameraArm(0.25f, 0.45f);
            arm.Snap(Side);
            CameraView Way(float k) => CameraView.Past(Side, (-2, 1.5f, -1.5f), Front, k);
            float k = 0;
            for (; k < 0.5f; k += 0.01f) arm.Carry(Way(k), Dt);
            var at = arm.View;
            Assert.That(Distance(at, Way(k - 0.01f)), Is.LessThan(1e-3f), "it is where it was carried");
            float speed = Distance(Way(k - 0.01f), Way(k - 0.02f)) / Dt;
            // over a moment, not a frame: the arm is meant to pick up speed from here, but not to start from another one
            const float moment = 1e-3f;
            arm.Follow(Front, moment);
            Assert.That(Distance(arm.View, at) / moment, Is.EqualTo(speed).Within(speed * 0.1f), "no jolt as it takes over");
        }

        static float Distance(CameraView a, CameraView b) => (float)Math.Sqrt((a.EyeX - b.EyeX) * (a.EyeX - b.EyeX)
            + (a.EyeY - b.EyeY) * (a.EyeY - b.EyeY) + (a.EyeZ - b.EyeZ) * (a.EyeZ - b.EyeZ));
    }
}
