using System;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// crashcheck.mjs's get-up (TS game/tools/crashcheck.mjs): after a crash at 20 m/s the slide ends and the ragdoll lets
    /// go, on a 22 degree steep and on the flat, the view stepped at the render pose every frame as the TS check steps it.
    /// The slide's numbers and the ragdoll following the sim are CrashSlideTests' (dotnet, against TS); the replay and the
    /// ghost of a slide wait on the replay viewer (#381).
    /// </summary>
    public sealed class CrashGetUpTests
    {
        const double Dt = 1 / 60.0;
        GameObject root;

        [TearDown]
        public void TearDown() { if (root != null) Object.DestroyImmediate(root); }

        [TestCase(22, TestName = "steep: gets up after the slide (the ragdoll lets go)")]
        [TestCase(0, TestName = "flat: gets up after the slide (the ragdoll lets go)")]
        public void GetsUpAfterTheSlide(double deg)
        {
            var r = new Rider(new PlaneGround(deg), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            root = new GameObject("crash check");
            var view = new RiderView(root.transform);
            var seed = new System.Random(7);
            view.Tumble.random = seed.NextDouble;
            var input = new Sim.Input();
            void Step()
            {
                r.Update(Dt, input);
                r.ApplyRenderPose();
                view.Update(r, (float)Dt, false, false);
                r.RestoreSimPose();
            }
            for (int i = 0; i < 10; i++) Step();
            r.Vx = 0; r.Vy = 20;
            r.Crash(1.3);
            int up = -1, ragFrames = 0;
            for (int i = 0; i < 60 * 10; i++)
            {
                Step();
                if (view.Tumble.active) ragFrames++;
                if (up < 0 && r.Crashed <= 0) up = i;
                if (up >= 0 && i > up + 30) break;
            }
            TestContext.WriteLine($"{deg} deg: up after {(up + 1) / 60.0:F2} s, ragdoll {ragFrames} frames, still active " +
                $"{view.Tumble.active}");
            Assert.That(up, Is.GreaterThanOrEqualTo(0), "the slide ends");
            Assert.That(ragFrames, Is.GreaterThan(0), "the ragdoll tumbled the slide");
            Assert.False(view.Tumble.active, "the ragdoll let go once the rider is up");
            view.Destroy();
        }
    }
}
