using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The gear room, opened from the main menu or the pause menu: the way in and out of it. The screen goes black while the
    /// room is built (its geometry on a worker, its uploads a step a frame), the room's camera takes the screen from the
    /// game's, and Done gives it back to the same menu over the same view. Nothing of the room exists while it is shut.
    /// </summary>
    sealed class GearRoom : IDisposable
    {
        const float FadeOut = 0.22f, FadeIn = 0.35f;
        /// <summary>frames drawn under black before the room is seen: its shaders and shadow maps are made on the first</summary>
        const int WarmFrames = 3;
        /// <summary>rad: a drag across the whole screen, and the right stick in a second; his front goes the way you push</summary>
        const float DragTurn = 2 * Mathf.PI, StickTurn = 3.2f, StickDead = 0.2f;

        readonly App _app;
        readonly UiPanel _panel;
        readonly AppScreens _screens;
        readonly Camera _game;
        readonly SettingsFlow _settings;
        readonly Func<Texture> _picture, _mountain;
        readonly string _resort;
        /// <summary>what the local is at in the next visit, for the stills; null is any</summary>
        public LocalScene? Scene { get; set; }
        readonly LocalScenes _scenes = new LocalScenes((int)Rng.freshSeed());
        readonly List<(VisualElement el, StyleEnum<DisplayStyle> display)> _hidden =
            new List<(VisualElement, StyleEnum<DisplayStyle>)>();
        RenderTexture _shot;
        Coroutine _moving;
        bool _leaving;
        float _black;

        public GearScreen Screen { get; }
        /// <summary>the room itself, null while it is shut</summary>
        public GearStage Stage { get; private set; }
        /// <summary>from the button until the game has the screen back: the menu and the ride wait</summary>
        public bool Open { get; private set; }
        /// <summary>the room's camera draws the screen, not the game's</summary>
        public bool Shown { get; private set; }
        /// <summary>off for the stills: no way in, no tour and no hand in the camera</summary>
        public bool Directed { get; set; } = true;
        /// <summary>open and faded in</summary>
        public bool Ready => Open && Shown && _moving == null;

        /// <param name="picture">the picked resort's menu still, or null when it has none (the room then takes its own)</param>
        /// <param name="mountain">makes the picture of the whole mountain that hangs on the wall, the room's to destroy</param>
        public GearRoom(App app, UiPanel panel, AppScreens screens, Camera game, SettingsFlow settings, Func<Texture> picture,
            Func<Texture> mountain, string resort)
        {
            (_app, _panel, _screens, _game, _settings, _picture, _mountain, _resort) =
                (app, panel, screens, game, settings, picture, mountain, resort);
            Screen = new GearScreen(app.Settings) { onChange = settings.Changed, done = Leave };
            Screen.changed = (_, __) =>
            {
                Stage?.Dress(app.Settings, app.Scene);
                Stage?.Changed();
            };
            Screen.previewed = () => Stage?.Dress(app.Settings, app.Scene);
            Screen.looked = (stop, part) => Stage?.Look(stop, part);
            Screen.pointed = share =>
            {
                if (Stage?.At(share, app.Settings) is (string row, string value)) Screen.Pick(row, value);
            };
            Screen.dragged = share => Stage?.Turn(-share * DragTurn);
            Screen.touched = press => Stage != null && Stage.Eye.Director.Touch(press);
            panel.Root.Insert(panel.Root.IndexOf(screens.Toasts.el), Screen.el);
        }

        public void Enter()
        {
            if (Open) return;
            Open = true;
            _leaving = false;
            _moving = _app.StartCoroutine(Entering());
        }

        /// <summary>from the first frame the room is seen in, faded in or not</summary>
        public void Leave()
        {
            if (!Open || !Shown || _leaving) return;
            _leaving = true;
            if (_moving != null) _app.StopCoroutine(_moving);
            _moving = _app.StartCoroutine(Leaving());
        }

        IEnumerator Entering()
        {
            var scene = Scene ?? LocalScenes.Named(RunOptions.Current.GearScene) ?? _scenes.Next();
            var making = Task.Run(() => GearRoomShell.Make(scene));
            Screen.Show(_resort);
            for (float t = 0; t < FadeOut; t += Time.unscaledDeltaTime)
            {
                Screen.Black(t / FadeOut);
                yield return null;
            }
            Screen.Black(1);
            for (var building = Build(making);;)
            {
                bool more;
                try { more = building.MoveNext(); }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Screen.Release();
                    Close();
                    Screen.Hide();
                    Open = false;
                    _moving = null;
                    yield break; // back at the menu it was opened from, never stuck in the dark
                }
                if (!more) break;
                yield return null;
            }
            SwitchTo(Stage.Camera);
            foreach (var el in _panel.Root.Children())
            {
                if (el == Screen.el || el == _screens.Toasts.el) continue;
                _hidden.Add((el, el.style.display));
                el.style.display = DisplayStyle.None;
            }
            for (int i = 0; i < WarmFrames; i++) yield return null;
            Screen.Panel(true);
            Stage.Eye.Rolling = Directed;
            for (float t = 0; t < FadeIn; t += Time.unscaledDeltaTime)
            {
                Fade(1 - t / FadeIn);
                yield return null;
            }
            Fade(0);
            _moving = null;
        }

        IEnumerator Build(Task<GearRoomShell> making)
        {
            while (!making.IsCompleted) yield return null;
            Stage = new GearStage(making.Result) { Still = _app.Settings.on("reduceMotion") };
            var mountain = _mountain();
            yield return null; // a frame each for the two pictures
            foreach (var _ in Stage.Place(View(), mountain, _resort)) yield return null;
            Stage.Dress(_app.Settings, _app.Scene);
            if (Directed) Stage.Eye.Arrive();
        }

        IEnumerator Leaving()
        {
            for (float t = _black * FadeOut; t < FadeOut; t += Time.unscaledDeltaTime)
            {
                Fade(t / FadeOut);
                yield return null;
            }
            Fade(1);
            yield return null; // a frame of black and silence before the room goes
            Screen.Release();
            Close();
            Open = false;
            _screens.Pause.Refresh();
            for (float t = 0; t < FadeIn && !Open; t += Time.unscaledDeltaTime)
            {
                Screen.Black(1 - t / FadeIn);
                yield return null;
            }
            if (Open) yield break; // opened again before the fade was done: the screen is the new visit's
            Screen.Hide();
            _moving = null;
        }

        /// <summary>the picture and the sound together: how black it is, 0..1</summary>
        void Fade(float black)
        {
            _black = black;
            Screen.Black(black);
            var s = _app.Settings;
            Stage.Music = !s.Muted && s.MusicVolume > 0;
            Stage.Sounds.Mix.Level = s.Muted ? 0 : (float)s.SfxVolume * (1 - black);
        }

        void SwitchTo(Camera cam)
        {
            Shown = cam != _game;
            _game.enabled = !Shown;
            Stage.Camera.enabled = Shown;
            _panel.Camera = cam;
        }

        /// <summary>the room gone and the screen, the light and the menus as they were</summary>
        void Close()
        {
            if (Stage == null) return;
            SwitchTo(_game);
            Stage.Dispose();
            Stage = null;
            UnityEngine.Cursor.visible = true;
            if (_shot != null) RenderTexture.ReleaseTemporary(_shot);
            _shot = null;
            if (_app.Scene != null) _app.Scene.LeaveRoom();
            foreach (var (el, display) in _hidden) el.style.display = display;
            _hidden.Clear();
        }

        /// <summary>
        /// What stands outside the window: the resort's menu still, else the view the game's camera has now, without the UI
        /// or the rider
        /// </summary>
        Texture View()
        {
            var kept = _picture();
            if (kept != null) return kept;
            bool riding = _app.State != AppState.Menu;
            if (riding) _app.Scene.ShowRider(false);
            _shot = MenuStillKeep.Shoot(_game);
            if (riding) _app.Scene.ShowRider(true);
            return _shot;
        }

        public void Frame(float dt)
        {
            if (!Shown || Stage == null) return;
            var pad = Gamepad.current;
            float stick = pad != null ? pad.rightStick.x.ReadUnprocessedValue() : 0;
            var camera = Stage.Eye;
            if (Mathf.Abs(stick) > StickDead && !camera.Director.Touch(true)) Stage.Turn(-stick * StickTurn * dt);
            camera.Lean = MenuNav.lastWasPad || Mouse.current == null ? Vector2.zero
                : 2 * Mouse.current.position.ReadValue() / new Vector2(UnityEngine.Screen.width, UnityEngine.Screen.height) - Vector2.one;
            Stage.Frame(Mathf.Min(dt, 0.1f), !Ready || Screen.SheetOpen);
            Screen.Menu(camera.Director.Menu);
            UnityEngine.Cursor.visible = !camera.Director.Away;
            if (Ready) Screen.Black(camera.Director.Dark);
        }

        /// <summary>after the ride scene's frame, whose sky may have set its own ambient</summary>
        public void LateFrame()
        {
            if (Shown) Stage.Ambient();
        }

        /// <summary>
        /// the app going with the room open: its scene's objects go in any order, so nothing is handed back to them, and the
        /// room is taken down only if it still stands
        /// </summary>
        public void Dispose()
        {
            if (Stage == null) return;
            if (Stage.Camera != null) Stage.Dispose();
            Stage = null;
            UnityEngine.Cursor.visible = true;
            if (_shot != null) RenderTexture.ReleaseTemporary(_shot);
            _shot = null;
        }
    }
}
