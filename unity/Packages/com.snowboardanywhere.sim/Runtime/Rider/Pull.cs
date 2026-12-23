using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What he means by a pull, from how the finger moved and nothing else. How deep it is says how far across. Near the top he is
    /// working the edge, so the board stays where it is. Thrown in and let go is a speed check, so the board goes out before it
    /// comes back. Unity-only (no TS twin).
    /// </summary>
    static class Pull
    {
        /// <summary>once all the way across the board stays there down to this depth, so easing off the edge does not swing it</summary>
        const double Eases = 0.7;
        /// <summary>as deep as this, this soon after the first touch (s), it was thrown and not squeezed</summary>
        const double Thrown = 0.6, Soon = 0.15;
        /// <summary>let up by this much this soon (s) he never meant to hold it; the board goes this share of the way out first</summary>
        const double LetUp = 0.3, Brief = 0.4, Slash = 0.55;

        /// <summary>
        /// One step of the pull that has the board: its `side` (0 none), `depth`, `time` since the first touch and the share across it
        /// asks for. `free` is false where a speed check has no place: a tuck, a jump, the air, a press.
        /// </summary>
        internal static void Read(Rider r, double side, double depth, double time, double want, bool free)
        {
            var s = r.Triggers;
            if (side != 0 && side != s.Side) { s.Top = s.Threw = s.Checking = false; s.Deepest = 0; }
            if (side != 0)
            {
                s.Deepest = Math.Max(s.Deepest, depth);
                s.Threw |= depth >= Thrown && time <= Soon;
                s.Checking |= s.Threw && time <= Brief && depth < s.Deepest - LetUp;
                s.Top = depth >= Swing.Full || s.Top && depth > Eases;
                // not while it still waits for the other trigger, or gives way to it
                if (s.Top && want >= Swing.Across(Eases)) want = 1;
            }
            double check = Math.Min(Slash, Swing.Across(s.Deepest));
            if (s.Checking && free && !(r.BrakeSide == s.Side && Swing.Share(r) >= check - 0.01))
            {
                side = s.Side; want = Math.Max(want, check); depth = Math.Max(depth, Swing.Full);
            }
            else s.Checking = false;
            if (side == 0 || s.Threw && !s.Checking && time > Brief) s.Threw = false;
            s.Side = side; s.Want = side == 0 ? 0 : want; s.Depth = side == 0 ? 0 : depth;
        }
    }
}
