using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The player settings, opened over the menu or the pause menu, saved in the profile and applied live
    /// (TS Session applySettings): UI scale, the ride's half (<see cref="RideFlow.ApplySettings"/>), the menu's
    /// discipline, the ride scene's share (cameras, lens, trees, weather, sun, snow, music and the volumes) and the
    /// graphics. Units, the input display and Outrun's options are read where they are used.
    /// </summary>
    sealed class SettingsFlow
    {
        readonly Settings _settings;
        /// <summary>after each apply, so the menu's ghosts follow the rider model</summary>
        public System.Action OutfitApplied;
        readonly UserProfile _profile;
        readonly UiPanel _panel;
        readonly RideScene _scene;
        readonly MainMenu _menu;
        readonly SettingsScreen _screen;
        readonly PauseMenu _pause;
        readonly RideFlow _rides;

        public SettingsFlow(Settings settings, UserProfile profile, UiPanel panel, RideScene scene, MainMenu menu, AppScreens screens, RideFlow rides)
        {
            _rides = rides;
            _settings = settings;
            _profile = profile;
            _panel = panel;
            _scene = scene;
            _menu = menu;
            _screen = screens.SettingsScreen;
            _pause = screens.Pause;
            _pause.openSettings = () => OpenOverGame();
            _pause.closeSettings = _screen.Close; // the pause is only open on a ride, so the screen is the one over it
            menu.OpenSettings += cat => OpenOverMenu(cat);
            menu.DisciplineChanged += d => { settings["discipline"] = d; Changed("save"); Changed("discipline"); };
            rides.CameraCycled += m => { settings["camera"] = m.ToString(); Changed("save"); };
            rides.KeysNoteShown += () => Changed("save");
        }

        /// <summary>a setting changed (TS onChange): "save" writes them, anything else applies them</summary>
        public void Changed(string what)
        {
            if (what == "save") _profile.SaveSettings(_settings);
            else Apply(what);
        }

        /// <summary>the outfit alone, as a colour is dragged: the rest of <see cref="Apply"/> is too much for every frame</summary>
        void Preview() => _scene.ApplyOutfit(_settings);

        /// <summary>"init" once, "ride" on each ride, then the name of each setting that changed</summary>
        public void Apply(string what)
        {
            _panel.SetUiScale(_settings.uiScale);
            _panel.Root.EnableInClassList("reduce-motion", _settings.on("reduceMotion")); // the menus stop animating (TS applySettings)
            _rides.ApplySettings(what);
            if (what == "init" || what == "discipline" || what == "reset") _menu.SetDiscipline(_settings.str("discipline"));
            _scene.ApplySettings(_settings, what);
            _scene.ApplyOutfit(_settings);
            OutfitApplied?.Invoke();
            ApplyGraphics();
        }

        /// <summary>Settings > Graphics with the command line's shadow overrides; again when the console sets one</summary>
        public void ApplyGraphics()
        {
            var o = RunOptions.Current;
            var shadows = new ShadowOptions { Csm = o.Csm, NoCsm = o.NoCsm, Type = o.ShadowType, Size = o.ShadowSize };
            GraphicsApply.Apply(_settings, _scene.Sky.Sun, shadows);
        }

        /// <summary>Settings > Credits: the tracks of the playlists the music loaded (TS Audio.credits)</summary>
        IEnumerable<Credit> Credits() => (_scene.Music?.queue?.credits ?? Enumerable.Empty<(string list, TrackInfo track)>()).Select(c => new Credit
        {
            Title = c.track.title, Artist = c.track.artist, License = c.track.license, Url = c.track.url, Playlist = c.list,
        });

        /// <summary>the Feature flags page over the menu that is up; <paramref name="closed"/> once it has shut</summary>
        public void OpenFlags(System.Action closed)
        {
            if (_rides.Paused) OpenOverGame(SettingsRows.Flags, closed);
            else OpenOverMenu(SettingsRows.Flags, closed);
        }

        void OpenOverMenu(string cat, System.Action closed = null)
        {
            // TS blurs the menu behind the screen; UI Toolkit has no blur, so the menu steps out while it is open
            _menu.el.style.visibility = Visibility.Hidden;
            _screen.Open(new SettingsOpen
            {
                overGame = false, onChange = Changed, onPreview = Preview, cat = cat, credits = Credits,
                onClose = () =>
                {
                    _menu.el.style.visibility = Visibility.Visible;
                    _menu.ShowFunCount(); // a switch, or an import, can have changed it
                    closed?.Invoke();
                },
            });
        }

        /// <summary>Settings from the pause menu: over the live game, with the frame rate and Peek</summary>
        public void OpenOverGame(string cat = null, System.Action closed = null)
        {
            _pause.Behind(true);
            _screen.Open(new SettingsOpen
            {
                overGame = true, onChange = Changed, onPreview = Preview, fps = () => _rides.Fps, cat = cat, credits = Credits,
                onClose = () => { _pause.Behind(false); _pause.Refresh(); closed?.Invoke(); },
            });
        }
    }
}
