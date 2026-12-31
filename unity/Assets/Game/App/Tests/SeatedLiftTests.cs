using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// Seated on a chair in the production ride (TS RiderChair, RiderView `seated`, RideFrame's `hold`): from the boarding
    /// frame the rider's own chair carries them with its hanger up to the cable and the line's carrier there hidden, and
    /// half a second on they sit on its seat;
    /// up on the cable the seat is still under them and faces up the line; the chair's swing goes on the drawn rider once a
    /// frame; behind the map the ride carries on; at the top the chair goes and the line's carrier is back. Play mode,
    /// needs packs/vail.
    /// </summary>
    public sealed class SeatedLiftTests
    {
        const double Dt = 1.0 / 60;
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        RideSession Session => _app.Rides.Session;
        RideScene Scene => _app.Scene;

        /// <summary>one ride frame and its LateFrame, as App runs them</summary>
        void Frame(bool e = false)
        {
            _app.Rides.Step(Dt, new Sim.Input(), _app.Rides.Interact(e));
            Scene.LateFrame((float)Dt, RideView.Riding);
        }

        Vector3 Hips() => Scene.RiderBody.GetComponentsInChildren<Transform>().First(t => t.name == "Hips").position;

        void AssertSeatUnderHips(string when)
        {
            var chair = Scene.Chair;
            Assert.True(chair.Shown, $"{when}: the rider's own chair");
            var seat = chair.Root.TransformPoint(0, -(float)LiftRuntime.SEAT_DROP + 0.04f, 0);
            var hips = Hips();
            Assert.That(hips.y - seat.y, Is.EqualTo(0.1f).Within(0.05f), $"{when}: the hips just over the seat");
            Assert.That(new Vector2(hips.x - seat.x, hips.z - seat.z).magnitude, Is.LessThan(0.3f), $"{when}: over it");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator SeatedInTheirOwnChairFromBoardingToTheTop()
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
            _app.enabled = false; // the test runs the ride frames itself until the map
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = ride; ride.SendEvent(ev); }
            Assert.AreEqual(AppState.Ride, _app.State);
            Assert.NotNull(Scene.Chair, "the rider chair built");
            var lifts = Scene.Lifts;
            var lift = lifts.All.First(l => l.kind == LiftKind.chair
                && lifts.BoardableNear(l.bottom[0], l.bottom[1], 2 * LiftRide.BOARD_RANGE).Count == 1);
            Session.Place(lift.bottom[0], lift.bottom[1], Math.Atan2(lift.top[0] - lift.bottom[0], lift.top[1] - lift.bottom[1]), false);
            Frame();
            Frame(e: true);
            Assert.True(Scene.Driver.LiftAirborne, "boarded the chair");
            var r = Session.Rider;

            // boarding: carried by their own chair, the hanger up to the cable, not floating
            Assert.True(Scene.Chair.Shown, "the rider's own chair from the boarding frame");
            Assert.True(Scene.Chair.HangerShown, "in the loading dip the hanger reaches up");
            float cable = WorldFrame.ToUnity(r.X, r.Y, Session.Lift.cableAt(Session.Steps.Alpha)).y;
            Assert.That(Scene.Chair.HangerTop.y, Is.EqualTo(cable).Within(0.05f), "to the cable");
            Assert.That(Scene.Lifts.HiddenCarrier(lift), Is.Not.EqualTo(-1), "the line's carrier at the rider hidden");
            // the pose eases into the seat at the pose blend's rate (TS lerpPose at dt * 10), still in the dip
            for (int i = 0; i < 30; i++) Frame();
            AssertSeatUnderHips("sat down in the dip");
            Assert.True(Scene.Chair.HangerShown, "still in the loading dip");

            for (int i = 0; i < 240; i++) Frame();
            Assert.True(Session.OnLift, "still riding");
            AssertSeatUnderHips("on the cable");
            Assert.False(Scene.Chair.HangerShown, "up on the cable");
            var upLine = new Vector3((float)Math.Sin(r.Heading), 0, (float)Math.Cos(r.Heading));
            var facing = Scene.Chair.Root.rotation * Vector3.back;
            Assert.That(Vector3.Dot(facing, upLine), Is.GreaterThan(0.99f), "the chair faces up the line");

            // the swing goes on once: a LateFrame with no drawing leaves the rider where it is
            var drawn = Scene.RiderBody.position;
            Scene.LateFrame((float)Dt, RideView.Riding);
            Assert.That(Vector3.Distance(drawn, Scene.RiderBody.position), Is.LessThan(1e-5f), "no second swing without a draw");

            // behind the map the lift carries on (TS `hold`)
            double up = Session.Lift.up;
            _app.enabled = true;
            _app.OpenMap();
            for (int i = 0; i < 30; i++) yield return null;
            Assert.AreEqual(AppState.Map, _app.State);
            Assert.True(Session.OnLift, "still on the lift behind the map");
            Assert.That(Session.Lift.up, Is.GreaterThan(up + 0.5), "carried on up the line");
            Assert.True(Scene.Chair.Shown, "seated in their chair behind the map");
            Assert.That(Scene.Sounds.Audio.synth.p[Synth.LIFT], Is.GreaterThan(0.07), "and the lift still hums behind the map");
            _app.Map.Close();
            yield return null;
            _app.enabled = false;

            // at the top the chair goes and the line's carrier is back
            Frame(e: true);
            Assert.False(Session.OnLift, "off at the top");
            Assert.False(Scene.Chair.Shown, "no chair off the lift");
            Assert.AreEqual(-1, Scene.Lifts.HiddenCarrier(lift), "every carrier on the line drawn");
        }
    }
}
