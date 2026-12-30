using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The Fun stuff page over the main menu or a paused ride, and what its buttons do: a setting switched, or the menu
    /// closed and the player taken there. <see cref="FunState"/> has the rules; this reads the game for it and acts.
    /// </summary>
    sealed class FunFlow
    {
        readonly App _app;
        readonly RideScene _scene;
        readonly RideFlow _rides;
        readonly MapFlow _maps;
        readonly SettingsFlow _settings;
        readonly Resort _resort;
        readonly MainMenu _menu;
        readonly PauseMenu _pause;
        readonly FunState _state;
        /// <summary>opened over the pause menu, not the main menu</summary>
        bool _overPause;
        /// <summary>the tips given since the game started</summary>
        int _tips;

        public FunSheet Sheet { get; } = new FunSheet();

        public FunFlow(App app, Resort resort, MapFlow maps, SettingsFlow settings)
        {
            (_app, _resort, _maps, _settings) = (app, resort, maps, settings);
            (_scene, _rides, _menu, _pause) = (app.Scene, app.Rides, app.Menu, app.Pause);
            _state = new FunState(app.Saves, app.Settings);
            var keys = new KeyLabels(app.Settings, k => k);
            Sheet.Card = e => _state.Card(e, World());
            Sheet.KeyLine = e => FunState.KeyLine(e, keys);
            Sheet.Pressed = Press;
            Sheet.FlagsPressed = OpenFlags;
            _menu.FunCount = Count;
            _pause.funCount = Count;
            _pause.closeFun = Sheet.Close;
            _rides.LiftTip = () => _state.Tip(World(), _tips++);
            _rides.ReplayOpened += () => Did(FunDoes.Replay);
        }

        /// <summary>done from outside the page too: its tag goes</summary>
        public void Did(FunDoes what) => _state.Did(what);

        public void Did(Mode m)
        {
            if (m == Mode.trial) Did(FunDoes.Trial);
            else if (m == Mode.outrun) Did(FunDoes.Outrun);
        }

        /// <summary>the untried things, for the menus' buttons; asked as they are drawn, so what was done since counts</summary>
        int Count()
        {
            _state.CountSwitchedOn();
            Did(_rides.Modes.Current);
            return _state.NewCount;
        }

        // ---------------------------------------------------------------- the page

        public void Open() => Open(false);

        void Open(bool back)
        {
            bool menu = _app.State == AppState.Menu;
            if (Sheet.IsOpen || !menu && !_rides.Paused) return;
            _overPause = !menu;
            _state.CountSwitchedOn();
            // the menu under it steps out, as under Settings
            if (menu) _menu.el.style.visibility = Visibility.Hidden;
            else _pause.Behind(true);
            Sheet.Open(menu ? _menu.el : _pause.el, _resort.Name, back, Closed);
        }

        void Closed()
        {
            if (_overPause)
            {
                _pause.Behind(false);
                _pause.Refresh();
                return;
            }
            _menu.el.style.visibility = Visibility.Visible;
            _menu.ShowFunCount();
        }

        /// <summary>the resort has loaded behind the page: its places can be gone to</summary>
        public void Loaded()
        {
            if (Sheet.IsOpen) Sheet.Fill();
        }

        void OpenFlags()
        {
            Sheet.Close();
            // resuming shuts Settings too, and then there is no menu to come back over
            void Back() { if (_app.State == AppState.Menu || _rides.Paused) Open(true); }
            _settings.OpenFlags(Back);
        }

        FunWorld World()
        {
            var parks = _scene.Parks;
            return new FunWorld
            {
                Resort = _resort.Name,
                Loading = _app.State == AppState.Menu && !_menu.ready,
                Riding = _rides.Paused,
                Parks = parks?.DropIn("", out _) != null,
                Pipe = parks?.PipeDropIn() != null,
                Lamps = _resort.Pack.Features.Lights?.Poles.Any(LampField.Whole) == true,
                Courses = _rides.Modes.EnsureTrial().All.Count > 0,
                OutrunRunning = _rides.OutrunRunning,
                ReplayBlocked = _rides.Paused ? _rides.Replays.Blocked(_rides.OutrunRunning) : null,
            };
        }

        // ---------------------------------------------------------------- the buttons

        void Press(FunEntry e)
        {
            switch (_state.Card(e, World()).Press)
            {
                case FunPress.Switch:
                    var changed = _state.Flip(e);
                    _state.Try(e);
                    _settings.Changed("save");
                    foreach (string what in changed) _settings.Changed(what);
                    Sheet.Fill();
                    break;
                case FunPress.Seen:
                    _state.Try(e);
                    Sheet.Fill();
                    break;
                case FunPress.Go:
                    _state.Try(e);
                    Go(e.Does);
                    break;
                case FunPress.OtherResort:
                    PickResort();
                    break;
            }
        }

        void Go(FunDoes what)
        {
            switch (what)
            {
                case FunDoes.Park: Move(_scene.Parks.DropIn("", out _)); break;
                case FunDoes.Pipe: Move(_scene.Parks.PipeDropIn()); break;
                case FunDoes.Lamps: ToLamps(); break;
                case FunDoes.Gear: Sheet.Close(); _app.OpenGear(); break;
                case FunDoes.Outrun:
                    if (Resume()) _rides.Modes.RideOutrun();
                    else _app.OnRide(Mode.outrun);
                    break;
                case FunDoes.Trial:
                    if (Resume()) _rides.Modes.RideCourse(NearestCourse());
                    else _app.OnRide(Mode.trial);
                    break;
                case FunDoes.Replay:
                    if (Resume()) _rides.OpenReplay();
                    break;
                case FunDoes.Map:
                    if (Resume()) _app.OpenMap();
                    else _app.RideFromMap(Mode.free);
                    break;
                case FunDoes.Resorts: PickResort(); break;
            }
        }

        /// <summary>out of the pause menu and back to the ride; false on the main menu, where a ride has to start</summary>
        bool Resume()
        {
            if (!_rides.Paused) return false;
            _pause.Hide(); // and the page with it
            _rides.Modes.Unpaused(Time.frameCount);
            return true;
        }

        /// <summary>the rider at (pack x, y, heading in radians) in Free ride; where his next ride starts stays as he saved it</summary>
        void Move(double[] at)
        {
            if (!Resume()) _app.OnRide(Mode.free);
            _rides.Modes.GoTo(at[0], at[1], at[2]);
        }

        /// <summary>the highest lamp, so the lit run is below him, and night if the lamps are out at this hour</summary>
        void ToLamps()
        {
            var pack = _resort.Pack;
            var top = pack.Features.Lights.Poles.Where(LampField.Whole).OrderByDescending(p => pack.DemHeight(p.X, p.Y)).First();
            Move(_maps.ClearSnow(top.Aim[0], top.Aim[1]));
            if (LampField.On(_scene.Sky.TrueSunElevation) >= 0.5) return;
            var hour = SettingsRows.ById("timeOfDay");
            hour.set(_app.Settings, SettingsRows.Night);
            _settings.Changed("save");
            _settings.Changed(hour.What);
            _app.Hud.Toast("Night, for the lamps. Time of day on the pause menu brings the sun back.");
        }

        string NearestCourse()
        {
            var r = _rides.Session.Rider;
            return _rides.Modes.EnsureTrial().All.OrderBy(c => Geom2D.Length(c.start[0] - r.X, c.start[1] - r.Y)).First().id;
        }

        /// <summary>the picker is on the main menu, so a paused ride ends first</summary>
        void PickResort()
        {
            if (_rides.Paused) _app.BackToMenu();
            else Sheet.Close();
            _app.OpenPicker();
        }
    }
}
