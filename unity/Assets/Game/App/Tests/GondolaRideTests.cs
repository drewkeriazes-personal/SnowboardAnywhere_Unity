using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// Mid-ride in a gondola in the production ride (TS tools/gondolacheck.mjs 3 and 4): the first person and helmet cam
    /// eyes are inside the rider's cabin at seated head height, also looking round as far as free look goes; the chase
    /// camera is outside it; no snow spray comes off the seated rider. The cabin, bench and rack are RiderChairTests and
    /// RiderSeatedTests; the step out on foot is dotnet's LiftUnloadTests. Play mode, needs packs/vail (its gondolas).
    /// </summary>
    public sealed class GondolaRideTests
    {
        const double Dt = 1.0 / 60;
        /// <summary>
        /// the cabin in its grip's frame (LiftKit.Cabin): walls at x +-1.1 and z +-1.3, the floor's top at -3.7, the
        /// ceiling lining under the window head at -1.48
        /// </summary>
        const float HalfW = LiftKit.Cabin.W / 2, HalfD = LiftKit.Cabin.D / 2, Floor = LiftKit.Cabin.FloorY, Ceiling = -1.48f;
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        RideSession Session => _app.Rides.Session;
        RideScene Scene => _app.Scene;

        /// <summary>one ride frame and its LateFrame, as App runs them</summary>
        void Frame()
        {
            _app.Rides.Step(Dt, new Sim.Input(), _app.Rides.Interact(false));
            Scene.LateFrame((float)Dt, RideView.Riding);
        }

        /// <summary>the camera in the rider's cabin's frame (origin at its grip)</summary>
        Vector3 InCabin() => Scene.Chair.Root.InverseTransformPoint(Scene.Rig.camera.transform.position);

        [UnityTest, Timeout(900000)]
        public IEnumerator EyesInTheCabinChaseOutsideAndNoSpray()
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
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = ride; ride.SendEvent(ev); }
            Assert.AreEqual(AppState.Ride, _app.State);
            var lift = Scene.Lifts.All.FirstOrDefault(l => l.kind == LiftKind.gondola);
            Assert.NotNull(lift, "the pack has a gondola");
            Assert.NotNull(Session.Trees.Cut, "the trees cut from the lifts' way are not solid either");
            Session.Place(lift.bottom[0], lift.bottom[1], Math.Atan2(lift.top[0] - lift.bottom[0], lift.top[1] - lift.bottom[1]), false);
            Frame();
            Assert.True(Session.Lift.boardLift(Session.Rider, lift), "boards the gondola");
            Session.Lift.up = lift.RideLength * 0.5; // mid-ride, up on the cable

            var spray = Scene.GetComponentInChildren<SnowVfx>().Spray;
            int spawned = spray.Spawned;
            for (int i = 0; i < 90; i++) Frame();
            Assert.True(Session.OnLift && Scene.Chair.Shown, "riding in the cabin");
            Assert.AreEqual(spawned, spray.Spawned, "no snow spray off the seated rider in 1.5 s");

            // the eyes, straight ahead and looking right, left, down and up as far as free look goes
            var looks = new[] { (0f, 0f), (2000f, 0f), (-4000f, 0f), (2000f, -2000f), (0f, 4000f) };
            foreach (var mode in new[] { CameraMode.fp, CameraMode.helmet })
            {
                Scene.RideCamera.SetMode(mode);
                for (int i = 0; i < 10; i++) Frame();
                var seen = new List<Vector3>();
                foreach (var (dx, dy) in looks)
                {
                    Frame();
                    Scene.Rig.Frame((float)Dt, new CameraInput { looking = true, lookDx = dx, lookDy = dy });
                    seen.Add(InCabin());
                }
                string list = string.Join(" ", seen.Select(p => p.ToString("F2")));
                Assert.True(seen.All(p => Mathf.Abs(p.x) < HalfW - 0.05f && Mathf.Abs(p.z) < HalfD - 0.05f
                    && p.y > Floor + 0.9f && p.y < Ceiling - 0.05f), $"{mode}: the eye stays inside the cabin, looking round too: {list}");
                float head = seen[0].y - Floor;
                Assert.That(head, Is.InRange(1.0f, 1.5f), $"{mode}: the eye at seated head height above the floor");
            }

            // the chase camera, settled behind the cabin
            Scene.RideCamera.SetMode(CameraMode.chase);
            for (int i = 0; i < 240; i++) Frame();
            Assert.True(Session.OnLift, "still riding");
            var c = InCabin();
            Assert.True(Mathf.Abs(c.x) > HalfW || Mathf.Abs(c.z) > HalfD || c.y > -1.2f || c.y < Floor - 0.1f,
                $"the chase camera is outside the cabin: {c:F2}");
        }
    }
}
