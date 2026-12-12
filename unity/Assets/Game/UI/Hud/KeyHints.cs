namespace SnowboardAnywhere.Game.UI
{
    /// <summary>How an action's key reads in a hint or prompt: the controller's glyphs while one is in use, else the bound keys.</summary>
    public interface IKeyLabels
    {
        /// <summary>the action's buttons while a pad is in use, else every bound key, marked as a key</summary>
        string K(string action);
        /// <summary>the action's first key binding only, unmarked (the walk cluster reads "WASD")</summary>
        string K1(string action);
        /// <summary>the action's controller buttons, "" on the keyboard or with none bound</summary>
        string PadKey(string action);
        /// <summary>every key bound to the action as text, "" with none</summary>
        string Keys(string action);
        /// <summary>one controller button (the standard mapping's index)</summary>
        string Pg(int button);
        /// <summary>a stick, 'L' or 'R'</summary>
        string Stick(char side);
    }

    /// <summary>what the rider is doing, for the hints</summary>
    public struct HintState
    {
        /// <summary>a lift carries the rider</summary>
        public bool OnLift;
        public bool OutrunRunning, OnFoot, OnGround;
        /// <summary>a lift's zone or approach is near (LiftRide.nearby)</summary>
        public bool LiftNearby;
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

        /// <summary>
        /// The hints for this frame. <paramref name="strapKey"/>: the strap key works, so the hints by a lift name it
        /// with the unstrap (TS shows it whenever the key or button is bound).
        /// </summary>
        public static string Text(IKeyLabels keys, bool usingPad, in HintState s, bool strapKey)
        {
            string K(string a) => keys.K(a);
            string strap = strapKey && (keys.PadKey("board").Length > 0 || keys.Keys("board").Length > 0) ? $"{K("board")} unstrap{Dot}" : "";
            if (usingPad)
            {
                string L = keys.Stick('L');
                if (s.OnLift) return $"{K("lift")} skip{Dot}{K("tuck")} hold for 5x{Dot}{K("glance")} look behind{Dot}{keys.Stick('R')} look around";
                if (s.OutrunRunning) return Outrun(keys);
                if (s.OnFoot) return $"{L} walk{Dot}{K("grab")} sprint{Dot}{K("jump")} jump / climb{Dot}{K("lift")} strap in{Dot}{K("glance")} look behind";
                if (!s.OnGround) return $"{L} spin{Dot}{K("tuck")} front flip{Dot}{K("brake")} backflip{Dot}{K("grab")} grab";
                if (s.LiftNearby) return $"{K("lift")} ride the lift{Dot}{strap}{K("brake")} brake";
                return $"{L} steer{Dot}{K("tuck")} tuck{Dot}{K("brake")} brake{Dot}hold {K("jump")} jump (+ {L} up / down nollie / ollie){Dot}"
                    + $"{K("grab")} squat (+ steer: hard carve){Dot}{K("pressNose")} {K("pressTail")} press ({L} balance){Dot}hold {K("skate")} skate (back foot out)\n"
                    + $"{K("lift")} interact{Dot}hold {K("glance")} look behind{Dot}{K("camera")} camera{Dot}{K("map")} map{Dot}{keys.Pg(PadStart)} pause";
            }
            string up = keys.K1("tuck"), down = keys.K1("brake");
            if (s.OnLift) return $"{K("lift")} skip{Dot}{K("tuck")} hold for 5x{Dot}{K("glance")} look behind{Dot}{K("look")} look around";
            if (s.OutrunRunning) return Outrun(keys);
            if (s.OnFoot) return $"{up}{keys.K1("left")}{down}{keys.K1("right")} walk{Dot}{K("grab")} sprint{Dot}{K("jump")} jump / climb{Dot}{K("lift")} strap in{Dot}{K("glance")} look behind";
            if (!s.OnGround) return $"{K("left")} {K("right")} spin{Dot}{K("tuck")} front flip{Dot}{K("brake")} backflip{Dot}{K("grab")} grab";
            if (s.LiftNearby) return $"{K("lift")} ride the lift{Dot}{strap}{K("brake")} brake";
            return $"{K("left")} {K("right")} steer{Dot}{K("tuck")} tuck{Dot}{K("brake")} brake{Dot}hold {K("jump")} jump (+ {up} / {down} nollie / ollie){Dot}"
                + $"{K("grab")} squat (+ steer: hard carve){Dot}{K("pressNose")} {K("pressTail")} press ({up} / {down} balance){Dot}hold {K("skate")} skate (back foot out)\n"
                + $"{K("lift")} interact{Dot}hold {K("glance")} look behind{Dot}{K("camera")} camera{Dot}{K("map")} map{Dot}hold {K("restart")} restart{Dot}Esc pause";
        }

        static string Outrun(IKeyLabels keys) => $"{keys.K("boost")} boost{Dot}{keys.K("glance")} look behind{Dot}{keys.K("jump")} jump";

        /// <summary>the hints with a one-time note above them, bold on its own line ("" for none)</summary>
        public static string WithNote(string note, string hints) => note.Length > 0 ? $"<b>{note}</b>\n{hints}" : hints;

        /// <summary>shown above the hints for a session whose saved keys predate the default layout</summary>
        public const string KeysNote = "New default key layout available: Settings > Controls > Reset keys";
    }
}
