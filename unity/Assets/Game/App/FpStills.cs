using System;
using System.Collections;
using System.IO;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-fpStills &lt;dir&gt;`: first person through the production ride at a fixed 60 frames a second, looking ahead, down, to the
    /// side and behind, riding, tucked, on each edge and in the air. On both riders, on a board and on skis; then the modelled
    /// rider on his board with no lens, at 21:9, in a balaclava and through the flat lens first person had before its own, and the
    /// chase and helmet cameras, which this must not change. Each ride starts at the same place, already moving and on clean snow,
    /// and takes the same hands, so two builds' pictures pair up by name. Then it quits, with exit code 1 when he fell before a
    /// picture, was slower than <see cref="Slowest"/> in it or never left the snow for it.
    /// </summary>
    sealed class FpStills
    {
        const int Fps = 60;
        /// <summary>seconds tucked for speed, then the pose held until the picture, the look turned to over the last of it</summary>
        const double RunUp = 1.5, Shot = 3, LookFrom = 2.4;
        /// <summary>a jump's charge starts and ends, and the picture this long after the snow (s); given up on at the last</summary>
        const double Charge = 1.9, Release = 2.4, Aloft = 0.3, Late = 5;
        /// <summary>m/s: he starts at the one, and a picture slower than the other says nothing about riding</summary>
        const double Push = 13, Slowest = 12;
        /// <summary>
        /// Vail's start: Lost Boy, a groomed 18 degrees with nothing across it for these 60 m (the resort's own start is near
        /// flat). Another pack, or -x and -y, rides from its own
        /// </summary>
        static readonly (string pack, double x, double y, double heading) Pitch = ("vail", -2773, 158, 292 * Math.PI / 180);
        /// <summary>the set through the lens first person had before</summary>
        const string Before = "before";
        /// <summary>98 degrees up and down at 16:9 and flat: what first person saw through before <see cref="FirstPersonLens"/></summary>
        static readonly FirstPersonLens Flat = new FirstPersonLens { Fov = 133.8, Curve = 0 };
        /// <summary>ChaseCamera's free look: rad per unit of mouse, and the furthest down and left it goes</summary>
        const float LookGain = 0.003f, LowestLook = -1, LeftmostLook = -2.1f;

        enum Hands { Straight, Tuck, Toe, Heel, Air }

        readonly struct View
        {
            public readonly string Name;
            public readonly Hands Hands;
            /// <summary>free look (degrees, down and left negative), or none to look along the run</summary>
            public readonly (float pitch, float yaw)? Look;
            public readonly bool Behind;

            public View(string name, Hands hands = Hands.Straight, (float pitch, float yaw)? look = null, bool behind = false)
            {
                Name = name; Hands = hands; Look = look; Behind = behind;
            }
        }

        static readonly (float, float) Down = (-57, 0);
        static readonly View[] Views =
        {
            new View("ahead"), new View("half-down", look: (-35, 0)), new View("down", look: Down), new View("side", look: (-35, 90)),
            new View("behind", behind: true), new View("tuck-ahead", Hands.Tuck), new View("tuck-down", Hands.Tuck, Down),
            new View("toe-down", Hands.Toe, Down), new View("heel-down", Hands.Heel, Down), new View("air-down", Hands.Air, Down),
        };

        readonly string _dir;
        readonly bool _ownStart;
        bool _driving, _jump, _ok = true;
        View _view;
        double _t;

        FpStills(string dir, bool ownStart) { (_dir, _ownStart) = (Path.GetFullPath(dir), ownStart); }

        public static FpStills FromOptions(GameOptions o) =>
            o.FpStills is string dir ? new FpStills(dir, o.X.HasValue || o.Y.HasValue) : null;

        /// <summary>The scripted hands: a tuck for speed, then the view's pose.</summary>
        public void Drive(Sim.Input input)
        {
            input.Steer = input.Lean = input.Balance = input.Fore = 0;
            input.Brake = input.Grab = input.Squat = input.Skate = false;
            bool posed = _driving && _t >= RunUp, charging = posed && _view.Hands == Hands.Air && _t >= Charge && _t < Release;
            input.Tuck = _driving && (!posed || _view.Hands == Hands.Tuck);
            input.TuckDepth = 1;
            if (posed) input.Steer = _view.Hands == Hands.Toe ? 0.8 : _view.Hands == Hands.Heel ? -0.8 : 0;
            // the devices have written JumpHeld for this step already, so the last one's is kept here
            input.JumpReleased = _jump && !charging;
            input.JumpHeld = _jump = charging;
        }

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = 1f / Fps;
            app.Settings["otherRiders"] = false; // out differently each time, and one could knock him down
            app.OnRide(Mode.free);
            if (!_ownStart && app.PackSlug == Pitch.pack) app.Rides.Modes.GoTo(Pitch.x, Pitch.y, Pitch.heading);
            ShowHud(false);
            yield return Window(1080);
            foreach (string model in new[] { "original", "v4" })
                foreach (string gear in new[] { "ski", "board" })
                    yield return Set(app, model, gear, "rose", "16x9");
            yield return Set(app, "v4", "board", "off", "16x9");
            yield return Set(app, "v4", "board", "rose", Before);
            app.Settings.Outfit["face"] = "black";
            yield return Set(app, "v4", "board", "rose", "balaclava", new View("behind", behind: true), new View("down", look: Down));
            app.Settings.Outfit["face"] = "bare";
            yield return Set(app, "v4", "board", "rose", "chase", CameraMode.chase, new View("ahead"));
            yield return Set(app, "v4", "board", "rose", "helmet", CameraMode.helmet, new View("ahead"), new View("down", look: Down));
            ShowHud(true);
            yield return Set(app, "v4", "board", "rose", "hud-16x9", new View("ahead"));
            yield return Window(823);
            yield return Set(app, "v4", "board", "rose", "hud-21x9", new View("ahead"));
            ShowHud(false);
            yield return Set(app, "v4", "board", "rose", "21x9");
            for (int i = 0; i < 3; i++) yield return null; // the last picture written
            Application.Quit(_ok ? 0 : 1);
        }

        static void ShowHud(bool on)
        {
            foreach (var ui in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (ui.rootVisualElement != null) ui.rootVisualElement.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>a window 1920 wide and <paramref name="high"/></summary>
        static IEnumerator Window(int high)
        {
            Screen.SetResolution(1920, high, FullScreenMode.Windowed);
            for (int i = 0; i < 10; i++) yield return null;
        }

        IEnumerator Set(App app, string model, string gear, string lens, string what, params View[] views) =>
            Set(app, model, gear, lens, what, CameraMode.fp, views);

        /// <summary>the views (none given: all of them) as `v4-board-rose-16x9-down.png`</summary>
        IEnumerator Set(App app, string model, string gear, string lens, string what, CameraMode camera, params View[] views)
        {
            app.Settings.Outfit["model"] = model;
            app.SettingChanged("outfit");
            app.Settings["discipline"] = gear;
            app.SettingChanged("discipline");
            app.Settings["goggleLens"] = lens;
            app.SettingChanged("goggleLens"); // and the eye's own lens again
            if (what == Before) app.Scene.LookThrough(Flat);
            _driving = false;
            app.Rides.Place();
            yield return PerfRun.Settle(app.Scene, new PerfRow());
            foreach (var view in views.Length > 0 ? views : Views)
                yield return Picture(app, camera, view, $"{model}-{gear}-{lens}-{what}-{view.Name}");
        }

        IEnumerator Picture(App app, CameraMode camera, View view, string name)
        {
            var r = app.Scene.Session.Rider;
            var eyes = app.Scene.RideCamera;
            (_view, _t, _driving, _jump) = (view, 0, true, false);
            app.Rides.Place();
            app.Scene.Tracks.Clear();
            var n = app.Scene.Session.Ground.groundNormal(r.X, r.Y);
            (r.Vx, r.Vy) = (Math.Sin(r.Heading) * Push, Math.Cos(r.Heading) * Push);
            r.Vz = -(n[0] * r.Vx + n[1] * r.Vy) / n[2]; // along the snow
            eyes.SetMode(camera);
            int looked = 0;
            double aloft = 0;
            bool air = view.Hands == Hands.Air, fell = false;
            while (air ? aloft < Aloft && _t < Late : _t < Shot)
            {
                eyes.Scripted = _t < LookFrom && !air || _t < RunUp ? default : LookOf(view, looked++);
                yield return null;
                _t += Time.deltaTime;
                fell |= r.Crashed > 0;
                aloft = r.OnGround ? 0 : aloft + Time.deltaTime;
            }
            bool jumped = !air || aloft >= Aloft, good = !fell && jumped && r.Speed >= Slowest;
            _ok &= good;
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null; // taken at the end of this frame
            string said = $"FpStills: {name}: {r.Speed:F1} m/s, {app.Scene.Rig.camera.fieldOfView:F1} degrees drawn";
            if (good) Debug.Log(said);
            else Debug.LogError(said + (fell ? ", and he fell" : jumped ? ", too slow" : ", and he never left the snow"));
            (eyes.Scripted, _driving) = (null, false);
        }

        /// <summary>the look's input on its nth frame: to the free look's corner, from there to the look, then held</summary>
        static CameraInput LookOf(View view, int frame)
        {
            var i = new CameraInput { glance = view.Behind, looking = view.Look.HasValue };
            if (!(view.Look is { } look) || frame > 1) return i;
            (i.lookDx, i.lookDy) = frame == 0 ? (-1e4f, 1e4f)
                : ((look.yaw * Mathf.Deg2Rad - LeftmostLook) / LookGain, -(look.pitch * Mathf.Deg2Rad - LowestLook) / LookGain);
            return i;
        }
    }
}
