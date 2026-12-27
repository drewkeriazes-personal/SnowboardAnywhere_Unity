using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// In a storm the map's mountain view draws the weather as overcast, so the resort shows from km out: the far plane at
    /// <see cref="EyeCamera.Far"/>, no whiteout, no falling snow. Back to the 2D map, closing the map and a drop-in each put the
    /// storm back as it was (1200 m far plane, its fog, every flake), and the ride keeps the storm's snow throughout. Play
    /// mode, on the GPU, with packs/vail (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class MapStormTests
    {
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        App app;
        SkyRig sky;
        SnowVfx vfx;

        [UnityTest, Timeout(900000)]
        public IEnumerator MountainViewSeesThroughTheStorm()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            app.Menu.Pick(Mode.free);
            using (var e = NavigationSubmitEvent.GetPooled()) { var b = app.Menu.el.Q<Button>("ride"); e.target = b; b.SendEvent(e); }
            yield return null;
            Assert.AreEqual(AppState.Ride, app.State);
            var scene = app.Scene;
            sky = scene.Sky;
            vfx = Object.FindAnyObjectByType<SnowVfx>();
            Assert.NotNull(vfx, "the scene's snow");
            var set = app.Settings;
            set["clouds"] = "storm";
            scene.ApplySettings(set, "clouds");
            yield return Frames();
            AssertStorm("riding in a storm");

            var map = app.Map;
            app.OpenMap();
            yield return null;
            map.Toggle3d();
            yield return Frames();
            AssertOverview("the mountain view");
            Assert.AreEqual(5f, scene.TrackFillRate, "the ride keeps the storm's snow under the map");
            scene.ApplySettings(set, "clouds");
            yield return Frames();
            AssertOverview("the weather set again while the view is up");

            map.Toggle3d();
            yield return Frames();
            Assert.True(map.open);
            AssertStorm("back to the 2D map");

            map.Toggle3d();
            yield return Frames();
            AssertOverview("the mountain view again");
            map.Close();
            yield return Frames();
            Assert.AreEqual(AppState.Ride, app.State);
            AssertStorm("the map closed");

            app.OpenMap();
            yield return Frames();
            Assert.True(map.mountain.on, "M reopens the mountain view the map was closed in");
            AssertOverview("the mountain view for a drop");
            map.mountain.Pick(map.mountain.zones[0]);
            t0 = Time.realtimeSinceStartup;
            while (map.mountain.flight != null) { Assert.Less(Time.realtimeSinceStartup - t0, 120, "the flight lands"); yield return null; }
            yield return Frames();
            Assert.AreEqual(AppState.Ride, app.State, "the drop hands back to riding");
            AssertStorm("dropped in");
        }

        /// <summary>
        /// a few frames, then the main camera rendered once: the sky sets its far plane as it renders, and batchmode renders
        /// no camera by itself
        /// </summary>
        static IEnumerator Frames()
        {
            for (int i = 0; i < 3; i++) yield return null;
            var cam = Camera.main;
            var rt = new RenderTexture(64, 36, 24);
            cam.targetTexture = rt;
            try { cam.Render(); }
            finally { cam.targetTexture = null; rt.Release(); Object.Destroy(rt); }
        }

        void AssertStorm(string when)
        {
            Assert.False(sky.Overview, when);
            Assert.True(sky.Light.Storm, $"{when}: the storm's whiteout");
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainFlat"), $"{when}: flat light on the snow");
            Assert.AreEqual((float)Weather.StormFar, Camera.main.farClipPlane, $"{when}: the storm's far plane");
            Assert.Greater(vfx.Snow.Count, 0, $"{when}: the falling snow");
        }

        void AssertOverview(string when)
        {
            Assert.True(sky.Overview, when);
            Assert.AreEqual(Cover.Storm, sky.Cover, $"{when}: the setting stays a storm");
            Assert.False(sky.Light.Storm, $"{when}: no whiteout");
            Assert.True(sky.Light.Overcast, $"{when}: drawn as overcast");
            Assert.AreEqual(0.85f, Shader.GetGlobalFloat("_TerrainFlat"), $"{when}: overcast's flat light");
            Assert.AreEqual(EyeCamera.Far, Camera.main.farClipPlane, $"{when}: the far plane reaches the resort");
            Assert.AreEqual(0, vfx.Snow.Count, $"{when}: no flakes round the camera");
        }
    }
}
