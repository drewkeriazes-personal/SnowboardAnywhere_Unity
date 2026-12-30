namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the rider is doing, for the hints</summary>
    public struct HintState
    {
        /// <summary>a lift carries the rider</summary>
        public bool OnLift;
        public bool OutrunRunning, OnFoot, OnGround;
        /// <summary>a lift's zone or approach is near (LiftRide.nearby)</summary>
        public bool LiftNearby;
        /// <summary>a rail or box is just ahead, or under the board, and the triggers turn the board on it (RailTurn)</summary>
        public bool RailAhead, OnRail;
        /// <summary>the triggers swing the board on the snow (Sim.Swing)</summary>
        public bool Swings;
        /// <summary>bent legs soften a landing (Sim.LandTune)</summary>
        public bool Soaks;
    }

    /// <summary>
    /// The corner hints while riding: only the keys that matter right now (the full list is in Settings > Controls), in
    /// the controller's own buttons when one is in use. Rich text; the second line of the riding hints after a "\n".
    /// Port of game/src/ui/KeyHints.ts.
    /// </summary>
    public static class KeyHints
    {
        /// <summary>the standard mapping's Start / Options button</summary>
        const int PadStart = 9;
        const string Dot = " · ";

        /// <summary>the hints for this frame; by a lift they name the strap key's unstrap whenever it is bound</summary>
        public static string Text(IKeyLabels keys, bool usingPad, in HintState s)
        {
            string K(string a) => keys.K(a);
            // the pad and the keyboard differ only in these words
            string up = keys.K1("tuck"), down = keys.K1("brake"), stick = keys.Stick('L');
            string steer = usingPad ? stick : $"{K("left")} {K("right")}";
            string look = usingPad ? keys.Stick('R') : K("look");
            string walk = usingPad ? stick : $"{up}{keys.K1("left")}{down}{keys.K1("right")}";
            string popDir = usingPad ? $"{stick} up / down" : $"{up} / {down}";
            string balance = usingPad ? stick : $"{up} / {down}";
            string pause = usingPad ? keys.Pg(PadStart) + " pause" : $"hold {K("restart")} restart{Dot}Esc pause";
            // the triggers swing: on a pad the tuck is both of them, and the press buttons flip
            string across = $"{K("acrossLeft")} {K("acrossRight")}";
            string tuck = s.Swings && usingPad ? $"{K("acrossLeft")} + {K("acrossRight")}" : K("tuck");
            string front = s.Swings ? K("pressNose") : K("tuck"), back = s.Swings ? K("pressTail") : K("brake");
            string loads = s.Swings ? $"+ {front} / {back} loads a front / back flip, then {balance} balance"
                : $"+ {popDir} nollie / ollie, loads a flip, then {balance} balance; + press: cancel";
            string stop = s.Swings ? $"{across} swing the board: check, stop" : $"{K("brake")} brake";
            string press = s.Swings ? $"{K("pressNose")} {K("pressTail")} press (+ swing: butter)" : $"{K("pressNose")} {K("pressTail")} press ({balance} balance)";
            bool strapBound = keys.PadKey("board").Length > 0 || keys.Keys("board").Length > 0;
            string strap = strapBound ? $"{K("board")} unstrap{Dot}" : "";

            if (s.OnLift) return $"{K("lift")} skip{Dot}{K("tuck")} hold for 5x{Dot}{K("glance")} look behind{Dot}{look} look around";
            if (s.OutrunRunning) return $"{K("boost")} boost{Dot}{K("glance")} look behind{Dot}{K("jump")} jump";
            if (s.OnFoot)
                return $"{walk} walk{Dot}{K("grab")} sprint{Dot}{K("jump")} jump / climb{Dot}{K("lift")} strap in{Dot}"
                    + $"{K("glance")} look behind";
            if (s.OnRail)
                return $"{steer} balance{Dot}hold {K("acrossLeft")} {K("acrossRight")} turn left / right, let go: stay there{Dot}"
                    + $"off the end straight or switch{Dot}"
                    + $"{K("pressNose")} {K("pressTail")} press{Dot}"
                    + $"hold {K("jump")} and let go: pop";
            if (s.RailAhead)
                return $"{K("jump")} let go: 50-50{Dot}then hold {K("acrossLeft")} or {K("acrossRight")} to turn, "
                    + "let go across: boardslide";
            if (!s.OnGround)
                return $"{steer}{(s.Swings ? $" or {across}" : "")} spin{Dot}{front} front flip{Dot}{back} backflip{Dot}{K("grab")} grab{(s.Soaks ? ", hold it to soak the landing" : "")} ({(s.Swings ? "load a flip with the jump, or it only tips you" : "set up on the snow: the full trick")})";
            if (s.LiftNearby) return $"{K("lift")} ride the lift{Dot}{strap}{stop}";
            return $"{steer} steer{(s.Swings && usingPad ? $"{Dot}{stick} up downhill" : "")}{Dot}{tuck} tuck{Dot}{stop}{Dot}hold {K("jump")} jump (+ {steer}{(s.Swings ? $" or {across}" : "")} winds up a spin; "
                + $"{loads}){Dot}"
                + $"{K("grab")} squat (+ steer: hard carve){Dot}{press}{Dot}"
                + $"hold {K("skate")} skate (back foot out{(s.Swings ? $"; + {across}: spin the board, {(usingPad ? stick + " back" : down)} leans him back onto his edge" : "")})\n"
                + $"{K("lift")} interact{Dot}hold {K("glance")} look behind{Dot}{K("camera")} camera{Dot}{K("map")} map{Dot}{pause}";
        }

        /// <summary>the hints with a one-time note above them, bold on its own line ("" for none)</summary>
        public static string WithNote(string note, string hints) => note.Length > 0 ? $"<b>{note}</b>\n{hints}" : hints;

        /// <summary>shown above the hints for a session whose saved keys predate the default layout</summary>
        public const string KeysNote = "New default key layout available: Settings > Controls > Reset keys";
    }
}
