using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.DualSense;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The time trial's world in the production ride: RIDE on Time trial at Vail with a best saved for Born Free turns the
    /// gates on; Born Free's start forks into lanes with Practice Parkway's, and crossing Born Free's sub-gate starts the
    /// run with a GO and the start cue; then the app's own ride frame draws Born Free's walls round
    /// the rider, the beacons and the ghost where the best was at the run's time; stepping off the board ends the run and
    /// takes them away; back on the menu, the gates go too. The run's start ticks the controller
    /// (PadFeedback.OnTrial). Play mode, with packs/vail.
    /// </summary>
    public sealed class TrialRunTests
    {
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        /// <summary>a best down Born Free at 10 m/s on the ride's ground, 10 samples a second for 30 s</summary>
        static string BestDown(Course c, IGround ground)
        {
            string N(double v) => JsonOut.num(v);
            var samples = Enumerable.Range(0, 301).Select(k =>
            {
                double t = k / 10.0, d = 10 * t;
                double[] p = Courses.pointAt(c, d), q = Courses.pointAt(c, d + 1);
                return JsonOut.obj(("t", N(t)), ("x", N(p[0])), ("y", N(p[1])), ("z", N(ground.groundHeight(p[0], p[1]))),
                    ("h", N(Math.Atan2(q[0] - p[0], q[1] - p[1]))), ("lg", "0"), ("e", "0"), ("f", "1"));
            });
            return JsonOut.obj(("time", "30"), ("splits", "[]"), ("samples", JsonOut.arr(samples)),
                ("date", JsonOut.str("2026-12-01T00:00:00.000Z")), ("jumpMode", JsonOut.str("real")));
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TrialDrawsItsWorld()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            var view = app.Scene.Trial;
            Assert.NotNull(view, "the ride scene built the time trial's world");
            var session = app.Scene.Session;
            var bornFree = Courses.buildCourses(session.Pack.Features, ShippedContract.Value.Course).Find(c => c.id == "born-free");
            Assert.NotNull(bornFree, "Vail has Born Free");
            app.Saves.setItem("ghost:vail:born-free:real", BestDown(bornFree, session.RiderGround));

            app.enabled = false; // the test runs the ride frames itself
            Rides(app, Mode.trial);
            Assert.True(view.Enabled, "the trial's world is on");
            var trial = app.Rides.Trial;

            var tuck = new Sim.Input { Tuck = true };
            var pad = new PadRecorder();
            var was = DualSenseService.Feedback.pad;
            DualSenseService.Feedback.pad = pad;
            var sounds = new List<Voice>();
            app.Scene.Sounds.Audio.log = sounds;
            bool sawFork = false;
            try
            {
                for (int frame = 0; frame < 1200 && trial.state != TrialState.running; frame++)
                {
                    app.Rides.Step(1 / 60.0, tuck);
                    sawFork |= trial.state == TrialState.armed && view.Route.Lanes.gameObject.activeSelf;
                    if (trial.state == TrialState.armed) Assert.False(app.Hud.trialFlash.Shown, "no GO before the line");
                }
                app.Rides.Step(1 / 60.0, tuck); // the trial's news follows the frame's pad feed: the tick shows next frame, as TS
            }
            finally { DualSenseService.Feedback.pad = was; }
            app.Scene.Sounds.Audio.log = null;
            Assert.AreEqual(TrialState.running, trial.state, "across Born Free's sub-gate the run starts");
            Assert.True(sawFork, "Born Free shares its start with Practice Parkway: the lanes fork while armed");
            Assert.True(app.Hud.trialFlash.Shown, "the start flashes GO");
            StringAssert.Contains("GO", app.Hud.trialFlash.Text);
            StringAssert.Contains(bornFree.name, app.Hud.trialFlash.Text, "with the course");
            Assert.That(sounds.Any(v => v.tone && v.arg == 880), "and sounds the start cue (the chime's first tone)");
            double tick = 0.55 * DualSenseService.Feedback.strength;
            Assert.That(pad.Weak, Is.GreaterThanOrEqualTo(tick - 1e-9), "the start ticks the controller");
            Assert.AreEqual(bornFree.id, trial.course.id, "on Born Free");
            for (int frame = 0; frame < 120; frame++) app.Rides.Step(1 / 60.0, tuck);
            yield return null;

            Assert.True(view.Route.Walls.All(w => w.gameObject.activeSelf), "the walls");
            Assert.AreEqual(trial.course.id, view.Route.WallCourse.id, "Born Free's walls");
            var f = trial.course.finish;
            Assert.That(Vector3.Distance(view.Route.FinishBeacon.transform.position,
                WorldFrame.ToUnity(f[0], f[1], session.RiderGround.groundHeight(f[0], f[1]))), Is.LessThan(0.01f), "the finish beacon");
            Assert.True(view.Route.CheckBeacon.activeSelf, "the next checkpoint's beacon");
            var g = trial.ghostAt(trial.time);
            Assert.NotNull(g, "the saved best rides as the ghost");
            Assert.True(view.Ghost.Visible, "the ghost is drawn");
            Assert.That(Vector3.Distance(view.Ghost.Body.position, WorldFrame.ToUnity(g.x, g.y, g.z)), Is.LessThan(0.01f),
                "the ghost where the best was");
            Assert.True(app.Scene.RiderBody.gameObject.activeSelf, "the rider too");

            session.Rider.IsOnFoot = true;
            app.Rides.Step(1 / 60.0, new Sim.Input());
            Assert.AreEqual(TrialState.idle, trial.state, "off the board ends the run");
            Assert.False(view.Route.Walls.Any(w => w.gameObject.activeSelf) || view.Route.FinishBeacon.activeSelf || view.Ghost.Visible,
                "the route and the ghost go with the run");
            Assert.True(view.Enabled, "the gates stay while the mode rides");

            app.BackToMenu();
            Assert.False(view.Enabled, "back on the menu the trial's world is off");
            Assert.False(view.Route.Walls.Any(w => w.gameObject.activeSelf) || view.Ghost.Visible);
        }

        /// <summary>
        /// A ghost run starts on clean snow: in the Time trial mode, Pause > Restart and T above a course whose best rides
        /// as a ghost clear the rider's tracks; with no best they stay; Free ride keeps them on Restart, and on T with the
        /// Time trials setting on.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator GhostRunStartsOnCleanSnow()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            app.enabled = false; // the test runs the ride frames itself
            var scene = app.Scene;
            var tuck = new Sim.Input { Tuck = true };
            void Ride(int frames) { for (int f = 0; f < frames; f++) app.Rides.Step(1 / 60.0, tuck); }

            Rides(app, Mode.free);
            Ride(120);
            int laid = scene.TrackSections;
            Assert.Greater(laid, 0, "riding lays tracks");
            yield return Restart(app);
            Assert.AreEqual(laid, scene.TrackSections, "Free ride keeps its tracks on Restart");
            app.BackToMenu();

            Rides(app, Mode.trial);
            Assert.AreEqual(laid, scene.TrackSections, "no best yet: Time trial keeps the tracks");
            Ride(120);
            laid = scene.TrackSections;
            yield return Restart(app);
            Assert.AreEqual(laid, scene.TrackSections, "no ghost to ride: Restart keeps them");

            var courses = Courses.buildCourses(scene.Session.Pack.Features, ShippedContract.Value.Course);
            var bornFree = courses.Find(c => c.id == "born-free");
            app.Saves.setItem("ghost:vail:born-free:real", BestDown(bornFree, scene.Session.RiderGround));
            Ride(60);
            Assert.Greater(scene.TrackSections, laid, "the run-up lays more");
            yield return Restart(app);
            Assert.AreEqual(0, scene.TrackSections, "with a ghost, Restart leaves no lane on the run");
            Ride(120);
            Assert.Greater(scene.TrackSections, 0, "the new run lays its own tracks");
            TrialKey(app);
            Assert.AreEqual(0, scene.TrackSections, "T to a course with a ghost clears them too");
            app.BackToMenu();

            Rides(app, Mode.free);
            app.Settings["timeTrials"] = true;
            app.Rides.ApplySettings("timeTrials");
            Ride(120);
            laid = scene.TrackSections;
            Assert.Greater(laid, 0);
            TrialKey(app);
            Assert.AreEqual(laid, scene.TrackSections, "Free ride with Time trials on keeps its tracks on T");
            app.BackToMenu();
        }

        /// <summary>RIDE on the mode <paramref name="m"/>, through the menu's button</summary>
        static void Rides(App app, Mode m)
        {
            app.Menu.Pick(m);
            var ride = app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, app.State, $"RIDE on {m} rides");
        }

        /// <summary>T, and the rider above the nearest course start's gate (it ran, not an early return)</summary>
        static void TrialKey(App app)
        {
            var r = app.Rides.Session.Rider;
            var c = app.Rides.Trial.nearestStart(r.X, r.Y);
            Assert.NotNull(c, "a course start to go to");
            app.Rides.TrialKey();
            Assert.That(Geom2D.Length(c.start[0] - r.X, c.start[1] - r.Y), Is.LessThan(7),
                $"T dropped the rider above {c.name}'s start");
        }

        /// <summary>Esc's pause menu, then its Restart</summary>
        static IEnumerator Restart(App app)
        {
            app.Rides.OpenPause();
            yield return null;
            var b = app.Pause.el.Q<Button>("restart");
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
            Assert.False(app.Rides.Paused, "Restart closes the pause menu");
        }
    }
}
