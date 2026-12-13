using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride's half of the lift ride and the strap (TS RidingState's E and B, LiftPickState and ContextPrompt): E this
    /// frame becomes the session's interact (board, skip to the top), except in the zones of two or more lifts, where it
    /// opens the lift picker over the ride, and while an Outrun chase runs, when a lift can't be skipped (TS
    /// Modes.liftSkipBlocked). The picker holds the rider still; a pick boards that lift. B straps in or out anywhere, and E
    /// does too away from lifts; a refused strap says why for a moment. The prompt names the lift you are on or near, or
    /// the strap key.
    /// </summary>
    sealed class LiftFlow
    {
        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly KeyLabels _keys;
        /// <summary>the frame the picker picked or closed: its E, Enter or Esc is not also a ride press (TS padMute)</summary>
        int _pickerFrame = -1;
        /// <summary>why the last strap was refused, shown for <see cref="SayFor"/> s (TS RideFrame.say)</summary>
        string _boardMsg = "";
        double _boardMsgLeft;
        const double SayFor = 1.5;

        public LiftFlow(Hud hud, Settings settings, RideScene scene)
        {
            _hud = hud;
            _settings = settings;
            _scene = scene;
            _keys = new KeyLabels(settings, ContextPrompt.Key);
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

        /// <summary>
        /// The strap keys this frame (TS RidingState): the strap key (<paramref name="board"/>) anywhere, but not while a
        /// chase runs and L3 also boosts; E (<paramref name="interact"/>) when no lift is near; never on a lift or in free
        /// fly. True when an unstrap started (the ride's trial stops, TS modes.interrupt).
        /// </summary>
        public bool Strap(bool board, bool interact, bool boost, bool outrunRunning)
        {
            interact &= !PickerFrame; // the E that picked or closed the picker
            var s = _scene.Session;
            var lr = s?.Lift;
            bool riding = lr != null && lr.riding;
            bool ask = (board && !(boost && outrunRunning)) || (interact && !riding && lr?.nearby == null);
            if (!ask || _scene.Detached || riding || s == null) return false;
            var r = s.Rider;
            string why = r.ToggleBoard();
            Say(why == "fast" ? "slow down to unstrap" : why == "moving" ? "stand still to strap in" : why == "air" ? "land first" : "");
            return why == "" && r.StrapState == StrapState.Off;
        }

        /// <summary>a strap message for a moment; "" clears the one showing</summary>
        void Say(string msg)
        {
            _boardMsg = msg;
            _boardMsgLeft = msg.Length > 0 ? SayFor : 0;
        }

        /// <summary>the strap message showing now, "" for none</summary>
        public string BoardMsg => _boardMsgLeft > 0 ? _boardMsg : "";

        /// <summary>the strap message's clock (each HUD frame)</summary>
        public void Tick(double dt) => _boardMsgLeft -= dt;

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
            return ContextPrompt.Text(new ContextPromptState
            {
                Ride = s.Lift, OnLift = s.OnLift, Detached = _scene.Detached, Rider = s.Rider, BoardMsg = BoardMsg, UsingPad = pad,
                Metric = _settings.metric, Name = NameOf, Key = _keys.K, PadKey = _keys.PadKey, Keys = _keys.Keys, LookKey = _keys.Look(),
            });
        }

        static string NameOf(LiftLine l) => (l as LiftRuntime)?.feature.Name;

        string Dist(double m) => _settings.metric ? $"{Units.F(m, 0)} m" : $"{Units.F(m * 3.28084, 0)} ft";
    }
}
