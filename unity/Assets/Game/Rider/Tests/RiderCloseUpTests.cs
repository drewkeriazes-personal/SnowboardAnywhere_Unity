using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The boots stay in the bindings (TS tools/rider.mjs, FEAT-048): the rider rides its script on TS's 15 degree groomed
    /// plane (stand, tuck, carves both ways, tail and nose press, charge, jump, landing, a crash, then on skis standing,
    /// tucked and carving) and the worst boot-to-binding gap is taken every frame. TS printed it; this fails on it. The
    /// crash's tumble and its get-up are skipped: the ragdoll does not solve the feet, and FootGap keeps its last value.
    /// </summary>
    public sealed class RiderCloseUpTests
    {
        const double Dt = 1 / 60.0;
        const double Deg = 15;
        /// <summary>the most a boot may sit off its binding (m): RiderStills fails over it; skis 2 cm, as RiderGearTests</summary>
        const float BoardGap = 0.01f, SkiGap = 0.02f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>the worst gap of each stretch of the ride, by its name</summary>
        sealed class Gaps
        {
            readonly Rider _r;
            readonly RiderView _view;
            public readonly Dictionary<string, float> Worst = new Dictionary<string, float>();

            public Gaps(Rider r, RiderView view) { _r = r; _view = view; }

            public void Ride(string stretch, int n, Sim.Input input)
            {
                for (int i = 0; i < n; i++) Frame(stretch, input);
            }

            public void Frame(string stretch, Sim.Input input)
            {
                _r.Update(Dt, input);
                _r.ApplyRenderPose();
                _view.Update(_r, (float)Dt, input.Tuck, false);
                _r.RestoreSimPose();
                if (_r.Crashed > 0 || _view.Tumble.active || _view.Tumble.recoverT > 0) return;
                Worst[stretch] = Mathf.Max(Worst.TryGetValue(stretch, out var w) ? w : 0, _view.FootGap);
            }
        }

        [Test]
        public void TheBootsStayOnTheBindingsThroughTheRide()
        {
            var ground = new PlaneGround(Deg);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Z = ground.groundHeight(r.X, r.Y);
            var root = new GameObject("close-up check");
            made.Add(root);
            var view = new RiderView(root.transform);
            var gaps = new Gaps(r, view);
            var input = new Sim.Input();

            gaps.Ride("stand", 60, input);
            input.Tuck = true; gaps.Ride("tuck", 150, input); input.Tuck = false;
            input.Steer = 1; gaps.Ride("carve right", 50, input);
            input.Steer = -1; gaps.Ride("carve left", 60, input); input.Steer = 0;
            input.Lean = -1; gaps.Ride("tail press", 60, input); input.Lean = 0; gaps.Ride("tail press", 30, input);
            input.Lean = 1; gaps.Ride("nose press", 60, input); input.Lean = 0; gaps.Ride("nose press", 30, input);
            input.JumpHeld = true; gaps.Ride("charge", 40, input); input.JumpHeld = false;
            input.JumpReleased = true; gaps.Frame("air", input); input.JumpReleased = false;
            gaps.Ride("air", 8, input);
            for (int i = 0; i < 40 && r.LandingShock <= 0.2; i++) gaps.Ride("landing", 3, input);
            Assert.That(r.OnGround, "landed from the jump");
            gaps.Ride("landing", 20, input);
            r.Crash(1.5);
            for (int i = 0; i < 600 && (r.Crashed > 0 || view.Tumble.active || view.Tumble.recoverT > 0); i++) gaps.Frame("crash", input);
            Assert.That(r.Crashed <= 0 && !view.Tumble.active, "back up within 10 s of the crash");
            gaps.Ride("after the crash", 60, input);
            r.Discipline = Discipline.Ski;
            gaps.Ride("ski stand", 30, input);
            input.Tuck = true; gaps.Ride("ski tuck", 90, input); input.Tuck = false;
            input.Steer = 1; gaps.Ride("ski carve", 50, input);

            string all = string.Join(", ", gaps.Worst.Select(kv => $"{kv.Key} {kv.Value * 100:F2} cm"));
            var off = gaps.Worst.Where(kv => kv.Value >= (kv.Key.StartsWith("ski") ? SkiGap : BoardGap)).Select(kv => kv.Key);
            Assert.That(off, Is.Empty, $"the boots off the bindings (worst gap per stretch: {all})");
            view.Destroy();
        }
    }
}
