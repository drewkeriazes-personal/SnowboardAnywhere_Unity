using System;
using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-478: RIDE from the menu plays in the production scene (<see cref="RideScene"/>): U-41's terrain with the moguls
    /// and wells, the trees, the sky with URP post-processing off, the rider's body, the ride camera. The rider stays on the
    /// ground it rides and on the terrain drawn under it; C's order of cameras each frames the rider (first person and the
    /// helmet cam on the head bone, the goggle lens in first person only), and the rider stands still in free fly. Play
    /// mode, on the GPU, with packs/vail (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class RideSceneTests
    {
        // the TS default settings and a fresh saves folder, not this machine's, and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        [UnityTest, Timeout(600000)]
        public IEnumerator RideIsTheProductionScene()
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
            var scene = app.Scene;
            Assert.NotNull(scene, "App made the ride scene");
            Assert.NotNull(scene.Terrain.Moguls, "the production terrain");
            Assert.NotNull(scene.Terrain.Wells, "the tree wells are in the terrain");
            Assert.AreSame(scene.Terrain.Moguls.Ground, scene.Session.Ground, "the rider rides the terrain's ground (moguls, wells)");
            Assert.NotNull(scene.Sky.Sun, "the sky's sun");
            var cam = Camera.main;
            Assert.False(cam.GetUniversalAdditionalCameraData().renderPostProcessing, "URP post-processing is off (the atmosphere pass tone maps)");
            Assert.False(scene.RiderBody.gameObject.activeSelf, "no rider on the menu");

            app.Menu.Pick(Mode.free);
            Submit(app.Menu.el.Q<Button>("ride"));
            yield return null;
            Assert.AreEqual(AppState.Ride, app.State);
            for (float s = Time.time; Time.time - s < 2;) yield return null;
            var rig = scene.Rig;
            Assert.NotNull(rig, "the ride camera's rig");
            Assert.AreEqual(CameraMode.chase, rig.mode, "Settings > Camera's default");
            Assert.True(scene.RiderBody.gameObject.activeSelf, "the rider's body");
            Assert.Greater(scene.Trees.LiveTrees, 0, "trees round the rider");

            // on the ground it rides, and on the terrain drawn under it
            var r = app.Rides.Session.Rider;
            double worstRide = 0, worstDrawn = 0;
            for (float s = Time.time; Time.time - s < 2;)
            {
                yield return null;
                if (!r.onGround) continue;
                worstRide = Math.Max(worstRide, Math.Abs(r.z - scene.Session.RiderGround.groundHeight(r.x, r.y)));
                double drawn = scene.Terrain.SurfaceHeight(r.x, r.y);
                if (!double.IsNaN(drawn)) worstDrawn = Math.Max(worstDrawn, Math.Abs(r.z - drawn));
            }
            TestContext.WriteLine($"RideSceneTests: rider off its ground by at most {worstRide:F3} m, off the drawn terrain by {worstDrawn:F3} m");
            Assert.Less(worstRide, 0.05, "the rider is on the ground it rides");
            Assert.Less(worstDrawn, 0.5, "the rider is on the terrain drawn under it");

            // C's order: each camera frames the rider; the lens only in first person
            var lens = cam.GetComponent<GoggleLens>();
            foreach (var want in new[] { CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet, CameraMode.free, CameraMode.chase })
            {
                rig.Cycle();
                Assert.AreEqual(want, rig.mode);
                double x = r.x, y = r.y;
                for (int i = 0; i < 30; i++) yield return null;
                Assert.AreEqual(want == CameraMode.fp, lens.ThroughGoggles, $"{want}: the goggle lens");
                var rider = scene.Session.Pose.Position;
                float far = Vector3.Distance(cam.transform.position, rider);
                TestContext.WriteLine($"RideSceneTests: {want} camera {far:F2} m from the rider");
                if (want == CameraMode.free) Assert.AreEqual((x, y), (r.x, r.y), "the rider stands still in free fly");
                else if (rig.FirstPerson)
                {
                    Assert.True(scene.Driver.Eye(out var eye), "the eye is the head bone's");
                    Assert.Less(Vector3.Distance(cam.transform.position, eye), 0.35f, $"{want}: on the head");
                }
                else Assert.That(far, Is.InRange(1f, 40f), $"{want}: behind the rider");
            }

            app.BackToMenu();
            yield return null;
            yield return null;
            Assert.False(scene.RiderBody.gameObject.activeSelf, "the rider leaves with the ride");
            Assert.False(lens.ThroughGoggles, "no lens on the menu");
        }

        /// <summary>Enter / Space / Cross on a focused button: the same path a keyboard or pad takes</summary>
        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
