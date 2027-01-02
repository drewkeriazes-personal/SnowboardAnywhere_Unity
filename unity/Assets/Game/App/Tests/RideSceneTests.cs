using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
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
            // the landmarks passed and the toast each left; Vail's start is just above its gateway, so the ride below may pass
            // through it before the check at the end (RIDE added the HUD's handler first, so its toast is up when this one runs)
            var passed = new List<(string name, string toast)>();
            void Seen(string n) => passed.Add((n, app.Hud.el.Q<Label>("toast").text));
            scene.LandmarkPassed += Seen;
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
            // the cameras read the body's bump absorb, drawn at the pose they read
            r.ApplyRenderPose();
            try { Assert.True(scene.Driver.Absorb(r.X, r.Y, out _, out _, out _), "the chase cameras follow the body's bump absorb"); }
            finally { r.RestoreSimPose(); }
            double worstRide = 0, worstDrawn = 0;
            for (float s = Time.time; Time.time - s < 2;)
            {
                yield return null;
                if (!r.OnGround) continue;
                worstRide = Math.Max(worstRide, Math.Abs(r.Z - scene.Session.RiderGround.groundHeight(r.X, r.Y)));
                double drawn = scene.Terrain.SurfaceHeight(r.X, r.Y);
                if (!double.IsNaN(drawn)) worstDrawn = Math.Max(worstDrawn, Math.Abs(r.Z - drawn));
            }
            TestContext.WriteLine($"RideSceneTests: rider off its ground by at most {worstRide:F3} m, off the drawn terrain by {worstDrawn:F3} m");
            Assert.Less(worstRide, 0.05, "the rider is on the ground it rides");
            Assert.Less(worstDrawn, 0.5, "the rider is on the terrain drawn under it");

            // the generated stems round the rider are trunks
            for (float s = Time.realtimeSinceStartup; scene.Stems.SolidCells == 0 && Time.realtimeSinceStartup - s < 120;)
                yield return null;
            Assert.Greater(scene.Stems.SolidCells, 0, "the stand's stems near the rider are solid");

            // the day reaches the snow under the board, on the rock and on the groomers
            var set = app.Settings;
            set["clouds"] = "storm"; set["newSnow"] = "powder"; set["snowDay"] = "spring"; set["timeOfDay"] = 7.0;
            scene.ApplySettings(set, "newSnow");
            yield return null;
            var sw = r.SnowWorld;
            var meta = scene.Session.Pack.Meta;
            Assert.AreEqual((7.0, 1.0, 1.0, Sim.SnowDay.spring), (sw.hour, sw.storm, sw.newSnow, sw.day),
                "the hour, storm, new snow and conditions");
            Assert.AreEqual(meta.ZMin, sw.zLow);
            Assert.That(sw.zHigh, Is.InRange(meta.ZMin, meta.ZMax), "the resort's top, its highest lift");
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSnowCover"), "the new snow buries the rock");
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_TerrainSkied"), "the powder covers the groomers' tracks");
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSpring"), "spring snow on a spring day");
            var sp = scene.Shrubs.Snowpack;
            float over = sp.@override.HasValue ? (float)sp.@override.Value : -1;
            Assert.AreEqual(new Vector4((float)sp.@base, (float)sp.fresh, (float)sp.sun, over), Shader.GetGlobalVector("_TerrainSnowpack"), "the far plants show through the snowpack the shrubs sink into");
            Assert.AreEqual(Sim.Snowpack.snowpackState(2, Sim.SnowDay.spring, 1).fresh, sp.fresh, "the day's new snow on it");
            Assert.AreSame(sp, scene.Session.Ground.Snow, "and the rider's rock lies under the same snowpack");
            Assert.AreEqual(5f, scene.TrackFillRate, "tracks fill in five times faster in a storm");
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainFlat"), "a storm's flat light");
            set["clouds"] = "scattered"; set["newSnow"] = "none"; set["snowDay"] = "mid"; set["timeOfDay"] = 15.0;
            scene.ApplySettings(set, "newSnow");
            yield return null;
            Assert.AreEqual((15.0, 0.0, 0.0, Sim.SnowDay.mid), (sw.hour, sw.storm, sw.newSnow, sw.day), "and back");
            Assert.AreEqual(0.9f, Shader.GetGlobalFloat("_TerrainSkied"), 1e-6f, "skied out by mid-afternoon");
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_TerrainSpring"), "no spring snow mid-winter");
            Assert.AreEqual(1f, scene.TrackFillRate);
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_TerrainFlat"), "and none under scattered cloud");
            Assert.AreEqual(0.35f, scene.Trees.snowLoad, 1e-6f, "a mid-winter February load on the trees (TS treeSnowState)");

            // a storm piles up new snow as you ride (1 per 10 minutes), and the bumps under the board soften with it
            set["clouds"] = "storm";
            scene.ApplySettings(set, "clouds");
            double cover0 = scene.SnowCover;
            float storm0 = Time.time;
            for (int i = 0; i < 30; i++) yield return null;
            double grown = scene.SnowCover - cover0, rate = (Time.time - storm0) / 600.0;
            Assert.That(grown, Is.InRange(rate * 0.5, rate * 1.5), "the storm's new snow grows at 1 per 10 minutes");
            Assert.AreEqual(1 - 0.6 * scene.SnowCover, scene.Terrain.Moguls.Ground.mogulScale, 1e-9, "the sim's bumps follow it every frame");
            Assert.Greater(scene.Trees.snowLoad, 0.35f, "and the trees load up");
            set["clouds"] = "scattered";
            scene.ApplySettings(set, "newSnow");

            // the day a new player gets: flakes lit by the sun, and the moguls hold their size as it snows
            foreach (var k in new[] { "clouds", "newSnow", "snowDay" }) set[k] = SnowboardAnywhere.Game.UI.Settings.Defaults()[k];
            scene.ApplySettings(set, "newSnow");
            for (int i = 0; i < 30; i++) yield return null;
            var vfx = Object.FindAnyObjectByType<SnowVfx>();
            Assert.AreEqual((0.6, 0.0, 0.6, Sim.SnowDay.fresh), (scene.SnowCover, sw.storm, sw.newSnow, sw.day), "sunny snow on 6 in, no deeper");
            Assert.AreEqual(1 - 0.6 * 0.6, scene.Terrain.Moguls.Ground.mogulScale, 1e-9, "the bumps keep 64% of their height");
            Assert.True(scene.Sky.Light.Bluebird, "a blue sky");
            Assert.Greater(vfx.Snow.Count, 0, "flakes falling out of it");
            vfx.LightFlakes(cam.transform.position);
            Assert.AreEqual(1f, vfx.FlakeSun.w, "lit by the sun");
            Assert.AreEqual(1.0, vfx.Dry, "a gust drags its dry snow along");
            Assert.NotNull(vfx.Rock, "and none off bare rock");
            set["snowDay"] = "spring";
            scene.ApplySettings(set, "snowDay");
            Assert.AreEqual(0.0, vfx.Dry, "the sun wets a spring day's");
            set["snowDay"] = "fresh";
            scene.ApplySettings(set, "snowDay");
            set["clouds"] = "flurries";
            scene.ApplySettings(set, "clouds");
            yield return null;
            vfx.LightFlakes(cam.transform.position);
            Assert.AreEqual(Vector4.zero, vfx.FlakeSun, "light snow's flakes keep their grey");
            set["clouds"] = "scattered"; set["newSnow"] = "none"; set["snowDay"] = "mid";
            scene.ApplySettings(set, "newSnow");
            yield return null;

            // FEAT-535: the day runs while riding, and the sun, the light and the day's snow follow the clock
            var clock = scene.Sky.Clock;
            set["dayClock"] = 60.0; // an hour a minute
            scene.ApplySettings(set, "dayClock");
            double el0 = scene.Sky.Light.Elevation;
            float day0 = Time.time;
            for (int i = 0; i < 30; i++) yield return null;
            double ran = clock.Hour(DateTime.UtcNow) - 15;
            Assert.That(ran, Is.InRange((Time.time - day0) / 60 * 0.5, (Time.time - day0) / 60 * 1.5), "an hour a minute");
            Assert.AreEqual(clock.Hour(DateTime.UtcNow), sw.hour, 1e-3, "the day's snow reads the running hour");
            Assert.Less(scene.Sky.Light.Elevation, el0, "the afternoon sun sinks");
            Assert.Less(Vector3.Angle(-scene.Sky.SunDir, RenderSettings.sun.transform.forward), 0.05f, "the light follows it");
            set["timeOfDay"] = SettingsRows.Night;
            scene.ApplySettings(set, "timeOfDay");
            yield return null;
            Assert.AreEqual(1.0, scene.Sky.Light.Night, 1e-6, "Night: the full night");
            Assert.Greater(-RenderSettings.sun.transform.forward.y, 0.2f, "the main light is the moon, above the horizon");
            Assert.AreEqual("clear", Lenses.Resolve("auto", "scattered", Math.Sin(scene.Sky.TrueSunElevation * Math.PI / 180)),
                "Auto still picks the night's lens from the true sun");
            // Golden hour: the start stands in the sun and a ridge's lee does not, and Shadows takes the shade off and gives it back
            set["dayClock"] = 0.0; set["timeOfDay"] = SettingsRows.GoldenHour;
            scene.ApplySettings(set, "timeOfDay");
            yield return null;
            for (float s = Time.realtimeSinceStartup; !(scene.Mountains.Ready && scene.Mountains.Settled(scene.Sky.Light.LightDirPack));)
            {
                Assert.Less(Time.realtimeSinceStartup - s, 60, "the mountains' shade is baked");
                yield return null;
            }
            for (float s = Time.time; Time.time - s < 1.1f;) yield return null; // it has come in
            Assert.Greater(scene.Mountains.Sun(meta.StartX, meta.StartY).Value, 0.9, "the start is lit");
            Assert.Less(scene.Mountains.Sun(-360, 171).Value, 0.1, "the lower Slot is in the ridge's shade");
            float Shade() => Shader.GetGlobalVector("_MountainLight").z;
            Assert.AreEqual(1f, Shade(), 1e-4f, "whole under a clear sky");
            set["shadows"] = false;
            scene.ApplySettings(set, "shadows");
            yield return null;
            Assert.AreEqual(0f, Shade(), "Shadows off");
            Assert.IsNull(scene.Mountains.Sun(-360, 171), "and the spray looks for a ridge itself");
            set["shadows"] = true;
            scene.ApplySettings(set, "shadows");
            yield return null;
            Assert.AreEqual(1f, Shade(), 1e-4f, "back at once");

            set["timeOfDay"] = 15.0;
            scene.ApplySettings(set, "timeOfDay");

            // the props wait for the real ground, which is in round the rider by now
            Assert.IsTrue(scene.Terrain.GroundReady(r.X - 50, r.Y - 50, r.X + 50, r.Y + 50), "the ground round the rider is real");

            // a tile far from the ride goes, the ones under it and at the start stay, and so do the cover's shares alone
            var fine = scene.Session.Pack.Fine;
            var fm = fine.Meta;
            (int x, int y) TileAt(double x, double y) =>
                ((int)Math.Floor((x - fm.MinX) / fine.Size), (int)Math.Floor((y - fm.MinY) / fine.Size));
            var (startX, startY) = scene.Session.PlacedAt;
            (int x, int y) corner = (startX < (fm.MinX + fm.MaxX) / 2 ? fm.TilesX - 1 : 0,
                startY < (fm.MinY + fm.MaxY) / 2 ? fm.TilesY - 1 : 0);
            Assert.True(fine.IsLoaded(corner.x, corner.y) || fine.LoadTile(corner.x, corner.y), "Vail has the tile");
            for (float s = Time.realtimeSinceStartup; fine.IsLoaded(corner.x, corner.y);)
            {
                Assert.Less(Time.realtimeSinceStartup - s, 60, "the far tile is let go");
                yield return null;
            }
            foreach (var at in new[] { TileAt(r.X, r.Y), TileAt(startX, startY) }) Assert.True(fine.IsLoaded(at.x, at.y), "in reach");
            foreach (var level in scene.Session.Pack.Cover.Levels)
                Assert.True(level.Loaded && level.Pixels == null, "the cover's pixels go once both textures are made");

            Assert.AreEqual((float)LensCurve.Vertical(122), rig.fpFov, 0.01f, "the First person field of view setting's default on the rig");
            // C's order: each camera frames the rider; the lens only in first person
            var lens = cam.GetComponent<GoggleLens>();
            foreach (var want in new[] { CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet, CameraMode.free, CameraMode.chase })
            {
                rig.Cycle();
                Assert.AreEqual(want, rig.mode);
                double x = r.X, y = r.Y;
                for (int i = 0; i < 30; i++) yield return null;
                Assert.AreEqual(want == CameraMode.fp, lens.ThroughGoggles, $"{want}: the goggle lens");
                Assert.AreEqual(want == CameraMode.fp, lens.Bend.Bends, $"{want}: the picture curves in first person only");
                var rider = scene.Session.Pose.Position;
                float far = Vector3.Distance(cam.transform.position, rider);
                TestContext.WriteLine($"RideSceneTests: {want} camera {far:F2} m from the rider");
                if (want == CameraMode.free) Assert.AreEqual((x, y), (r.X, r.Y), "the rider stands still in free fly");
                else if (rig.FirstPerson)
                {
                    Assert.True(scene.Driver.Eye(out var eye), "the eye is the head bone's");
                    Assert.Less(Vector3.Distance(cam.transform.position, eye), 0.35f, $"{want}: on the head");
                }
                else Assert.That(far, Is.InRange(1f, 40f), $"{want}: behind the rider");
            }

            // the landmark the rider rides through is toasted (TS HudEvents), once a ride: put there unless it rode through
            if (scene.Landmarks.Count > 0)
            {
                var l = scene.Landmarks[0];
                if (!passed.Exists(p => p.name == l.name))
                {
                    r.X = l.x; r.Y = l.y; r.Z = scene.Session.RiderGround.groundHeight(l.x, l.y);
                    for (int i = 0; i < 3 && !passed.Exists(p => p.name == l.name); i++) yield return null;
                }
                var seen = passed.Find(p => p.name == l.name);
                Assert.AreEqual(l.name, seen.name, "the rider passed through it");
                Assert.That(seen.toast, Does.Contain(l.name), "its name toasted");
            }
            scene.LandmarkPassed -= Seen;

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
