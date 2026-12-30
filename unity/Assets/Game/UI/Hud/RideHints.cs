using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The corner hints' clock over a ride: <see cref="KeyHints.Text"/> redrawn at 4 Hz, not every frame (the text only
    /// changes with what the rider does, so the 0.25 s lag is part of what the player sees), with the one-time key layout
    /// note bold above them for its first 25 s, or a tip on the first lift ride and every third after it. One per ride flow;
    /// <see cref="Start"/> begins each session as TS's new RideFrame does. Port of the hints in game/src/states/RideFrame.ts (hudAndMap).
    /// </summary>
    public sealed class RideHints
    {
        /// <summary>the hints redraw this often (s)</summary>
        public const double Every = 0.25;
        /// <summary>how long the key layout note stays over the hints (s)</summary>
        public const double NoteFor = 25;
        /// <summary>a tip on the first lift ride, then on every this many</summary>
        public const int TipEvery = 3;

        /// <summary>asked as a lift ride due a tip begins: its line, null for none</summary>
        public Func<string> LiftTip { get; set; }

        readonly IKeyLabels _keys;
        double _redrawIn, _noteLeft;
        string _note = "", _tip = "";
        bool _onLift;
        int _liftRides;

        public RideHints(IKeyLabels keys) => _keys = keys;

        /// <summary>
        /// A new session: the hints draw on the next <see cref="Tick"/>, a note left from the last session is dropped, and
        /// with <paramref name="keysNote"/> (the saved keys predate the defaults) the note shows. Returns true when the caller
        /// clears and saves the setting, so the note shows once.
        /// </summary>
        public bool Start(bool keysNote)
        {
            _redrawIn = 0;
            _note = keysNote ? KeyHints.KeysNote : "";
            _noteLeft = NoteFor;
            return keysNote;
        }

        /// <summary>after <paramref name="dt"/> s: the hints to draw when a redraw is due, else null (keep what is shown)</summary>
        public string Tick(double dt, bool usingPad, in HintState state)
        {
            TipFrame(state);
            if (_note.Length > 0 && (_noteLeft -= dt) <= 0) _note = "";
            if ((_redrawIn -= dt) > 0) return null;
            _redrawIn = Every;
            return KeyHints.WithNote(_note.Length > 0 ? _note : _tip, KeyHints.Text(_keys, usingPad, state));
        }

        /// <summary>a tip only sits over a lift ride: never while riding, and never with a monster behind him</summary>
        void TipFrame(in HintState state)
        {
            bool boarded = state.OnLift && !_onLift;
            _onLift = state.OnLift;
            if (!state.OnLift || state.OutrunRunning) _tip = "";
            if (boarded && _liftRides++ % TipEvery == 0 && !state.OutrunRunning) _tip = LiftTip?.Invoke() ?? "";
        }
    }
}
