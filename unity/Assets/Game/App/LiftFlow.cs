using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride's half of the lift ride (TS RidingState's E, LiftPickState and ContextPrompt's lift rows): E this frame
    /// becomes the session's interact (board, skip to the top), except in the zones of two or more lifts, where it opens
    /// the lift picker over the ride, and while an Outrun chase runs, when a lift can't be skipped (TS Modes.liftSkipBlocked).
    /// The picker holds the rider still; a pick boards that lift. The prompt names the lift you are on or near.
    /// </summary>
    sealed class LiftFlow
    {
        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        /// <summary>the frame the picker picked or closed: its E, Enter or Esc is not also a ride press (TS padMute)</summary>
        int _pickerFrame = -1;

        public LiftFlow(Hud hud, Settings settings, RideScene scene)
        {
            _hud = hud;
            _settings = settings;
            _scene = scene;
            var picker = hud.liftPicker;
            picker.OnPick = i =>
            {
                _pickerFrame = Time.frameCount;
                var lr = Ride;
                if (lr != null && i < lr.choices.Count) lr.boardLift(_scene.Session.Rider, lr.choices[i]);
            };
            picker.OnClose = () => _pickerFrame = Time.frameCount;
        }

        LiftRide Ride => _scene.Session?.Lift;
        public bool Picking => _hud.liftPicker.IsOpen;
        /// <summary>this frame the picker picked or closed</summary>
        public bool PickerFrame => Time.frameCount == _pickerFrame;

        /// <summary>
        /// E (<paramref name="pressed"/>) as the ride frame's interact (TS RidingState: interact and not detached, and no
        /// skip while Outrun runs); in the zones of two or more lifts it opens the picker instead and returns false
        /// </summary>
        public bool Interact(bool pressed, bool outrunRunning)
        {
            var lr = Ride;
            if (!pressed || lr == null || PickerFrame || _scene.Detached) return false;
            if (!lr.riding && lr.canBoard && lr.choices.Count > 1) { OpenPicker(lr); return false; }
            return !(outrunRunning && lr.riding);
        }

        /// <summary>the interact key while the picker is open, when it is rebound off E (MenuNav reads E itself)</summary>
        public void PickerKey(bool pressed)
        {
            if (pressed && !PickerFrame) _hud.liftPicker.PickFocused();
        }

        void OpenPicker(LiftRide lr)
        {
            var r = _scene.Session.Rider;
            _hud.liftPicker.LiftKey = _settings.KeysOf("lift");
            _hud.liftPicker.Show(lr.choices.Select(l => new LiftChoice
            {
                Name = NameOf(l), Kind = LiftPicker.KindName(l.kind),
                Dist = Dist(Geom2D.Length(l.bottom[0] - r.X, l.bottom[1] - r.Y)),
            }).ToList());
        }

        /// <summary>the prompt for this frame ("" for none)</summary>
        public string Prompt()
        {
            var s = _scene.Session;
            if (s == null) return "";
            bool pad = MenuNav.lastWasPad;
            return LiftPrompt.Text(new LiftPromptState
            {
                Ride = s.Lift, OnLift = s.OnLift, Detached = _scene.Detached, Rider = s.Rider, UsingPad = pad, Metric = _settings.metric,
                Name = NameOf, Key = Key, LookKey = LiftPrompt.Key(pad ? "R stick" : LookKeys()),
            });
        }

        string LookKeys() => _settings.KeysOf("look") is var k && k.Length > 0 ? k : "Alt";

        static string NameOf(LiftLine l) => (l as LiftRuntime)?.feature.Name;

        string Dist(double m) => _settings.metric ? $"{Units.F(m, 0)} m" : $"{Units.F(m * 3.28084, 0)} ft";

        /// <summary>TS KeyLabels.k: the pad's glyphs while the pad is in use, else the keyboard keys</summary>
        string Key(string action)
        {
            var buttons = _settings.padKeys(action);
            if (MenuNav.lastWasPad && buttons.Count > 0)
                return LiftPrompt.Key(string.Join(" / ", buttons.Select(b => MenuNav.PadGlyph(MenuNav.padKind, b))));
            return LiftPrompt.Key(_settings.KeysOf(action));
        }
    }
}
