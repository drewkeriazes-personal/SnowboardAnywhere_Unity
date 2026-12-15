using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using AppState = SnowboardAnywhere.Game.App.AppState;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// FEAT-453 (U-70): every map key and pad button in the README on Main.unity, with a virtual keyboard and pad (Input
    /// System state events) and the mouse as UI Toolkit pointer events, and the drop zones landing the rider where TS does
    /// (fixtures/map/vail-dropzones.json): one of each kind, by click, Enter and Cross. Play mode, on the GPU, with packs/vail.
    /// </summary>
    public sealed class MapKeysTests
    {
        Keyboard kb;
        Gamepad pad;
        App.App app;
        ZoneFixture ts;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;

        MapScreen screen => app.Map;
        ResortMap map2d => app.Map.map;
        MountainView view => app.Map.mountain;

        [UnitySetUp]
        public IEnumerator Boot()
        {
            App.App.TestProfile = true; // the TS default settings (UI scale 1, imperial) and a fresh saves folder, whatever this PC saved (BUG-202)
            // batchmode has no window focus: by default a keyboard is reset and off without it, and in the Editor its input goes
            // to the Editor unless the Game view has focus (a pad's always reaches the game)
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            kb = InputSystem.AddDevice<Keyboard>("MapTestKeyboard");
            ts = ZoneFixture.Load("vail");
            SceneManager.LoadScene("Main");
            yield return null;
            app = UnityEngine.Object.FindAnyObjectByType<App.App>();
            float t0 = Time.realtimeSinceStartup;
            while (!app.Menu.ready) { Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live"); yield return null; }
        }

        [UnityTearDown]
        public IEnumerator Down()
        {
            App.App.TestProfile = false;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            InputSystem.RemoveDevice(kb);
            if (pad != null) InputSystem.RemoveDevice(pad);
            pad = null;
            yield return null;
        }

        // ---------------------------------------------------------------- input
        IEnumerator Press(params Key[] keys)
        {
            kb.MakeCurrent(); // the PC's own keyboard can take Keyboard.current back
            Assert.AreSame(kb, Keyboard.current, "the test keyboard is current");
            InputSystem.QueueStateEvent(kb, new KeyboardState(keys));
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        IEnumerator Hold(Key key, int frames)
        {
            kb.MakeCurrent();
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            for (int i = 0; i < frames; i++) yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        IEnumerator Pad(GamepadState s, int frames = 1)
        {
            pad ??= InputSystem.AddDevice<Gamepad>("MapTestPad");
            pad.MakeCurrent();
            InputSystem.QueueStateEvent(pad, s);
            for (int i = 0; i < frames; i++) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
        }

        static GamepadState Button(GamepadButton b) => new GamepadState().WithButton(b);

        static void Mouse(VisualElement el, EventType type, Vector2 at, int button = 0, EventModifiers mods = EventModifiers.None, float wheel = 0)
        {
            var ev = new Event { type = type, mousePosition = at, button = button, clickCount = 1, modifiers = mods, delta = new Vector2(0, wheel) };
            EventBase e = type == EventType.MouseDown ? PointerDownEvent.GetPooled(ev) : type == EventType.MouseUp ? PointerUpEvent.GetPooled(ev)
                : type == EventType.ScrollWheel ? WheelEvent.GetPooled(ev) : (EventBase)PointerMoveEvent.GetPooled(ev);
            using (e) { e.target = el; el.SendEvent(e); }
        }

        IEnumerator Click(VisualElement el, Vector2 at)
        {
            Mouse(el, EventType.MouseMove, at); yield return null;
            Mouse(el, EventType.MouseDown, at); Mouse(el, EventType.MouseUp, at); yield return null;
        }

        IEnumerator Drag(VisualElement el, Vector2 from, Vector2 to, int button = 0)
        {
            Mouse(el, EventType.MouseDown, from, button); yield return null;
            for (int i = 1; i <= 5; i++) { Mouse(el, EventType.MouseMove, Vector2.Lerp(from, to, i / 5f), button); yield return null; }
            Mouse(el, EventType.MouseUp, to, button); yield return null;
        }

        static void Submit(Button b) { using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); } }

        IEnumerator Ride()
        {
            app.Menu.Pick(Mode.free);
            Submit(app.Menu.el.Q<Button>("ride"));
            yield return null;
            Assert.AreEqual(AppState.Ride, app.State);
        }

        /// <summary>wait out a mountain view flight (fly, wait, land, drop): back to riding</summary>
        IEnumerator Land()
        {
            Assert.NotNull(view.flight, "the pick flies down to the zone");
            float t0 = Time.realtimeSinceStartup;
            while (view.flight != null) { Assert.Less(Time.realtimeSinceStartup - t0, 120, "the flight lands"); yield return null; }
            Assert.AreEqual(AppState.Ride, app.State, "the drop hands back to riding");
            Assert.False(screen.open, "the map is closed");
        }

        void AssertAt(string zone)
        {
            var z = ts.zones.First(k => k.name == zone);
            Assert.AreEqual(z.dropX, app.Rides.Session.Rider.X, 0.01, $"{zone}: x as TS");
            Assert.AreEqual(z.dropY, app.Rides.Session.Rider.Y, 0.01, $"{zone}: y as TS");
            Assert.AreEqual(0, Math.Atan2(Math.Sin(app.Rides.Session.Rider.Heading - z.dropH), Math.Cos(app.Rides.Session.Rider.Heading - z.dropH)), 1e-3, $"{zone}: heading as TS");
            var s = Spawn.Load(app.Saves, app.PackSlug);
            Assert.NotNull(s, "the drop is saved as spawn:vail");
            Assert.AreEqual(z.dropX, s[0], 1e-6); Assert.AreEqual(z.dropY, s[1], 1e-6);
        }

        /// <summary>M while riding opens the mountain view the map was last left in</summary>
        IEnumerator Reopen3d()
        {
            yield return Press(Key.M);
            Assert.True(view.on && map2d.in3d, "M reopens the mountain view the map was left in");
        }

        /// <summary>the orbit turned to a zone and zoomed in, so its marker is on screen and clear of the others</summary>
        IEnumerator LookAt(string zone)
        {
            var z = view.zones.First(k => k.name == zone);
            view.tx = z.x; view.ty = z.y; view.dist = Math.Min(view.dist, 3000);
            for (int i = 0; i < 6; i++) yield return null;
        }

        // ---------------------------------------------------------------- the 2D map
        [UnityTest, Timeout(900000)]
        public IEnumerator FlatMapKeys()
        {
            yield return Ride();
            double x0 = app.Rides.Session.Rider.X, y0 = app.Rides.Session.Rider.Y;
            yield return Press(Key.M);
            Assert.AreEqual(AppState.Map, app.State, "M opens the map");
            Assert.True(screen.open && !map2d.in3d, "the 2D map on a first open");
            for (int i = 0; i < 30; i++) yield return null;
            var gate = map2d.raster.landmarks.Single();
            var name = map2d.el.Query<Label>().Where(l => l.text == gate.name && l.style.display == DisplayStyle.Flex).First();
            Assert.NotNull(name, "the Back Bowls gateway's name on the map");
            var g = map2d.ToScreen(gate.x, gate.y);
            Assert.That(name.style.left.value.value, Is.InRange(g.x, g.x + 40), "beside its diamond");
            Assert.AreEqual(g.y, name.style.top.value.value + name.style.height.value.value / 2, 0.01, "level with it");
            Assert.AreEqual(x0, app.Rides.Session.Rider.X, 1e-9, "the rider holds still under the map");

            yield return Press(Key.Equals);
            Assert.AreEqual(1.5, map2d.zoom, 1e-9, "+ zooms in");
            yield return Press(Key.Minus);
            Assert.AreEqual(1, map2d.zoom, 1e-9, "- zooms out");
            yield return Press(Key.Equals);
            yield return Press(Key.Home);
            Assert.AreEqual(1, map2d.zoom, 1e-9, "Home resets");
            yield return Press(Key.Equals);
            yield return Press(Key.Digit0);
            Assert.AreEqual(1, map2d.zoom, 1e-9, "0 resets");

            var mid = new Vector2(map2d.el.layout.width / 2, map2d.el.layout.height / 2);
            Mouse(map2d.el, EventType.ScrollWheel, mid, wheel: -1); yield return null;
            Assert.Greater(map2d.zoom, 1, "scroll zooms");
            double cx = map2d.cx;
            yield return Drag(map2d.el, mid, mid + new Vector2(120, 0));
            Assert.Less(map2d.cx, cx - 1, "a drag pans the map");
            Assert.AreEqual(AppState.Map, app.State, "a drag does not drop in");

            // V and the 3D view button switch to the mountain view and back
            yield return Press(Key.V);
            Assert.True(view.on && map2d.in3d, "V: the 3D mountain view");
            yield return Press(Key.V);
            Assert.True(!view.on && !map2d.in3d && screen.open, "V again: the 2D map");
            Assert.True(map2d.to3d.Glyph.style.display == DisplayStyle.None, "no pad glyph on the keyboard");
            Submit(map2d.to3d.El); yield return null;
            Assert.True(view.on, "the 3D view button");
            Submit(view.el.Q<Button>("to2d")); yield return null;
            Assert.False(view.on, "the 2D map button");

            // M reopens the view the map was closed in
            yield return Press(Key.V);
            yield return Press(Key.Escape);
            yield return Reopen3d();
            yield return Press(Key.V);
            yield return Press(Key.Escape);
            yield return Press(Key.M);
            Assert.True(screen.open && !view.on, "and the 2D map it was closed in");

            yield return Press(Key.Escape);
            Assert.AreEqual(AppState.Ride, app.State, "Esc closes the map");
            yield return Press(Key.M);
            yield return Press(Key.M);
            Assert.AreEqual(AppState.Ride, app.State, "M closes the map");

            // a click drops in there, facing downhill, and saves the start
            yield return Press(Key.M);
            var at = mid + new Vector2(40, -30);
            var p = map2d.ToPack(at);
            yield return Click(map2d.el, at);
            Assert.AreEqual(AppState.Ride, app.State, "a click drops in");
            Assert.AreEqual(p[0], app.Rides.Session.Rider.X, 0.01); Assert.AreEqual(p[1], app.Rides.Session.Rider.Y, 0.01);
            var n = app.Rides.Session.Ground.groundNormal(p[0], p[1], new double[3]);
            var saved = Spawn.Load(app.Saves, app.PackSlug);
            Assert.AreEqual(p[0], saved[0], 1e-9, "saved as spawn:vail"); Assert.AreEqual(p[1], saved[1], 1e-9);
            Assert.AreEqual(Math.Atan2(n[0], n[1]), saved[2], 1e-9, "facing downhill");

            // back on the menu RIDE continues at the drop-in, and the menu says so until "reset to resort start"
            app.BackToMenu(); yield return null;
            Assert.AreEqual("Continues at your map drop-in", app.Menu.el.Q<Label>(className: "where").text, "the menu names the drop-in");
            yield return Ride();
            Assert.AreEqual(p[0], app.Rides.Session.Rider.X, 0.01, "Free ride starts at the drop-in");
            app.BackToMenu(); yield return null;
            Submit(app.Menu.el.Query<Button>().Where(b => b.text == "reset to resort start").First()); yield return null;
            Assert.IsNull(Spawn.Load(app.Saves, app.PackSlug), "reset forgets the drop-in");
            Assert.IsNull(app.Rides.SpawnPoint);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator FlatMapPad()
        {
            yield return Ride();
            yield return Pad(Button(GamepadButton.DpadRight));
            Assert.AreEqual(AppState.Map, app.State, "D-pad right opens the map");
            double cx = map2d.cx, z = map2d.zoom;
            yield return Pad(new GamepadState { leftStick = new Vector2(1, 0) }, 20);
            Assert.Greater(map2d.cx, cx + 1, "the left stick moves the crosshair");
            Assert.NotNull(map2d.padHelp, "the crosshair and the pad help");
            Assert.True(map2d.to3d.Glyph.style.display == DisplayStyle.Flex, "the pad's glyph on the 3D button");
            Assert.AreEqual("Y", map2d.to3d.Glyph.text, "Triangle / Y as the test's generic pad labels it");
            yield return Pad(new GamepadState { rightTrigger = 1 }, 20);
            Assert.Greater(map2d.zoom, z, "R2 zooms in");
            z = map2d.zoom;
            yield return Pad(new GamepadState { leftTrigger = 1 }, 10);
            Assert.Less(map2d.zoom, z, "L2 zooms out");
            yield return Pad(Button(GamepadButton.North));
            Assert.True(view.on, "Triangle: the 3D view");
            Assert.AreEqual("Y", view.to2d.Glyph.text, "and on the 2D button");
            yield return Pad(Button(GamepadButton.North));
            Assert.False(view.on, "Triangle again: the 2D map");
            yield return Pad(Button(GamepadButton.East));
            Assert.AreEqual(AppState.Ride, app.State, "Circle closes");
            yield return Pad(Button(GamepadButton.DpadRight));
            var p = map2d.ToPack(new Vector2(map2d.el.layout.width / 2, map2d.el.layout.height / 2));
            yield return Pad(Button(GamepadButton.South));
            Assert.AreEqual(AppState.Ride, app.State, "Cross drops in under the crosshair");
            Assert.AreEqual(p[0], app.Rides.Session.Rider.X, 1); Assert.AreEqual(p[1], app.Rides.Session.Rider.Y, 1);
        }

        // ---------------------------------------------------------------- the mountain view
        [UnityTest, Timeout(1200000)]
        public IEnumerator MountainViewKeysAndZones()
        {
            // "or drop in from the map" rides first, with the map open over it
            app.Menu.Pick(Mode.free);
            app.Menu.PressMap();
            yield return null;
            Assert.AreEqual(AppState.Map, app.State, "the menu's map link opens the map");
            Assert.True(view.on && map2d.in3d, "in the 3D mountain view");
            for (int i = 0; i < 10; i++) yield return null;

            double yaw = view.yaw, pitch = view.pitch, d = view.dist, tx = view.tx, ty = view.ty;
            yield return Hold(Key.RightArrow, 30);
            Assert.Greater(view.yaw, yaw + 0.1, "the arrows turn");
            yield return Hold(Key.DownArrow, 20);
            Assert.Less(view.pitch, pitch, "and tilt");
            yield return Hold(Key.Q, 20);
            Assert.Greater(view.dist, d, "Q zooms out");
            d = view.dist;
            yield return Hold(Key.E, 20);
            Assert.Less(view.dist, d, "E zooms in");
            yield return Hold(Key.W, 20);
            Assert.Greater(Math.Abs(view.tx - tx) + Math.Abs(view.ty - ty), 50, "W moves");
            tx = view.tx;
            yield return Hold(Key.D, 20);
            Assert.AreNotEqual(tx, view.tx, "D moves");
            var mid = new Vector2(view.el.layout.width / 2, view.el.layout.height / 2);
            yaw = view.yaw;
            yield return Drag(view.el, mid, mid + new Vector2(200, 0));
            Assert.Less(view.yaw, yaw - 0.5, "a drag turns");
            tx = view.tx; ty = view.ty;
            yield return Drag(view.el, mid, mid + new Vector2(150, 0), 1);
            Assert.Greater(Math.Abs(view.tx - tx) + Math.Abs(view.ty - ty), 10, "a right drag moves");
            d = view.dist;
            Mouse(view.el, EventType.ScrollWheel, mid, wheel: 1); yield return null;
            Assert.Greater(view.dist, d, "scroll zooms");
            yield return Press(Key.Home);
            Assert.AreEqual(-0.7, view.pitch, 1e-9, "Home goes back to the whole resort");
            yield return Press(Key.Tab);
            Assert.AreEqual(0, view.focus, "Tab steps through the zones");
            yield return Press(Key.Tab);
            yield return Press(Key.LeftShift, Key.Tab);
            Assert.AreEqual(0, view.focus, "Shift Tab steps back");

            // Esc mid flight: back to riding where the rider was
            double x0 = app.Rides.Session.Rider.X, y0 = app.Rides.Session.Rider.Y;
            yield return Press(Key.Enter);
            Assert.NotNull(view.flight, "Enter flies to the zone picked out");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Press(Key.Escape);
            Assert.True(app.State == AppState.Ride && !view.on && view.flight == null, "Esc mid flight closes the map");
            Assert.AreEqual(x0, app.Rides.Session.Rider.X, 0.5); Assert.AreEqual(y0, app.Rides.Session.Rider.Y, 0.5); // riding on for a frame

            // a lift top by a click on its dot (the README's example), a peak by Enter, a run top by Cross, a trial start by a click
            yield return Reopen3d();
            yield return LookAt("Skyline Express Lift");
            var sky = view.zones.First(z => z.name == "Skyline Express Lift");
            var at = view.MarkerAt(sky);
            Assert.NotNull(at, "the Skyline Express Lift dot is on screen");
            Mouse(view.el, EventType.MouseMove, at.Value); yield return null;
            Assert.AreSame(sky, view.hover, "hovering the dot picks it out");
            yield return Click(view.el, at.Value);
            yield return Land();
            AssertAt("Skyline Express Lift");

            var peak = ts.zones.First(z => z.kind == "peak").name;
            yield return Reopen3d();
            int i0 = view.zones.ToList().FindIndex(z => z.name == peak);
            for (int i = 0; i <= i0; i++) yield return Press(Key.Tab);
            Assert.AreEqual(peak, view.zones[view.focus].name);
            yield return Press(Key.Enter);
            yield return Land();
            AssertAt(peak);

            var run = ts.zones.First(z => z.kind == "run").name;
            yield return Reopen3d();
            i0 = view.zones.ToList().FindIndex(z => z.name == run);
            yield return Pad(Button(GamepadButton.RightShoulder));
            Assert.AreEqual(0, view.focus, "R1 steps through the zones");
            for (int i = 0; i < i0; i++) yield return Pad(Button(GamepadButton.RightShoulder));
            yield return Pad(Button(GamepadButton.LeftShoulder));
            yield return Pad(Button(GamepadButton.RightShoulder));
            Assert.AreEqual(run, view.zones[view.focus].name, "L1 steps back");
            yaw = view.yaw;
            yield return Pad(new GamepadState { rightStick = new Vector2(1, 0) }, 20);
            Assert.Greater(view.yaw, yaw, "the right stick turns");
            yield return Pad(Button(GamepadButton.South));
            yield return Land();
            AssertAt(run);

            var trial = ts.zones.FirstOrDefault(z => z.kind == "trial" && z.name == "Born Free") ?? ts.zones.First(z => z.kind == "trial");
            yield return Reopen3d();
            yield return LookAt(trial.name);
            var tz = view.zones.First(z => z.kind == DropKind.trial && z.name == trial.name);
            at = view.MarkerAt(tz);
            Assert.NotNull(at, "the trial flag is on screen");
            yield return Click(view.el, at.Value);
            yield return Land();
            AssertAt(trial.name);
            Assert.NotNull(app.Rides.Trial, "a drop at a trial start rides that course");
            for (int i = 0; i < 180; i++) yield return null;
            Assert.AreNotEqual(SnowboardAnywhere.Sim.TrialState.idle, app.Rides.Trial.state, "the trial arms at its gate");

            // the pad's left stick moves the orbit; Circle closes the 3D view
            yield return Reopen3d();
            tx = view.tx; ty = view.ty;
            yield return Pad(new GamepadState { leftStick = new Vector2(0, 1) }, 20);
            Assert.Greater(Math.Abs(view.tx - tx) + Math.Abs(view.ty - ty), 10, "the left stick moves");
            d = view.dist;
            yield return Pad(new GamepadState { rightTrigger = 1 }, 20);
            Assert.Less(view.dist, d, "R2 zooms in");
            yield return Pad(Button(GamepadButton.East));
            Assert.AreEqual(AppState.Ride, app.State, "Circle closes the mountain view");
        }

        /// <summary>Outrun picked with "or drop in from the map" starts once the map closes; no drop-ins during the chase</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OutrunAfterTheMap()
        {
            app.Menu.Pick(Mode.outrun);
            app.Menu.PressMap();
            yield return null;
            Assert.AreEqual(AppState.Map, app.State);
            Assert.True(app.Rides.Outrun == null || !app.Rides.Outrun.active, "the chase waits for the map");
            yield return Press(Key.Escape);
            Assert.True(app.Rides.Outrun.active, "and starts when it closes");
            yield return Reopen3d();
            double x0 = app.Rides.Session.Rider.X;
            view.Pick(view.zones[0]);
            Assert.IsNull(view.flight, "no drop-ins during Outrun");
            yield return Press(Key.Escape);
            Assert.AreEqual(x0, app.Rides.Session.Rider.X, 0.5, "no drop: the rider rides on from where it was");
        }
    }
}
