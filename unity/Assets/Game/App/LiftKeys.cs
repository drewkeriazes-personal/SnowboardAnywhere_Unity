using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>what E does on a riding frame</summary>
    enum LiftPress { None, Interact, OpenPicker }

    /// <summary>
    /// The lift and strap keys' rules (TS RidingState's E and B, Modes.liftSkipBlocked): E boards or skips to the top,
    /// except in a zone of two or more lifts, where it opens the picker, and on a lift while an Outrun chase runs. B
    /// straps in or out anywhere, E does too away from lifts; a refused strap says why for <see cref="SayFor"/> s (TS
    /// RideFrame.say). LiftFlow draws the picker and the prompt.
    /// </summary>
    sealed class LiftKeys
    {
        public const double SayFor = 1.5;

        string _boardMsg = "";
        double _boardMsgLeft;

        /// <summary>
        /// E (<paramref name="pressed"/>) as the ride frame's interact (TS RidingState: interact and not detached, and no
        /// skip while Outrun runs). <paramref name="pickerFrame"/>: the picker picked or closed this frame on this key.
        /// </summary>
        public static LiftPress Interact(bool pressed, LiftRide lift, bool pickerFrame, bool detached, bool outrunRunning)
        {
            if (!pressed || lift == null || pickerFrame || detached) return LiftPress.None;
            if (!lift.riding && lift.canBoard && lift.choices.Count > 1) return LiftPress.OpenPicker;
            return outrunRunning && lift.riding ? LiftPress.None : LiftPress.Interact;
        }

        /// <summary>
        /// The strap keys this frame: the strap key (<paramref name="board"/>) anywhere, but not while a chase runs and L3
        /// also boosts; E (<paramref name="interact"/>) when no lift is near; never on a lift or in free fly. True when an
        /// unstrap started (the ride's trial stops, TS modes.interrupt). <paramref name="rider"/> null: no session yet.
        /// </summary>
        public bool Strap(bool board, bool interact, bool boost, bool outrunRunning, bool pickerFrame, bool detached, Rider rider,
            LiftRide lift)
        {
            interact &= !pickerFrame; // the E that picked or closed the picker
            bool riding = lift != null && lift.riding;
            bool ask = (board && !(boost && outrunRunning)) || (interact && !riding && lift?.nearby == null);
            if (!ask || detached || riding || rider == null) return false;
            string why = rider.ToggleBoard();
            Say(why == "fast" ? "slow down to unstrap" : why == "moving" ? "stand still to strap in" : why == "air" ? "land first" : "");
            return why == "" && rider.StrapState == StrapState.Off;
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
    }
}
