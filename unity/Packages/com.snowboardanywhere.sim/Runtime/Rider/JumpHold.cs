using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What holding jump costs. A held ollie or nollie is a load: a press on the press balance (<see cref="Press"/>,
    /// <see cref="Rider.Loading"/>) whose balance at the release scales the ollie's flex. A flat charge sat full for
    /// <see cref="JumpHoldTune.Hold"/> s bleeds away, so a jump is a timing choice. A press button pressed while jump is
    /// held cancels the jump into a press. Unity-only (no TS twin).
    /// </summary>
    public static class JumpHold
    {
        /// <summary>
        /// Before the lean, every step: a press button pressed (its value newly non-zero) while jump is held cancels the
        /// jump. The charge and spin wind-up clear and stay clear, the release will not pop, and a load carries on as a
        /// plain press, its balance and all. Letting go of jump ends the cancel and the full-hold clock.
        /// </summary>
        public static void Step(Rider r, Input input)
        {
            int press = Geom2D.Sign(input.PressButton);
            bool down = press != 0 && press != r.PressButtonWas;
            r.PressButtonWas = press;
            if (!input.JumpHeld) { r.JumpCancelled = false; r.JumpFullT = 0; return; }
            if (!down || r.JumpCancelled || r.Unstrapped) return;
            r.JumpCancelled = true;
            r.SpendJump();
            r.SpinCharge = 0;
            r.Loading = false;
        }

        /// <summary>
        /// The lean the inputs ask for this step: the press button once a jump is cancelled into a press, the loaded end
        /// while a load is held (W / S balance it then), else the input's lean.
        /// </summary>
        public static double LeanWanted(Rider r, Input input) =>
            r.JumpCancelled ? Geom2D.Sign(input.PressButton) : r.Loading && input.JumpHeld ? r.PressDir : input.Lean;

        /// <summary>
        /// One step of jump held on the snow (not cancelled): the charge fills at 1.6 /s, and a charge that is not riding a
        /// load sits full for <see cref="JumpHoldTune.Hold"/> s, then bleeds at <see cref="JumpHoldTune.Bleed"/> /s to
        /// nothing and stays there until jump is let go.
        /// </summary>
        public static void Charge(Rider r, double dt)
        {
            var t = r.HoldTune;
            if (r.Loading) r.JumpFullT = 0;
            else if (r.JumpCharge >= 1 || r.JumpFullT > 0) r.JumpFullT += dt;
            r.JumpCharge = r.JumpFullT > t.Hold ? Math.Max(0, r.JumpCharge - dt * t.Bleed) : Math.Min(1, r.JumpCharge + dt * 1.6);
        }

        /// <summary>
        /// The share of the ollie's flex a load's release keeps: all of it within <see cref="JumpHoldTune.Centre"/> of the
        /// meter's middle, falling to none at the meter's ends. 1 for anything but a load.
        /// </summary>
        public static double PopShare(Rider r)
        {
            if (!r.Loading) return 1;
            double c = Math.Min(0.99, r.HoldTune.Centre), b = Math.Abs(r.PressBalance);
            return b <= c ? 1 : Math.Max(0, (1 - b) / (1 - c));
        }

        /// <summary>The loaded end caught: the jump is spent, and the release does nothing.</summary>
        public static void Caught(Rider r)
        {
            r.SpendJump();
            r.JumpCancelled = true;
        }
    }

    /// <summary>The feel numbers of <see cref="JumpHold"/>, per jump mode, and the `-jumpHold` knobs over them.</summary>
    public sealed class JumpHoldTune
    {
        public static readonly JumpHoldTune Arcade = new JumpHoldTune(1, 0.4, 1, 1);
        public static readonly JumpHoldTune Real = new JumpHoldTune(1, 0.25, 1, 1);

        /// <summary>the load's drift, jitter and push as a share of a press's</summary>
        public readonly double Drift;
        /// <summary>half the width of the meter's middle (a share of the way to its ends) a release keeps the full flex in</summary>
        public readonly double Centre;
        /// <summary>how long a flat charge sits full before it bleeds (s), and how fast it bleeds (charge per s)</summary>
        public readonly double Hold, Bleed;

        public JumpHoldTune(double drift, double centre, double hold, double bleed)
        {
            Drift = drift; Centre = centre; Hold = hold; Bleed = bleed;
        }

        /// <summary>the jump mode's numbers: Arcade keeps a wider centre for the full pop</summary>
        public static JumpHoldTune For(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : Real;

        /// <summary>
        /// Reads `-jumpHold`: knobs `drift`, `centre`, `hold`, `bleed` as name=number (any subset, a later one wins) over
        /// the jump mode's numbers. Null or empty is <see cref="For"/>. Throws <see cref="FormatException"/> on an unknown
        /// name or a bad or negative number.
        /// </summary>
        public static JumpHoldTune Parse(string text, JumpMode mode)
        {
            var d = For(mode);
            if (string.IsNullOrWhiteSpace(text)) return d;
            double drift = d.Drift, centre = d.Centre, hold = d.Hold, bleed = d.Bleed;
            foreach (var raw in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = raw.Trim();
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || !double.IsFinite(v) || v < 0)
                    throw new FormatException($"jump hold: '{part}' is not name=number (0 or more)");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "drift": drift = v; break;
                    case "centre": centre = v; break;
                    case "hold": hold = v; break;
                    case "bleed": bleed = v; break;
                    default: throw new FormatException($"jump hold: unknown knob '{kv[0].Trim()}' (drift, centre, hold, bleed)");
                }
            }
            return new JumpHoldTune(drift, centre, hold, bleed);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "drift={0},centre={1},hold={2},bleed={3}", Drift, Centre, Hold, Bleed);
    }
}
