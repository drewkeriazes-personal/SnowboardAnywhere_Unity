using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The eye camera's keys while -cam eye holds it on the menu (TS ChaseCamera eye mode, RidingState's P): the mouse
    /// (after a click locks the cursor), the arrows, the right stick and the DualSense's tilt look; W A S D walk, Q / E
    /// lower and raise, [ / ] zoom, Shift is faster (<see cref="EyeWalk"/>). P saves the shot (TS devSaves.saveShot);
    /// with -debug Shift+P opens the menu shot form and saves the view as the resort's menu shot (TS saveMenuShot).
    /// The keys are TS's raw codes and rest while the dev console or the form has the keyboard.
    /// </summary>
    sealed class EyeFlow : IDisposable
    {
        readonly CameraControls _look = new CameraControls();
        readonly RideScene _scene;
        readonly Hud _hud;
        readonly Settings _settings;
        readonly MenuFlow _menu;
        readonly MenuShotForm _form;
        readonly string _slug, _resortName, _packDir, _shotsDir;

        /// <summary>the pose the menu's camera is held at</summary>
        public EyePose Pose { get; set; }
        /// <summary>a P shot is being written: the next P waits for it</summary>
        public bool Saving { get; private set; }
        public MenuShotForm Form => _form;

        public EyeFlow(RideScene scene, Hud hud, Settings settings, MenuFlow menu, VisualElement root, string slug, string resortName,
            string packDir, string shotsDir)
        {
            _scene = scene;
            _hud = hud;
            _settings = settings;
            _menu = menu;
            _slug = slug;
            _resortName = resortName;
            _packDir = packDir;
            _shotsDir = shotsDir;
            _form = new MenuShotForm();
            root.Add(_form.el);
        }

        static GameOptions Options => RunOptions.Current;
        static bool MenuShots => Options.DebugHud;

        /// <summary>the eye has just been held: TS's help toast</summary>
        public void Began() => _hud.Toast("Eye camera: click, then mouse to look · WASD move · Q/E height · [ ] zoom · P save shot"
            + (MenuShots ? " · Shift+P menu shot" : ""), 10000);

        /// <summary>one menu frame with the eye held: the look and keys on <see cref="Pose"/>, then P</summary>
        public void Frame(float dt, in PadLook pad)
        {
            _hud.Tick(dt);
            var kb = Keyboard.current;
            if (_form.IsOpen || DevConsole.IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                return;
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            _look.LookSpeed = (float)_settings.num("lookSens");
            _look.InvertY = _settings.on("invertLookY");
            var look = _look.Read(dt, Cursor.lockState == CursorLockMode.Locked, pad);
            if (_look.click.WasPressedThisFrame()) Cursor.lockState = CursorLockMode.Locked;
            Pose = EyeWalk.Step(Pose, dt, Keys(kb), look.lookDx, look.lookDy);
            if (kb == null || !kb.pKey.wasPressedThisFrame) return;
            if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) { if (MenuShots) { OpenForm(); return; } }
            SaveShot();
        }

        static EyeKeys Keys(Keyboard kb) => kb == null ? default : new EyeKeys
        {
            Forward = kb.wKey.isPressed, Back = kb.sKey.isPressed, Left = kb.aKey.isPressed, Right = kb.dKey.isPressed,
            TurnLeft = kb.leftArrowKey.isPressed, TurnRight = kb.rightArrowKey.isPressed,
            LookUp = kb.upArrowKey.isPressed, LookDown = kb.downArrowKey.isPressed,
            Rise = kb.eKey.isPressed, Lower = kb.qKey.isPressed,
            Wider = kb.rightBracketKey.isPressed, Narrower = kb.leftBracketKey.isPressed,
            Fast = kb.leftShiftKey.isPressed,
        };

        // ---------------------------------------------------------------- P: the shot

        /// <summary>the repo's compare spots: only the Editor knows where the checkout is (TS: only the dev server wrote there)</summary>
        static string CompareRoot => Application.isEditor
            ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "docs", "compare")) : null;

        /// <summary>-spot's compare spot found in the repo: its spot.json, the view (TS: "view" when none is given), and
        /// the folder the Unity stills of it go in</summary>
        sealed class SpotFile
        {
            public string Json, View, Name, Stills;
        }

        static SpotFile Spot()
        {
            string root = CompareRoot;
            var at = root == null ? null : Options.SpotAt(root);
            if (at == null) return null;
            string json = Path.Combine(root, at.Pack, at.Spot, "spot.json");
            if (!File.Exists(json)) return null;
            string view = at.View ?? "view";
            return new SpotFile
            {
                Json = json, View = view, Name = $"{at.Pack}/{at.Spot}/{view}", Stills = Path.Combine(root, "unity", at.Pack, at.Spot),
            };
        }

        /// <summary>
        /// -spot's view pose, to start the held eye on when no -x or -y is given (as StillCapture does); null without a spot
        /// that has the view
        /// </summary>
        public static EyePose? SpotPose()
        {
            var spot = Options.X != null || Options.Y != null ? null : Spot();
            if (spot == null) return null;
            try { return EyePose.FromSpot(spot.Json).Where(p => p.id == spot.View).Cast<EyePose?>().FirstOrDefault(); }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is InvalidCastException) { return null; }
        }

        void SaveShot()
        {
            if (Saving) return;
            var pose = EyeShotFiles.Rounded(Pose);
            string weather = EyeShotFiles.SpotWeather(Weather.Names[(int)SceneLook.Of(_settings, Options, null).Cover]);
            var spot = Spot();
            string png = spot != null
                ? Path.Combine(spot.Stills, $"eye-{spot.View}.png")
                : Path.Combine(_shotsDir, EyeShotFiles.Name(_slug, pose));
            string jpg = spot == null ? null : Path.ChangeExtension(png, ".jpg");
            Debug.Log("eye shot " + JsonConvert.SerializeObject(new
            {
                spot = spot?.Name, pose.x, pose.y, pose.h, pose.pitch, pose.fov, pose.eye,
                args = FormattableString.Invariant(
                    $"-pack {_slug} -cam eye -x {pose.x} -y {pose.y} -h {pose.h} -pitch {pose.pitch} -fov {pose.fov} -eye {pose.eye}"),
            }));
            Saving = true;
            _hud.el.style.visibility = Visibility.Hidden; // the toast is not part of the view
            _scene.SaveShot(png, error =>
            {
                Saving = false;
                _hud.el.style.visibility = Visibility.Visible;
                if (error != null) { _hud.Toast($"The shot was not saved: {error.Message}"); return; }
                if (spot == null) { _hud.Toast($"Saved the shot to {png}"); return; }
                string warning = null;
                try { warning = EyeShotFiles.RecordView(spot.Json, spot.View, pose, weather, Path.GetFileName(jpg), DateTime.Now); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
                {
                    warning = $"The pose was not recorded in spot.json: {e.Message}";
                }
                if (warning != null) Debug.LogWarning($"eye shot {spot.Name}: {warning}");
                _hud.Toast(warning != null ? $"Saved {jpg}. {warning}" : $"Saved {jpg}", 6000);
            }, jpg);
        }

        // ---------------------------------------------------------------- Shift+P: the menu shot

        void OpenForm()
        {
            Cursor.lockState = CursorLockMode.None;
            var shot = _menu.Shot;
            _form.Open(shot.id == "start" ? "" : shot.id, shot.place == _resortName ? "" : shot.place,
                string.IsNullOrEmpty(shot.region) ? _resortName : shot.region, SaveMenuShot);
        }

        /// <summary>the view as the menu shot, into the attract folder the menu reads; false when the name is empty</summary>
        bool SaveMenuShot(string name, string place, string region)
        {
            string id = MenuShotFiles.SlugOf(name);
            if (id.Length == 0) return false;
            var (dir, slug) = MenuDir();
            try
            {
                var shot = MenuShotFiles.Shot(Pose, id, place.Trim(), region.Trim(), Conditions());
                var (file, removed) = MenuShotFiles.Save(dir, slug, shot);
                string gone = removed.Count > 0 ? $" (removed the old shot's {removed.Count} files)" : "";
                string riders = slug == null ? $". Its riders: AttractRideTool -pack {_slug}" : "";
                _hud.Toast($"Menu shot saved: {file}{gone}{riders}", 6000);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException || e is ArgumentException)
            {
                _hud.Toast($"The menu shot was not saved: {e.Message}", 6000);
            }
            return true;
        }

        /// <summary>
        /// the folder the menu's shot came from, and the slug its index is keyed by (null: a pack's attract/, whose index is
        /// the entry); with neither, the game's own folder, as TS always wrote game/public/attract
        /// </summary>
        (string dir, string slug) MenuDir()
        {
            string dir = _menu.AttractDir;
            if (dir != null && Same(dir, Path.Combine(_packDir, "attract"))) return (dir, null);
            return (dir ?? Path.Combine(Application.streamingAssetsPath, "attract", _slug), _slug);
        }

        static bool Same(string a, string b) => string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase);

        static string Full(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');

        /// <summary>the conditions on screen: Settings with -weather and -time over them (TS conditions(), Session.ts:394)</summary>
        ShotWeather Conditions()
        {
            var o = Options;
            object tod = o.TimeNow ? "now" : o.Hour.HasValue ? o.Hour.Value : _settings["timeOfDay"];
            var now = DateTime.Now;
            int month = (int)_settings.num("month");
            return new ShotWeather
            {
                Clouds = o.Cover ?? _settings.str("clouds") ?? "scattered",
                // the hour on screen: a preset (Golden hour, Night) or a running day saves where the sun is now
                Hour = tod as string == "now" ? now.Hour + now.Minute / 60.0 : _scene.Sky.Clock.FixedHour(DateTime.UtcNow),
                Month = month >= 1 && month <= 12 ? month : 2,
                NewSnow = _settings.str("newSnow"), SnowDay = _settings.str("snowDay"),
                ValleyFog = _settings.on("valleyFog") || o.ValleyFog,
            };
        }

        public void Dispose()
        {
            _look.Dispose();
            _form.Close();
        }
    }
}
