using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// Riding a lift in the production ride (TS RideFrame, RidingState, LiftPickState): E at a Vail chair's loading point
    /// boards it, the day counts the lift, the cameras and the tree brushing see the ride, and E again skips to the top,
    /// where the rider steps off; a trial run ends on a lift; in the zones of two lifts E opens the picker, whose pick
    /// boards; Outrun blocks the skip. E is the Lift action's default. Play mode, needs packs/vail.
    /// </summary>
    public sealed class LiftRideTests
    {
        const double Dt = 1.0 / 60;
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        IEnumerator Boot(Mode m)
        {
            SceneManager.LoadScene("Main");
            yield return null;
            _app = UnityEngine.Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (_app.Menu == null || !_app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            _app.enabled = false; // the test runs the ride frames itself
            _app.Menu.Pick(m);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State, $"RIDE on {m} rides");
            Assert.NotNull(_app.Scene.Lifts, "the lifts built");
        }

        RideSession Session => _app.Rides.Session;

        void Step(bool e = false, Sim.Input input = null) => _app.Rides.Step(Dt, input ?? new Sim.Input(), _app.Rides.Interact(e));

        /// <summary>a chair whose loading point no other lift's zone reaches</summary>
        LiftRuntime LoneChair() => _app.Scene.Lifts.All.First(l => l.kind == LiftKind.chair
            && _app.Scene.Lifts.BoardableNear(l.bottom[0], l.bottom[1], 2 * LiftRide.BOARD_RANGE).Count == 1);

        void AtLoading(LiftRuntime l)
        {
            double dx = l.top[0] - l.bottom[0], dy = l.top[1] - l.bottom[1];
            Session.Place(l.bottom[0], l.bottom[1], Math.Atan2(dx, dy), false);
            Step();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator RidesAChairAndSkipsToTheTop()
        {
            yield return Boot(Mode.free);
            var lift = LoneChair();
            AtLoading(lift);
            Assert.True(Session.Lift.canBoard, $"at {lift.feature.Name}'s loading point, at rest: boardable");
            int lifts = _app.Rides.RunStats.day.lifts;
            Step(e: true);
            var driver = _app.Scene.Driver;
            Assert.True(Session.OnLift && driver.OnLift && driver.LiftAirborne, "E boards the chair, and the cameras see it");
            Assert.AreSame(lift, Session.Lift.lift);
            Assert.False(driver.Brushing, "no tree brushing on a chair");
            Assert.AreEqual(lifts + 1, _app.Rides.RunStats.day.lifts, "the day counts the lift");
            for (int i = 0; i < 180; i++) Step();
            var r = Session.Rider;
            Assert.True(Session.OnLift, "still riding");
            Assert.That(r.Z - Session.Ground.groundHeight(r.X, r.Y), Is.GreaterThan(2), "up on the cable past the loading dip");
            Step(e: true);
            Assert.False(Session.OnLift || Session.Lift.riding, "E again: off at the top");
            Assert.That(Geom2D.Length(r.X - lift.top[0], r.Y - lift.top[1]), Is.LessThan(75), "beside the top station");
            Assert.True(driver.Brushing, "riding again");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ATrialRunEndsOnALift()
        {
            yield return Boot(Mode.trial);
            var trial = _app.Rides.Trial;
            var tuck = new Sim.Input { Tuck = true };
            for (int frame = 0; frame < 1200 && trial.state != TrialState.running; frame++) Step(input: tuck);
            Assert.AreEqual(TrialState.running, trial.state, "out of the start gate the run starts");
            var lift = LoneChair();
            double dx = lift.top[0] - lift.bottom[0], dy = lift.top[1] - lift.bottom[1];
            Session.Place(lift.bottom[0], lift.bottom[1], Math.Atan2(dx, dy), false);
            Session.Rider.Speed = 0; // the run's speed would be too fast to board
            Step(e: true);
            Assert.True(Session.OnLift, "boarded");
            Assert.AreEqual(TrialState.idle, trial.state, "on a lift the run ends (TS 'On a lift')");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TwoLiftsOpenThePicker()
        {
            yield return Boot(Mode.free);
            var all = _app.Scene.Lifts.All;
            var pair = all.SelectMany(a => all.Where(b => b != a).Select(b => (a, b)))
                .FirstOrDefault(p => Geom2D.Length(p.a.bottom[0] - p.b.bottom[0], p.a.bottom[1] - p.b.bottom[1]) < LiftRide.BOARD_RANGE);
            if (pair.a == null) Assert.Ignore("no two Vail lifts load within 28 m of each other");
            Session.Place((pair.a.bottom[0] + pair.b.bottom[0]) / 2, (pair.a.bottom[1] + pair.b.bottom[1]) / 2, 0, false);
            Step();
            var lr = Session.Lift;
            Assert.That(lr.choices.Count, Is.GreaterThanOrEqualTo(2), "in both zones");
            Assert.False(_app.Rides.Interact(true), "E does not board here");
            Assert.True(_app.Rides.LiftPicking && _app.Hud.liftPicker.IsOpen, "it opens the picker");
            var first = lr.choices[0];
            _app.Hud.liftPicker.PickFocused();
            Assert.False(_app.Rides.LiftPicking, "the pick closes it");
            Assert.True(lr.riding, "and boards");
            Assert.AreSame(first, lr.lift, "the nearest, focused first");
            Assert.False(_app.Rides.Interact(true), "the pick's own E is not a skip");
            Step();
            Assert.True(Session.OnLift, "carried");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator OutrunBlocksTheSkip()
        {
            yield return Boot(Mode.outrun);
            var lift = LoneChair();
            AtLoading(lift);
            Step(e: true);
            Assert.True(Session.OnLift, "a chase still boards");
            Assert.False(_app.Rides.Interact(true), "but no skip to the top while it runs (TS Modes.liftSkipBlocked)");
        }

        [Test]
        public void ELiftsByDefault()
        {
            string file = Path.Combine(Application.dataPath, "Game", "Ride", "Ride.inputactions");
            var asset = InputActionAsset.FromJson(File.ReadAllText(file));
            try
            {
                var paths = asset.FindAction("Ride/Lift", true).bindings.Select(b => b.path).ToList();
                string e = Settings.DEFAULT_KEYS.First(k => k.action == "lift").codes[0];
                Assert.Contains(Bindings.KeyPath(e), paths, "the settings' default key, E");
                Assert.Contains("<Gamepad>/buttonNorth", paths, "Triangle / Y");
                Assert.True(Bindings.RIDE.Any(a => a.action == "Lift" && a.ts == "lift"), "it rebinds with the settings");
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }
    }
}
