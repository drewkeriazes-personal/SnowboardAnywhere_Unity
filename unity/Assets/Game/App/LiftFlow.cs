using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride's half of the lift ride and the strap (TS LiftPickState and ContextPrompt), over the rules in
    /// <see cref="LiftKeys"/>: the lift picker over the ride, which holds the rider still (a pick boards that lift), and
    /// the prompt naming the lift you are on or near, or the strap key.
    /// </summary>
    sealed class LiftFlow
    {
        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly KeyLabels _keys;
        /// <summary>the frame the picker picked or closed: its E, Enter or Esc is not also a ride press (TS padMute)</summary>
        int _pickerFrame = -1;
        readonly LiftKeys _rules = new LiftKeys();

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
        /// E (<paramref name="pressed"/>) as the ride frame's interact (<see cref="LiftKeys.Interact"/>); in the zones of
        /// two or more lifts it opens the picker instead and returns false
        /// </summary>
        public bool Interact(bool pressed, bool outrunRunning)
        {
            var press = LiftKeys.Interact(pressed, Ride, PickerFrame, _scene.Detached, outrunRunning);
            if (press == LiftPress.OpenPicker) OpenPicker(Ride);
            return press == LiftPress.Interact;
        }

        /// <summary>the strap keys this frame (<see cref="LiftKeys.Strap"/>); true when an unstrap started</summary>
        public bool Strap(bool board, bool interact, bool boost, bool outrunRunning) =>
            _rules.Strap(board, interact, boost, outrunRunning, PickerFrame, _scene.Detached, _scene.Session?.Rider, Ride);

        /// <summary>the strap message showing now, "" for none</summary>
        public string BoardMsg => _rules.BoardMsg;

        /// <summary>the strap message's clock (each HUD frame)</summary>
        public void Tick(double dt) => _rules.Tick(dt);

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
