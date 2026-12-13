using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// -x -y -h place the rider in the player (TS Session.ts:92-95): -h alone turns the resort start and is no custom start
    /// (TS hasCustomStart), -x -y set from the console move the next ride's start, a map drop-in and Reset to resort start
    /// replace them and clear them (TS rewrites or deletes them in the URL), and switching resort clears them (TS
    /// MainMenu.ts). Each check adds to one list. Play mode, with packs/synth (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class SpawnOptionsTests
    {
        readonly List<string> _failed = new List<string>();

        [SetUp] public void TestProfile() => App.TestProfile = true;

        [TearDown]
        public void PlayerProfile()
        {
            App.TestProfile = false;
            App.NextPack = null;
            GameOptions.Current = null;
        }

        void Check(bool ok, string what)
        {
            if (!ok) _failed.Add(what);
        }

        static void Set(GameOptions o, params string[] words) => Assert.That(o.Apply(words, true), Is.Empty, string.Join(" ", words));

        static string Num(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        [UnityTest, Timeout(600000)]
        public IEnumerator TheSpawnOptionsPlaceTheRider()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            var o = GameOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-h", "90" });
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            yield return MenuLive(app);
            var reset = app.Menu.el.Query<Button>().ToList().Single(b => b.text == "reset to resort start");

            // -h alone: the resort start turned, no custom start
            Check(app.Rides.SpawnPoint == null, "-h alone is no custom start");
            Check(reset.style.display == DisplayStyle.None, "no Reset to resort start for -h alone");
            yield return Ride(app);
            var r = app.Scene.Session.Rider;
            double sx = r.X, sy = r.Y;
            Check(Math.Abs(r.Heading - Math.PI / 2) < 0.05, $"-h 90 heads the rider east (heading {r.Heading:F3})");

            // -x -y from the console: the next ride starts there, -h still heading it
            app.BackToMenu();
            yield return null;
            Set(o, "-x", Num(sx + 40), "-y", Num(sy - 30));
            Check(Near(app.Rides.SpawnPoint, sx + 40, sy - 30, Math.PI / 2), $"-x -y set the spawn ({Show(app.Rides.SpawnPoint)})");
            Check(reset.style.display != DisplayStyle.None, "-x -y are a custom start: Reset shows");
            yield return Ride(app);
            r = app.Scene.Session.Rider;
            Check(Math.Abs(r.X - (sx + 40)) < 3 && Math.Abs(r.Y - (sy - 30)) < 3, $"the ride starts at -x -y (rider at {r.X:F1}, {r.Y:F1})");

            // a map drop-in replaces them and clears them
            app.OpenMap();
            yield return null;
            var map = app.Map;
            map.Toggle3d();
            for (int i = 0; i < 10; i++) yield return null;
            map.mountain.Pick(map.mountain.zones[0]);
            for (float t0 = Time.realtimeSinceStartup; map.mountain.flight != null;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 120, "the flight lands");
                yield return null;
            }
            for (int i = 0; i < 10; i++) yield return null;
            var drop = app.Rides.SpawnPoint;
            Check(drop != null && !Near(drop, sx + 40, sy - 30, Math.PI / 2), $"the drop-in is the new start ({Show(drop)})");
            Check(o.X == null && o.Y == null && o.H == null, $"the drop-in clears -x -y -h ({o})");

            // Reset to resort start: no custom start, the options stay cleared
            app.BackToMenu();
            yield return null;
            Set(o, "-x", Num(sx + 5));
            Submit(reset);
            yield return null;
            Check(app.Rides.SpawnPoint == null && o.X == null, $"Reset to resort start clears the spawn and -x (spawn {Show(app.Rides.SpawnPoint)}, {o})");

            // switching resort leaves the old resort's coordinates behind
            Set(o, "-x", Num(sx + 5), "-y", Num(sy), "-h", "45");
            app.SwitchResort("synth");
            Check(o.X == null && o.Y == null && o.H == null, $"a resort switch clears -x -y -h ({o})");
            yield return null;

            Assert.That(_failed, Is.Empty, string.Join("; ", _failed));
        }

        static IEnumerator MenuLive(App app)
        {
            for (float t0 = Time.realtimeSinceStartup; app.Menu == null || !app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
        }

        static IEnumerator Ride(App app)
        {
            app.Menu.Pick(Mode.free);
            Submit(app.Menu.el.Q<Button>("ride"));
            yield return null;
            yield return null;
        }

        static bool Near(double[] s, double x, double y, double h) =>
            s != null && Math.Abs(s[0] - x) < 1e-6 && Math.Abs(s[1] - y) < 1e-6 && Math.Abs(s[2] - h) < 1e-9;

        static string Show(double[] s) => s == null ? "none" : $"{s[0]:F1}, {s[1]:F1}, {s[2]:F3}";

        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
