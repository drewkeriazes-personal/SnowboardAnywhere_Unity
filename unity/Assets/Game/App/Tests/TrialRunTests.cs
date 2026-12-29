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
            BornFree(app);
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
            GhostHudAndMinimap(app, trial);
            app.Settings["ghostStyle"] = "fire";
            app.SettingChanged("ghostStyle");
            Assert.AreEqual(GhostStyle.Fire, view.Ghost.Style, "Settings > Ghost style switches it live");
            app.Hud.Clean(true);
            yield return null;
            Assert.AreEqual(Visibility.Hidden, app.Minimap.el.resolvedStyle.visibility, "the clean view hides the minimap");
            Assert.AreEqual(Visibility.Hidden, app.Hud.ghostMarker.el.resolvedStyle.visibility, "and the ghost's marker");
            app.Hud.Clean(false);

            session.Rider.IsOnFoot = true;
            app.Rides.Step(1 / 60.0, new Sim.Input());
            Assert.AreEqual(TrialState.idle, trial.state, "off the board ends the run");
            app.Rides.HudFrame(1 / 60f);
            app.DrawMinimap();
            Assert.False(app.Hud.ghostMarker.Shown, "no ghost, no marker");
            Assert.IsNull(app.Minimap.Marks.Route, "no run: no route on the minimap");
            Assert.IsNull(app.Minimap.Marks.Ghost, "nor the ghost");
            Assert.False(view.Route.Walls.Any(w => w.gameObject.activeSelf) || view.Route.FinishBeacon.activeSelf || view.Ghost.Visible,
                "the route and the ghost go with the run");
            Assert.True(view.Enabled, "the gates stay while the mode rides");

            app.BackToMenu();
            Assert.False(view.Enabled, "back on the menu the trial's world is off");
            Assert.False(view.Route.Walls.Any(w => w.gameObject.activeSelf) || view.Ghost.Visible);
        }

        /// <summary>
        /// Challenge with Fire picked in the settings and only a Speed best saved: the panel names the mode while armed, the
        /// Speed best rides as the ghost and its burned path is under the rider, and the finish is saved as Fire's best with
        /// the Speed best's file as it was.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ChallengeIsNamedAndSavedApart()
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
            const string SpeedKey = "ghost:vail:born-free:real", Named = "Challenge · Fire ghost";
            var session = app.Scene.Session;
            var bornFree = Courses.buildCourses(session.Pack.Features, ShippedContract.Value.Course).Find(c => c.id == "born-free");
            app.Saves.setItem(SpeedKey, BestDown(bornFree, session.RiderGround));
            string speed = app.Saves.getItem(SpeedKey);
            app.Settings["ghostStyle"] = "fire";
            app.SettingChanged("ghostStyle");
            app.Settings["ghostAbilities"] = true;
            app.SettingChanged("ghostAbilities");

            Rides(app, Mode.trial);
            BornFree(app);
            var trial = app.Rides.Trial;
            var tuck = new Sim.Input { Tuck = true };
            bool named = false;
            for (int frame = 0; frame < 1200 && trial.state != TrialState.running; frame++)
            {
                app.Rides.Step(1 / 60.0, tuck);
                app.Rides.HudFrame(1 / 60f);
                if (trial.state == TrialState.armed) named |= app.Hud.TrialLines.Contains(Named);
            }
            Assert.AreEqual(TrialState.running, trial.state, "across Born Free's sub-gate the run starts");
            Assert.True(named, "armed, the panel names the mode");
            for (int frame = 0; frame < 60; frame++) app.Rides.Step(1 / 60.0, tuck);
            var ghost = app.Scene.Trial.Ghost;
            Assert.True(ghost.Visible, "the Speed best rides as the ghost");
            Assert.IsNull(trial.best, "with no Challenge best to beat");
            Assert.True(ghost.Trail.Visible, "with its burned path");
            Assert.AreSame(ghost.Patch, session.Rider.SnowPatch, "its path changes the ride");

            // down the course by hand: the trial reads where the rider is
            var r = session.Rider;
            var course = trial.course;
            foreach (double along in course.checkpoints.Append(course.length))
            {
                double[] p = Courses.pointAt(course, along);
                (r.X, r.Y) = (p[0], p[1]);
                trial.update(r, 1 / 60.0, false);
            }
            Assert.AreEqual(TrialState.idle, trial.state, "finished");
            app.Rides.HudFrame(1 / 60f);
            StringAssert.Contains(Named, app.Hud.TrialLines, "the finish names the mode");
            StringAssert.Contains("New best", app.Hud.TrialLines);
            Assert.AreEqual(speed, app.Saves.getItem(SpeedKey), "the Speed best is as it was");
            Assert.NotNull(app.Saves.getItem(SpeedKey + ":challenge:fire"), "Fire has its own");
            app.BackToMenu();
        }

        /// <summary>
        /// A ghost run starts on clean snow: in the Time trial mode, Pause > Restart and T above a course whose best rides
        /// as a ghost clear the rider's tracks; with no best they stay; Free ride keeps them on Restart, and on T with the
        /// Time trials setting on, which puts the gates out and takes them away again.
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
            BornFree(app);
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
            Assert.False(scene.Trial.Enabled, "no gates in Free ride by default");
            app.Settings["timeTrials"] = true;
            app.Rides.ApplySettings("timeTrials");
            Assert.True(scene.Trial.Enabled, "the setting puts the gates out in Free ride");
            Ride(120);
            laid = scene.TrackSections;
            Assert.Greater(laid, 0);
            Assert.That(TrialKey(app), Is.EqualTo(6).Within(1e-6), "T: GameConfig's 6 m run-up above the gate");
            Assert.AreEqual(laid, scene.TrackSections, "Free ride with Time trials on keeps its tracks on T");
            app.Settings["timeTrials"] = false;
            app.Rides.ApplySettings("timeTrials");
            Assert.False(scene.Trial.Enabled, "off again: the gates go");
            app.BackToMenu();
        }

        /// <summary>
        /// the HUD's view of the ghost mid-run: the marker over it with the gap and its speed, the trial panel's live gap,
        /// and the minimap's route and ghost round the rider
        /// </summary>
        static void GhostHudAndMinimap(App app, TimeTrial trial)
        {
            app.Rides.HudFrame(1 / 60f); // Step runs the sim; the HUD draws in the app's frame
            var race = app.Scene.Trial.Race;
            Assert.True(race.Live, "the race against the ghost runs");
            Assert.True(app.Hud.ghostMarker.Shown, "the marker over the ghost");
            Assert.AreEqual(HudText.GhostMarker(race, app.Settings.metric), app.Hud.ghostMarker.Text, "its gap and speed");
            StringAssert.Contains(HudText.GhostGap(race), app.Hud.TrialLines, "the panel's live gap");
            app.DrawMinimap();
            var mini = app.Minimap;
            Assert.True(mini.Shown, "the minimap rides");
            var r = app.Rides.Session.Rider;
            Assert.AreEqual(r.X, mini.Marks.X, 1e-9, "round the rider");
            Assert.AreSame(trial.course.points, mini.Marks.Route, "the run's route");
            var g = app.Scene.Trial.Ghost.Pose;
            Assert.AreEqual(g.x, mini.Marks.Ghost[0], 1e-9, "the ghost's dot");
            Assert.AreEqual(app.Scene.Trial.Ghost.Look.Marker, mini.Marks.GhostColor, "in its style's colour");
            Assert.That(mini.Names, Is.InRange(0, 4), "the nearest lift names, at most 4");
            Assert.IsNull(mini.Marks.Base, "no Outrun: no base");
            Assert.IsNull(mini.Marks.Monsters, "nor monsters");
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

        /// <summary>
        /// the pause menu's Mode picks Born Free: RIDE rides the course nearest the resort start (the Back Bowls on Vail),
        /// and these tests need Born Free's fork with Practice Parkway
        /// </summary>
        static void BornFree(App app) => app.Pause.onAction(PauseAction.trial, "born-free");

        /// <summary>T, and the rider above the nearest course start's gate (it ran, not an early return): metres from it</summary>
        static double TrialKey(App app)
        {
            var r = app.Rides.Session.Rider;
            var c = app.Rides.Trial.nearestStart(r.X, r.Y);
            Assert.NotNull(c, "a course start to go to");
            app.Rides.TrialKey();
            double back = Geom2D.Length(c.start[0] - r.X, c.start[1] - r.Y);
            Assert.That(back, Is.LessThan(7), $"T dropped the rider above {c.name}'s start");
            return back;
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
