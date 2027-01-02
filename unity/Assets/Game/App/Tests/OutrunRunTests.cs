using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Tests;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// U-63 done-when, "Outrun playable end to end": Main.unity boots, RIDE on Outrun with a fixed seed starts the run at
    /// the pack's start (meta.start, the Back Bowls gateway), and the app's own ride frame (App.Step, 1/60 s, a scripted
    /// rider: tuck, a few turns, then a brake to a stop) plays it through the countdown, the head start, the spawn, the
    /// chase and the catch, then the eat sequence to the EATEN card. fixtures/outrun/vail-outrun.json is the same run in TS
    /// (sim/Outrun.ts stepped as the port steps it, on the rider's 1/120 s step with the port's crumb timer patched in,
    /// sim/Rider.ts, world/StaticPeople.ts and the
    /// gateway's posts as world/Landmarks.ts adds and seats them, in Node, frame for frame in TS RideFrame.update's order,
    /// the rider's snow world as RideFrame.snowDay sets it, dropped in at meta.start; the scripts are in the PRs that
    /// recorded it): the phase, clocks, score, rider and monsters every 30 frames, the events, and the end must match.
    /// The run is heard too: the chase sounds' log holds the countdown, the roars and steps, the music stages and the
    /// eat's cues, and the music is back once the run ends. Play mode, needs packs/vail.
    /// </summary>
    public sealed class OutrunRunTests
    {
        // the TS default settings and a fresh saves folder, not this machine's (stance, jump mode, a map drop-in...), and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        static Sim.Input Script(double t) => new Sim.Input
        {
            Steer = t >= 6 && t < 16 ? 0.35 * Math.Sin((t - 6) * 0.9) : 0, Tuck = t >= 3 && t < 12, Brake = t >= 16,
        };

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => (double)o;

        [UnityTest, Timeout(900000)]
        public IEnumerator RunMatchesTs()
        {
            var want = FixtureJson.File(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "outrun", "vail-outrun.json")));
            SceneManager.LoadScene("Main");
            yield return null;
            var app = UnityEngine.Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            app.Rides.OutrunSeed = (uint)D(want["seed"]);
            // the TS rider rolls edge to edge at TS's rate, which only Classic keeps (the golden traces ride it too)
            app.Settings["snowTriggers"] = "classic";
            app.Rides.ApplySettings("snowTriggers");
            app.enabled = false; // the test runs the ride frames itself
            app.Menu.Pick(Mode.outrun);
            var ride = app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, app.State, "RIDE on Outrun rides");
            Assert.True(app.Rides.Outrun.active, "the run is on");
            var start = (Dictionary<string, object>)want["start"];
            Assert.That(app.Rides.Session.Rider.X, Is.EqualTo(D(start["x"])).Within(1e-9), "starts where TS does");
            Assert.That(app.Rides.Session.Rider.Y, Is.EqualTo(D(start["y"])).Within(1e-9), "starts where TS does");
            Assert.That(app.Rides.Session.Rider.Heading, Is.EqualTo(D(start["heading"])).Within(1e-9), "facing as TS does");

            // the tiles TS had in: the fine heights, mask and moguls within fineR of the start
            Preload(app.Rides.Session.Pack, D(start["x"]), D(start["y"]), D(want["fineR"]));

            var rows = L(want["rows"]);
            var events = L(want["events"]);
            var end = (Dictionary<string, object>)want["end"];
            int endFrame = (int)D(end["frame"]), row = 0, seenMonster = 0;
            // the mode's news, as it logs it ("Outrun: <kind> at <time> s")
            var got = new List<(string kind, double time)>();
            void Log(string msg, string trace, LogType type)
            {
                var m = System.Text.RegularExpressions.Regex.Match(msg, @"^Outrun: (\w+) at ([0-9.]+) s$");
                if (m.Success) got.Add((m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)));
            }
            Application.logMessageReceived += Log;
            var heard = app.Scene.Chase.Audio.Log = new List<object[]>();
            double dt = D(want["dt"]), worst = 0;
            for (int frame = 0; frame <= endFrame; frame++)
            {
                app.Rides.Step(dt, Script(frame * dt));
                if (frame == endFrame - 60 && !string.IsNullOrEmpty(StillsTests.Dir) && app.Rides.Outrun.nearest != null)
                {
                    // mid chase, a second before the catch: the eye camera at the rider (eye 2.5 m, pitch -5, fov 60) turned to the
                    // monster, as the TS still in U-63's PR frames it
                    var cam = Camera.main;
                    var m = app.Rides.Outrun.nearest;
                    double rx = app.Rides.Session.Rider.X, ry = app.Rides.Session.Rider.Y;
                    World.EyeCamera.Place(cam, new World.EyePose { x = rx, y = ry, h = Math.Atan2(m.x - rx, m.y - ry) * 180 / Math.PI, pitch = -5, fov = 60, eye = 2.5 }, app.Rides.Session.Stream.GroundNow);
                    StillsTests.Shot(cam, "unity-monster-chase");
                }
                if (frame == endFrame - 30)
                {
                    // the player in first person when caught: the rig made as LateUpdate makes it, the rider drawn for fp
                    app.Scene.LateFrame((float)dt, Riding.RideView.Riding);
                    app.Scene.Rig.mode = Cameras.CameraMode.fp;
                }
                var o = app.Rides.Outrun;
                if (frame % 30 == 0)
                {
                    var w = L(rows[row++]);
                    string at = $"frame {frame}";
                    Assert.That(o.phase.ToString(), Is.EqualTo(w[1]), $"{at}: phase");
                    Assert.That(o.t, Is.EqualTo(D(w[2])).Within(1e-5), $"{at}: t");
                    Assert.That(o.time, Is.EqualTo(D(w[3])).Within(1e-5), $"{at}: time");
                    Assert.That(o.closeCalls, Is.EqualTo((int)D(w[5])), $"{at}: close calls");
                    var s = app.Rides.Session.Rider;
                    foreach (var (name, v, k) in new[] { ("score", o.score, 4), ("x", s.X, 7), ("y", s.Y, 8), ("z", s.Z, 9), ("speed", s.Speed, 10) })
                    {
                        worst = Math.Max(worst, Math.Abs(v - D(w[k])));
                        Assert.That(v, Is.EqualTo(D(w[k])).Within(1e-3), $"{at}: {name}");
                    }
                    var ms = L(w[11]);
                    Assert.That(o.monsters.Count, Is.EqualTo(ms.Count), $"{at}: monsters");
                    for (int i = 0; i < ms.Count; i++)
                    {
                        var q = L(ms[i]);
                        Assert.That(o.monsters[i].mode.ToString(), Is.EqualTo(q[1]), $"{at}: monster mode");
                        Assert.That(o.monsters[i].x, Is.EqualTo(D(q[2])).Within(1e-3), $"{at}: monster x");
                        Assert.That(o.monsters[i].y, Is.EqualTo(D(q[3])).Within(1e-3), $"{at}: monster y");
                        worst = Math.Max(worst, Math.Max(Math.Abs(o.monsters[i].x - D(q[2])), Math.Abs(o.monsters[i].y - D(q[3]))));
                    }
                    if (ms.Count > 0) seenMonster = Math.Max(seenMonster, app.Rides.Monsters.Shown);
                    yield return null; // draw a frame now and then
                }
            }
            var or = app.Rides.Outrun;
            Assert.That(or.phase.ToString(), Is.EqualTo(end["phase"]), "ends as TS");
            Assert.That(or.time, Is.EqualTo(D(end["time"])).Within(1e-5), "at TS's time");
            Assert.That(or.score, Is.EqualTo(D(end["score"])).Within(1e-3), "with TS's score");
            Application.logMessageReceived -= Log;
            Assert.That(got.Count, Is.EqualTo(events.Count), "as many events as TS: " + string.Join(" ", got));
            for (int i = 0; i < events.Count; i++)
            {
                var e = L(events[i]);
                Assert.That(got[i].kind, Is.EqualTo(e[1]), $"event {i}");
                Assert.That(got[i].time, Is.EqualTo(D(e[3])).Within(0.006), $"event {i} ({e[1]}) time"); // logged to 0.01 s
            }
            Assert.Greater(seenMonster, 0, "the monster is drawn in the chase");
            Assert.Greater(app.Rides.Monsters.Prints, 0, "its big prints are on the snow");
            long sprayed = app.Scene.Puffs.Emitted;
            Assert.Greater(sprayed, 0, "and snow off its feet");
            // caught: the eat sequence, then the EATEN card; after each frame's LateUpdate the camera is the eat's, high in
            // front of the monster looking down at it, whatever the rig (TS OutrunMode.afterCamera), and the rider is drawn whole
            var eat = app.Rides.Eat;
            Assert.True(eat.active, "caught starts the eat sequence");
            float clock0 = 0;
            app.Scene.Rig.mode = Cameras.CameraMode.fp; // whose curve, torso and lens the eat's picture must not take
            for (int i = 0; i < 60 * 8 && app.Rides.OutrunCard == null; i++) {
                app.Rides.Step(dt, Script(99));
                if (i == 0) clock0 = eat.Clock;
                app.Scene.LateFrame((float)dt, Riding.RideView.Riding);
                if (i < 20 || i % 30 == 0) EatCamera(app, eat, $"eat frame {i}");
                if (i == 20) Assert.That(eat.Clock - clock0, Is.EqualTo(0.1f).Within(1e-4f), "the first half second at 0.3x");
                if (i == 90 && !string.IsNullOrEmpty(StillsTests.Dir)) StillsTests.Shot(Camera.main, "unity-monster-eat");
                if (i % 10 == 0) yield return null;
            }
            StringAssert.StartsWith("Outrun: EATEN", app.Rides.OutrunCard, "the end card");
            Assert.AreEqual(sprayed + 60 + 80 + 70 + 20, app.Scene.Puffs.Emitted, "the rip's snow and confetti, the burp, the board landing");
            Assert.True(eat.BoardStuck, "the spat board stuck in the snow");
            Assert.NotNull(eat.Top, "Outrun gentle off (the default): the rider torn in half at the rip");
            Assert.False(eat.Top.gameObject.activeSelf || eat.Legs.gameObject.activeSelf, "both halves eaten by the card");
            bool Heard(string what, object arg, int at = 1) =>
                heard.Exists(h => (string)h[0] == what && (arg == null || Equals(h[at], arg)));
            Assert.That(heard.FindAll(h => (string)h[0] == "tone" && Equals(h[2], 880.0)).Count, Is.EqualTo(3), "3, 2, 1 beeps");
            Assert.True(Heard("tone", 1320.0, 2), "the go");
            Assert.True(Heard("roar", "wake"), "it wakes roaring");
            Assert.True(Heard("tone", 48.0, 2), "its gallop");
            Assert.True(Heard("stage", null), "the music stages follow the distance");
            Assert.True(Heard("roar", "angry"), "the grab's roar");
            Assert.True(Heard("tone", 700.0, 2), "the rip's pop");
            Assert.True(Heard("tone", 330.0, 2), "the gulp");
            Assert.True(Heard("tone", 500.0, 2), "the spit");
            Assert.True(Heard("burp", null), "the burp");
            Assert.True(Heard("tone", 1100.0, 2), "the caught sting");
            Assert.True(app.Scene.Music.Held || !app.Scene.Music.builtinPlaying, "caught: the music scratched to a stop");
            TestContext.WriteLine($"{or.phase} at {or.time:F3} s (TS {D(end["time"]):F3}), score {or.score:F3} (TS {D(end["score"]):F3}); worst position or score difference {worst:E2}; people placed {app.Rides.People.Placed}; {app.Rides.OutrunCard}");
            // a second catch starts in slow motion again
            var m2 = app.Rides.Outrun.nearest;
            eat.End();
            eat.Start(m2, app.Rides.Session.Rider.X, app.Rides.Session.Rider.Y, app.Rides.Session.Rider.Z);
            for (int i = 0; i < 24; i++) app.Rides.Step(dt, Script(99));
            Assert.That(eat.Clock, Is.EqualTo(0.12f).Within(1e-4f), "a second catch: the first half second at 0.3x");
            app.BackToMenu();
            yield return null;
            Assert.AreEqual(AppState.Menu, app.State, "back on the menu");
            Assert.False(app.Scene.Music.Held, "the music back after the run");
        }

        /// <summary>the camera at the eat pose: looking at the monster's head from in front and above, fov 60; the rider whole</summary>
        static void EatCamera(App app, Monster.MonsterEat eat, string at)
        {
            var cam = Camera.main;
            var v = app.Rides.Monsters.View(eat.monster);
            Assert.NotNull(v, $"{at}: the eating monster is drawn");
            var head = v.root.position + Vector3.up * 2.4f + v.root.forward * 0.6f;
            var to = head - cam.transform.position;
            Assert.Less(Vector3.Angle(cam.transform.forward, to), 1f, $"{at}: the camera looks at the monster");
            Assert.That(Vector3.Dot(to, v.root.forward), Is.LessThan(0), $"{at}: from in front of it");
            Assert.That(cam.transform.position.y - v.root.position.y, Is.GreaterThan(5f), $"{at}: from above");
            Assert.That(Vector3.ProjectOnPlane(to, Vector3.up).magnitude, Is.InRange(3.6f, 4.7f),
                $"{at}: 4.3 to 5.2 m out, less the look's 0.6");
            Assert.AreEqual(60f, cam.fieldOfView, 1e-3f, $"{at}: fov");
            Assert.False(cam.GetComponent<Lens.GoggleLens>().Bend.Bends, $"{at}: a flat picture, whatever he rode in");
            foreach (var r in app.Scene.RiderBody.GetComponentsInChildren<SkinnedMeshRenderer>())
                Assert.AreNotEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, r.shadowCastingMode,
                    $"{at}: {r.name} seen, not first person");
        }

        internal static void Preload(PackReader pack, double x, double y, double r)
        {
            void Grid(GridMeta g, double size, Func<int, int, bool> load)
            {
                int tx0 = Math.Max(0, (int)Math.Floor((x - r - g.MinX) / size)), tx1 = Math.Min(g.TilesX - 1, (int)Math.Floor((x + r - g.MinX) / size));
                int ty0 = Math.Max(0, (int)Math.Floor((y - r - g.MinY) / size)), ty1 = Math.Min(g.TilesY - 1, (int)Math.Floor((y + r - g.MinY) / size));
                for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) load(tx, ty);
            }
            var f = pack.Fine;
            Grid(f.Meta, f.Size, (tx, ty) => f.IsLoaded(tx, ty) || f.LoadTile(tx, ty));
            foreach (var m in new[] { pack.Mask, pack.Moguls })
                if (m != null) Grid(m.Meta, m.Size, (tx, ty) => m.Has(m.Meta.MinX + (tx + 0.5) * m.Size, m.Meta.MinY + (ty + 0.5) * m.Size) || m.LoadTile(tx, ty));
        }
    }
}
