using System;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride's half of the lift ride and the strap (TS LiftPickState and ContextPrompt), over the rules in
    /// <see cref="LiftKeys"/> and <see cref="LiftPick"/>: the lift picker over the ride, which holds the rider still (a pick
    /// boards that lift), and the prompt naming the lift you are on or near, or the strap key. It reads the frame, the
    /// settings and the input kind from Unity and passes them in.
    /// </summary>
    sealed class LiftFlow
    {
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly KeyLabels _keys;
        readonly LiftPick _pick;
        readonly LiftKeys _rules = new LiftKeys();

        /// <param name="mutePad">the ride's controller buttons held now read as up until let go</param>
        public LiftFlow(Hud hud, Settings settings, RideScene scene, Action mutePad)
        {
            _settings = settings;
            _scene = scene;
            _keys = new KeyLabels(settings, ContextPrompt.Key);
            _pick = new LiftPick(hud.liftPicker, NameOf, _keys, mutePad);
            // only a pick or a close mutes the frame: Hud hiding the picker as the ride leaves fires neither
            hud.liftPicker.OnPick = i => _pick.Picked(i, Time.frameCount, Ride, _scene.Session?.Rider);
            hud.liftPicker.OnClose = () => _pick.Closed(Time.frameCount);
        }

        LiftRide Ride => _scene.Session?.Lift;
        public bool Picking => _pick.Picking;
        /// <summary>this frame the picker picked or closed</summary>
        public bool PickerFrame => _pick.PickerFrame(Time.frameCount);

        /// <summary>
        /// E (<paramref name="pressed"/>) as the ride frame's interact (<see cref="LiftKeys.Interact"/>); in the zones of
        /// two or more lifts it opens the picker instead and returns false
        /// </summary>
        public bool Interact(bool pressed, bool outrunRunning) => _pick.Interact(pressed, Time.frameCount, Ride, _scene.Session?.Rider,
            _scene.Detached, outrunRunning, _settings.metric, _settings.KeysOf("lift"));

        /// <summary>the strap keys this frame (<see cref="LiftKeys.Strap"/>); true when an unstrap started</summary>
        public bool Strap(bool board, bool interact, bool boost, bool outrunRunning) =>
            _rules.Strap(board, interact, boost, outrunRunning, PickerFrame, _scene.Detached, _scene.Session?.Rider, Ride);

        /// <summary>the strap message showing now, "" for none</summary>
        public string BoardMsg => _rules.BoardMsg;

        /// <summary>the strap message's clock (each HUD frame)</summary>
        public void Tick(double dt) => _rules.Tick(dt);

        /// <summary>the interact key while the picker is open, when it is rebound off E (MenuNav reads E itself)</summary>
        public void PickerKey(bool pressed) => _pick.PickerKey(pressed, Time.frameCount);

        /// <summary>the prompt for this frame ("" for none)</summary>
        public string Prompt()
        {
            var s = _scene.Session;
            if (s == null) return "";
            return _pick.Prompt(new ContextPromptState
            {
                Ride = s.Lift, OnLift = s.OnLift, Detached = _scene.Detached, Rider = s.Rider, BoardMsg = BoardMsg,
                UsingPad = MenuNav.lastWasPad, Metric = _settings.metric, LookKey = _keys.Look(),
            });
        }

        static string NameOf(LiftLine l) => (l as LiftRuntime)?.feature.Name;
    }
}
