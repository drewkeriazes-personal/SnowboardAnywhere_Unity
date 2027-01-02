using System.Collections;
using System.IO;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-gearStill &lt;dir&gt;`: the gear room for judging its look and its cost. Over the live menu: the menu before, the room at
    /// each stop, two outfits, every board on the stand and under him, the rows, the colour wheel and the outfits
    /// as tiles at two UI scales, a swing in ten frames, three lenses, the menu after. Then a ride: paused, in the room, back, and the wheel from
    /// Settings, so the before and after pairs show anything the room leaves behind. The log has the worst frame of each way in and out and
    /// the room's frame and GPU times. First comes the local in each of his scenes (<see cref="LocalStill"/>), then the
    /// rider as each of the room's people (<see cref="PeopleStill"/>), and with -gearScene nothing but those in that one. It rides the default settings, saves nothing of the player's and quits.
    /// </summary>
    sealed class GearStill
    {
        /// <summary>s a view settles before its still, and s a cost is measured over</summary>
        const float Settle = 1.6f, Measured = 3;

        readonly string _dir;
        int _n;

        public GearStill(string dir) { _dir = Path.GetFullPath(dir); }

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            var room = app.Gear;
            var screen = room.Screen;
            room.Directed = false;
            yield return new WaitForSecondsRealtime(6);
            // the one about the music lies over the board's card
            app.GetComponent<UIDocument>().rootVisualElement.Q("release-toasts").style.display = DisplayStyle.None;
            var local = new LocalStill(this, app);
            var camera = new GearCameraStill(this, app);
            if (LocalScenes.Named(RunOptions.Current.GearScene) is LocalScene only)
            {
                if (!RunOptions.Current.GearCamera) yield return local.Visit(only);
                yield return camera.Visit(only);
                if (!RunOptions.Current.GearCamera) yield return new PeopleStill(this, app).Visit(only);
                Application.Quit();
                yield break;
            }
            foreach (LocalScene scene in System.Enum.GetValues(typeof(LocalScene)))
            {
                yield return local.Visit(scene);
                yield return camera.Visit(scene);
            }
            yield return new PeopleStill(this, app).Visit(LocalScene.Game);
            room.Scene = LocalScene.Cheers; // the one the rest is shot in, so that two runs compare
            yield return Shot("menu-before");
            yield return Watch("into the room from the menu", app.OpenGear, () => room.Ready);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("rider");
            yield return Cost("the room, rider stop");
            var yeti = room.Stage.Yeti;
            yeti.Visible = false;
            yield return null;
            yield return Cost("the same without the yeti");
            yeti.Visible = true;
            for (float from = Time.realtimeSinceStartup; yeti.Sip < 1 && Time.realtimeSinceStartup - from < 30;) yield return null;
            yield return Shot("yeti-sips");
            yield return Close(room.Stage, "yeti-sips-close");
            while (yeti.Sip > 0) yield return null;
            yield return Close(room.Stage, "yeti-close");
            screen.Change("outfit.preset", 1);
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Shot("rider-turning-to-show-a-new-outfit");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Close(room.Stage, "yeti-looks-over");
            yield return new WaitForSecondsRealtime(2.5f);
            screen.Change("outfit.model", -1); // Original
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("rider-other-model");
            yield return Boards(app);

            screen.Go(GearStop.Outfit);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("outfit-head");
            foreach (string face in new[] { "black", "rainbow", "custom", "bare" })
            {
                screen.nav.Focus(screen.el.Q("g-outfit.face"));
                screen.Change("outfit.face", 1);
                yield return new WaitForSecondsRealtime(Settle);
                if (face != "bare") yield return Shot("balaclava-" + face);
            }
            foreach (var (row, name) in new[] { ("outfit.jacket", "outfit-top"), ("outfit.pants", "outfit-legs") })
            {
                screen.nav.Focus(screen.el.Q("g-" + row));
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot(name);
            }
            foreach (var step in Sheets(app)) yield return step;
            screen.Go(GearStop.Goggles);
            for (int i = 0; i < 10; i++)
            {
                yield return Shot($"swing-{i}");
                yield return new WaitForSecondsRealtime(0.06f);
            }
            yield return new WaitForSecondsRealtime(Settle);
            foreach (string lens in new[] { "yellow", "rose", "blue" })
            {
                for (int i = 0; i < 12 && app.Settings.str("goggleLens") != lens; i++) screen.Change("goggleLens", 1);
                yield return new WaitForSecondsRealtime(2.5f);
                yield return Shot("goggles-" + lens);
            }
            yield return Cost("the room, goggles stop");
            yield return Watch("out of the room to the menu", room.Leave, () => !room.Open);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("menu-after");

            app.OnRide(Mode.free);
            yield return new WaitForSecondsRealtime(4);
            app.Rides.OpenPause();
            yield return new WaitForSecondsRealtime(1);
            yield return Shot("pause-before");
            yield return Watch("into the room from the pause menu", app.OpenGear, () => room.Ready);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("rider-from-pause");
            yield return Watch("out of the room to the pause menu", room.Leave, () => !room.Open);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("pause-after");
            app.Pause.openSettings();
            app.SettingsScreen.OpenCat("rider", false);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("settings-rider");
            app.SettingsScreen.screen.Focus(app.SettingsScreen.el.Q("row-outfit.boardArt"));
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("settings-board");
            app.SettingsScreen.PickColour(SettingsRows.ById("outfit.jacket"));
            app.SettingsScreen.Colours.Try("#7c3aed");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("settings-wheel-over-the-ride");
            app.SettingsScreen.Colours.Cancel();
            app.SettingsScreen.Close();
            yield return Lenses(app);
            app.Pause.Hide();
            yield return new WaitForSecondsRealtime(1);
            yield return Shot("ride-after");
            Application.Quit();
        }

        /// <summary>
        /// the board's stop with every board on the stand, a quarter turn of one, and each under him; the rack, the shelf, the lamp
        /// and the strapless boots close; a click on a board in the rack; the stop on skis, with Reduce motion and at UI scale 1.5
        /// </summary>
        IEnumerator Boards(App app)
        {
            var (room, screen) = (app.Gear, app.Gear.Screen);
            var (worn, stage) = (app.Settings.Outfit, room.Stage);
            worn["boardArt"] ??= "plain"; // an outfit saved before the boards has none
            worn["model"] = "v4";
            screen.Go(GearStop.Board);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Cost("the room, the board's stop");
            stage.Still = true; // every board from the same side
            int boards = System.Enum.GetValues(typeof(BoardArt)).Length - 1;
            for (int i = 0; i < boards; i++)
            {
                screen.Change("outfit.boardArt", 1);
                yield return new WaitForSecondsRealtime(1);
                yield return Shot($"stand-{worn["boardArt"]}");
                yield return From(stage, new Vector3(-0.5f, 1.2f, -1), new Vector3(0, 0.9f, 0.45f), $"held-{worn["boardArt"]}");
            }
            stage.Still = false;
            screen.Pick("outfit.boardArt", "mountainRepair");
            for (int i = 0; i < 8; i++)
            {
                yield return new WaitForSecondsRealtime(0.35f);
                yield return Shot($"spin-{i}");
            }
            yield return From(stage, new Vector3(0.9f, 1.3f, -1.9f), new Vector3(3.4f, 1.2f, -1.95f), "rack-close");
            yield return From(stage, new Vector3(1.3f, 1.3f, -0.45f), new Vector3(3.4f, 1.12f, -0.3f), "shelf-close");
            yield return From(stage, new Vector3(2.1f, 1.9f, -0.35f), new Vector3(3.4f, 1.9f, -0.3f), "picture-close");
            yield return From(stage, new Vector3(2.3f, 1.75f, 0.2f), new Vector3(1.85f, 0.5f, 1.75f), "yeti-and-stove-close");
            yield return From(stage, new Vector3(0.1f, 1.75f, -2), new Vector3(1.3f, 1.9f, -1.3f), "lamp-close");
            yield return From(stage, new Vector3(0.9f, 1.5f, 0.1f), new Vector3(2.6f, 0.7f, 2), "stove-close");
            screen.Pick("outfit.boots", "strapless");
            yield return From(stage, new Vector3(1.7f, 0.9f, -1.5f), new Vector3(2.88f, 0.15f, -1.5f), "strapless-boots-close");
            screen.Pick("outfit.boots", "standard");
            screen.Pick("outfit.boardArt", "plain");
            yield return new WaitForSecondsRealtime(Settle);
            screen.pointed(stage.Camera.WorldToViewportPoint(stage.Camera.transform.parent.TransformPoint(3.39f, 1.2f, -2.01f)));
            if ((string)worn["boardArt"] != "nightMoon") Debug.LogError($"GearStill: a click on the moon board gave {worn["boardArt"]}");
            app.Settings["uiScale"] = 1.5;
            screen.onChange("uiScale");
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("stand-scale-150");
            app.Settings["uiScale"] = 1.0;
            screen.onChange("uiScale");
            app.Settings["discipline"] = "ski";
            screen.Go(GearStop.Board);
            stage.Dress(app.Settings, app.Scene);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Shot("stand-on-skis");
            app.Settings["discipline"] = "board";
            stage.Dress(app.Settings, app.Scene);
            screen.Pick("outfit.boardArt", "plain");
        }

        /// <summary>a still from a place in the room's metres, the camera put there for a frame</summary>
        internal IEnumerator From(GearStage stage, Vector3 eye, Vector3 to, string name)
        {
            var cam = stage.Camera.transform;
            cam.localPosition = eye;
            cam.localRotation = Quaternion.LookRotation(to - eye);
            yield return Shot(name);
        }

        /// <summary>the Rider and Outfit rows, the wheel and the outfits as tiles, one tried on, at UI scale 1 and 1.5</summary>
        IEnumerable Sheets(App app)
        {
            var screen = app.Gear.Screen;
            foreach (double scale in new[] { 1, 1.5 })
            {
                string at = scale == 1 ? "" : "-scale-150";
                app.Settings["uiScale"] = scale;
                screen.onChange("uiScale");
                screen.Go(GearStop.Rider);
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot("rows-rider" + at);
                screen.Go(GearStop.Outfit);
                screen.nav.Focus(screen.el.Q("g-outfit.jacket"));
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot("rows-outfit" + at);
                screen.OpenSheet("outfit.jacket");
                foreach (var (hex, name) in new[] { ("#0f766e", "wheel-teal"), ("#f59e0b", "wheel-amber"), ("#1b1b22", "wheel-near-black") })
                {
                    screen.Colours.Try(hex);
                    yield return new WaitForSecondsRealtime(Settle);
                    yield return Shot(name + at);
                }
                screen.Colours.Try("#0f766e");
                screen.Colours.Keep();
                screen.OpenSheet(SettingsRows.Outfit);
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot("outfits" + at);
                screen.Outfits.nav.Focus(screen.Outfits.Tile("Neon 90s"));
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot("outfits-trying" + at);
                screen.Outfits.KeepWorn();
                yield return new WaitForSecondsRealtime(Settle);
                yield return Shot("outfits-kept" + at);
                screen.Outfits.Close();
                screen.Change("outfit.helmet", 1); // another outfit to keep the second time round
            }
            app.Settings["uiScale"] = 1.0;
            screen.onChange("uiScale");
        }

        /// <summary>the rider's face on the snow, two bodies in two lenses each: paused, so the camera stays where it is put</summary>
        IEnumerator Lenses(App app)
        {
            var cam = Camera.main.transform;
            var (at, turn) = (cam.position, cam.rotation);
            app.Pause.el.style.display = DisplayStyle.None;
            foreach (string model in new[] { "original", "v4" })
                foreach (string lens in new[] { "rose", "blue" })
                {
                    app.Settings.Outfit["model"] = model;
                    app.Settings["goggleLens"] = lens;
                    app.SettingChanged("goggleLens");
                    yield return null;
                    var rider = app.Scene.PlayerView;
                    var head = rider.Rig[RiderRig.B.Head];
                    var eye = head.position + rider.Group.TransformDirection(new Vector3(0.45f, 0.12f, 1.1f));
                    cam.SetPositionAndRotation(eye, Quaternion.LookRotation(head.position + Vector3.up * 0.08f - eye));
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Shot($"snow-{model}-{lens}");
                }
            cam.SetPositionAndRotation(at, turn);
            app.Pause.el.style.display = DisplayStyle.Flex;
        }

        /// <summary>the yeti's face and mug, the room's camera put before him for a frame</summary>
        IEnumerator Close(GearStage stage, string name)
        {
            var eye = stage.Yeti.Head + new Vector3(-0.35f, 0.05f, -1.5f);
            stage.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(stage.Yeti.Head + Vector3.down * 0.2f - eye));
            yield return Shot(name);
        }

        internal IEnumerator Shot(string name)
        {
            string path = Path.Combine(_dir, $"{_n++:D2}-{name}.png");
            ScreenCapture.CaptureScreenshot(path);
            yield return null; // taken at the end of this frame
            yield return null;
            Debug.Log($"GearStill: {path}");
        }

        /// <summary>the longest frame from `go` until `done`: a hitch shows here</summary>
        internal static IEnumerator Watch(string what, System.Action go, System.Func<bool> done)
        {
            float worst = 0, from = Time.realtimeSinceStartup;
            go();
            while (!done() && Time.realtimeSinceStartup - from < 20)
            {
                yield return null;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }
            Debug.Log(System.FormattableString.Invariant(
                $"GearStill: {what}: {Time.realtimeSinceStartup - from:F2} s, worst frame {worst * 1000:F1} ms"));
            if (!done()) throw new System.TimeoutException($"GearStill: {what} never finished");
        }

        internal static IEnumerator Cost(string what)
        {
            var row = new PerfRow();
            using var probe = new PerfProbe(new string[0]);
            yield return probe.Measure(row, Measured);
            Debug.Log(System.FormattableString.Invariant(
                $"GearStill: {what}: GPU {row.gpuMs.median:F2} ms, frame {row.frameMs.median:F2} ms, {row.drawCalls} draws, ")
                + $"{row.triangles} triangles");
        }
    }
}
