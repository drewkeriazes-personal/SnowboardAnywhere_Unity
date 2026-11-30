using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// U-63 stills, beside the TS ones (tools/peopleshot.mjs, tools/outruncheck.mjs). Only with SBA_STILLS set to a folder
    /// (skipped otherwise): the people peopleshot settles first on vail (a centre pair and a sitter on Windisch Way, a
    /// side pair on Bwana), each from its `near` chase view (the rider 7 m up the fall line and 3 m aside, facing down it)
    /// and its `close-side` eye view (6 m off, pitch -4, fov 45, eye 1.3), as peopleshot frames them. The monster's still
    /// is OutrunRunTests', with the same variable. Play mode, on the GPU, needs packs/vail.
    /// </summary>
    public sealed class StillsTests
    {
        // the TS default settings and a fresh saves folder, not this machine's (stance, jump mode, a map drop-in...), and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        public static string Dir => Environment.GetEnvironmentVariable("SBA_STILLS");

        /// <summary>render `cam` at 1280x720 into dir/name.png</summary>
        public static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var was = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = was;
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            rt.Release();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator PeopleStills()
        {
            if (string.IsNullOrEmpty(Dir)) Assert.Ignore("set SBA_STILLS to a folder to shoot the stills");
            SceneManager.LoadScene("Main");
            yield return null;
            var app = UnityEngine.Object.FindAnyObjectByType<App>();
            while (app.Menu == null || !app.Menu.ready) yield return null;
            app.enabled = false;
            app.Menu.Pick(Mode.free);
            var ride = app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            var cam = Camera.main;
            var pack = app.Rides.Session.Pack;
            foreach (var (id, label) in new[] { ("1.1", "pair-centre"), ("12.1", "pair-side"), ("1.0", "sitter") })
            {
                var s = app.Rides.People.spots.Find(q => q.plan.id == id);
                OutrunRunTests.Preload(pack, s.plan.x, s.plan.y, 200);
                for (int i = 0; i < 20 && s.mesh == null; i++) app.Rides.People.Maintain(s.plan.x, s.plan.y);
                Assert.AreEqual(StaticPeople.State.placed, s.state, $"{label} {id} settles");
                Assert.NotNull(s.mesh, $"{label} {id} is drawn");
                // near: the chase camera with the rider uphill of it on the fall line, a little aside, facing down the fall line
                double h = Math.Atan2(s.fx, s.fy), nx = s.fy, ny = -s.fx;
                double x = s.x - s.fx * 7 + nx * 3, y = s.y - s.fy * 7 + ny * 3;
                for (int f = 0; f < 90; f++)
                {
                    app.Rides.Session.Place(x, y, h, true);
                    app.Rides.Step(1.0 / 60, new Sim.Input { brake = true });
                    yield return null;
                }
                Shot(cam, $"unity-{label}-near");
                // close side: the eye camera 6 m to its side, looking at it
                double ex = s.x - s.fy * 6, ey = s.y + s.fx * 6;
                EyeCamera.Place(cam, new EyePose { x = ex, y = ey, h = Math.Atan2(s.x - ex, s.y - ey) * 180 / Math.PI, pitch = -4, fov = 45, eye = 1.3 }, app.Rides.Session.Stream.GroundNow);
                for (int f = 0; f < 60; f++) yield return null;
                Shot(cam, $"unity-{label}-close-side");
            }
        }
    }
}
