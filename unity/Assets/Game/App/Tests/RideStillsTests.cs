using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-478: the production scene's cameras on Born Free, beside U-59's TS stills (docs/compare/unity/cameras/vail-born-free/
    /// ts-cam-*.jpg, CameraStills' script run in the TS game). Only with SBA_STILLS set to a folder (skipped otherwise). Each
    /// shot rides 8 s of 60 Hz frames from the top of Born Free with its camera from the first frame, as CameraStills does
    /// (straight, tucked under 12 m/s), lets the terrain and trees settle round the camera, and writes
    /// prod-cam-&lt;shot&gt;.png. Play mode, on the GPU, needs packs/vail.
    /// </summary>
    public sealed class RideStillsTests
    {
        const double Dt = 1.0 / 60;
        const int Frames = 480;

        // the TS default settings and a fresh saves folder, not this machine's, and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        [UnityTest, Timeout(1800000)]
        public IEnumerator BornFreeCameraStills()
        {
            if (string.IsNullOrEmpty(StillsTests.Dir)) Assert.Ignore("set SBA_STILLS to a folder to shoot the stills");
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            while (app.Menu == null || !app.Menu.ready) yield return null;
            app.enabled = false; // the frames below are the script's, not the devices'
            app.Menu.Pick(Mode.free);
            var button = app.Menu.el.Q<Button>("ride");
            button.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = button; button.SendEvent(e); }
            var scene = app.Scene;
            var start = RunStart.Find(app.Rides.Session.Pack.Features, "Born Free");
            Assert.NotNull(start, "vail has Born Free");
            var input = new Sim.Input();
            foreach (var mode in new[] { CameraMode.chase, CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet })
            {
                app.Rides.Session.Place(start.X, start.Y, start.Heading, start.Groomed);
                scene.LateFrame((float)Dt, RideView.Riding); // the rig, made on the first ride frame
                scene.Rig.mode = scene.Rig.home = mode;
                scene.OnPlaced();
                for (int f = 0; f < Frames; f++)
                {
                    input.Tuck = app.Rides.Session.Rider.Speed < 12;
                    app.Rides.Step(Dt, input);
                    scene.LateFrame((float)Dt, RideView.Riding);
                    yield return null;
                }
                for (float s = Time.realtimeSinceStartup; Time.realtimeSinceStartup - s < 120 && !(scene.Terrain.Settled && scene.Trees.Settled);) yield return null;
                var r = app.Rides.Session.Rider;
                TestContext.WriteLine($"RideStillsTests: {mode} rider x {r.X:F2} y {r.Y:F2} z {r.Z:F2} speed {r.Speed:F2}, terrain settled {scene.Terrain.Settled}, trees settled {scene.Trees.Settled}");
                StillsTests.Shot(Camera.main, $"prod-cam-{mode}");
            }
        }
    }
}
