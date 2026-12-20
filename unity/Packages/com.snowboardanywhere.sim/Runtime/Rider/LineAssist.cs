using System;
using System.Globalization;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The soft line assist (FEAT-769): through a baked tree line, a gentle heading pull along it and a speed check before
    /// a turn tighter than the board can carve at the speed carried. It is no rail: the pull fades to nothing at the trench's
    /// rim, as the heading turns away from the line and as the rider steers against it, and it never aims through a trunk.
    /// Both act only through the heading and the drag, so the assist never adds speed. It keeps nothing between steps.
    /// </summary>
    public static class LineAssist
    {
        /// <summary>the heading error (rad) that asks for the full pull rate</summary>
        const double ErrFull = 15 * D2R;
        /// <summary>the heading cone's soft edge: the pull starts fading this far inside <see cref="LineAssistTune.Cone"/></summary>
        const double ConeSoft = 15 * D2R;
        /// <summary>no assist below SlowFrom m/s, all of it from SlowFull (the pivot steers there)</summary>
        const double SlowFrom = 2, SlowFull = 3;
        /// <summary>the stretch a turn's radius is measured over (m), as the side hits measure the line's bends (TreeLines CURV_SPAN)</summary>
        const double Window = 9;
        /// <summary>the check aims for this share of the safe speed, a margin for the rider's own line</summary>
        const double Margin = 0.9;
        /// <summary>the trench's wall beyond the half-width (TreeLines TRENCH_WALL): the corridor ends at its rim</summary>
        const double Wall = 1.1;

        [ThreadStatic] static LineAhead _ahead;

        /// <summary>
        /// One on-snow step, before the carve: the assist's heading rate into c.LinePull (rad/s, + clockwise) and its drag
        /// into c.LineCheck (m/s^2). Both 0 with no lines, the assist off, or the rider off every line.
        /// </summary>
        public static void Step(Rider r, RideStep c, Input input)
        {
            c.LinePull = 0; c.LineCheck = 0;
            var t = r.LineAssist;
            if (r.Lines == null || t == null || t.IsOff || c.Spd < SlowFrom) return;
            var a = _ahead ??= new LineAhead();
            if (!r.Lines.ahead(r.X, r.Y, c.Hx, c.Hy, t.Aim, t.Ahead, Window, a)) return;

            double inLine = 1 - Geom2D.SmoothStep(a.Offset, a.HalfWidth, a.HalfWidth + Wall);
            double off = Math.Abs(RiderMath.Wrap(Math.Atan2(a.Tx, a.Ty) - r.Heading));
            double cone = t.Cone * D2R, along = 1 - Geom2D.SmoothStep(off, Math.Max(0, cone - ConeSoft), cone);
            double err = RiderMath.Wrap(Math.Atan2(a.AimX - r.X, a.AimY - r.Y) - r.Heading);
            // steering against the pull lets go of it by `Free` of the stick: leaving the line is always the rider's call
            double free = input.Steer * err < 0 ? Math.Max(0, 1 - Math.Abs(input.Steer) / Math.Max(1e-6, t.Free)) : 1;
            double w = inLine * along * free * Geom2D.SmoothStep(c.Spd, SlowFrom, SlowFull) * (1 - r.BrakeAmt);
            if (w <= 0) return;

            if (t.Pull > 0 && Clear(r, a))
                c.LinePull = t.Pull * w * t.Rate * Math.Max(-1, Math.Min(1, err / ErrFull));
            if (t.Speed > 0 && !double.IsInfinity(a.Radius))
            {
                // the edge model's lean cap (EdgeModel.Balance, the cap EdgeCap gives in powder): the most lateral g it carves
                var F = c.F;
                double psi = F.PsiMax - (F.PsiMax - F.PsiPowder) * Math.Min(1, c.Powder);
                double aMax = G * c.N[2] * Math.Tan(Math.Min(PhiMax, psi * (1 - F.Angulation))) * c.Snow.turn;
                double vSafe = Margin * Math.Sqrt(Math.Max(0, a.Radius * aMax));
                if (c.Spd > vSafe)
                {
                    double need = (c.Spd * c.Spd - vSafe * vSafe) / (2 * Math.Max(1, a.RadiusAt));
                    c.LineCheck = t.Speed * w * Math.Min(t.Check, need);
                }
            }
        }

        /// <summary>no trunk or wall within the body's radius of the path to the aim point</summary>
        static bool Clear(Rider r, LineAhead a) =>
            r.Collider == null || r.Collider.segmentHit(r.X, r.Y, r.Z + 0.5, a.AimX, a.AimY, r.Z + 0.5, BodyR) >= 1;
    }

    /// <summary>What <see cref="TreeLines.ahead"/> found: the line round the rider and its next stretch (pack metres).</summary>
    public sealed class LineAhead
    {
        /// <summary>the distance to the centreline and the line's half-width there</summary>
        public double Offset, HalfWidth;
        /// <summary>the unit tangent there, in the walking direction (the one nearer the heading)</summary>
        public double Tx, Ty;
        /// <summary>the centreline point the pull aims at</summary>
        public double AimX, AimY;
        /// <summary>the tightest radius ahead (m, Infinity on a straight) and how far along the line its stretch starts</summary>
        public double Radius, RadiusAt;
        /// <summary>the walk's points: the closest point, then the segment ends ahead</summary>
        public readonly double[] Px = new double[48], Py = new double[48];
        public int Points;
    }

    /// <summary>
    /// The line assist's knobs (-lineAssist). <see cref="Arcade"/> is Arcade's assist; Realistic rides with
    /// <see cref="Real"/>, the same feel knobs with the pull and the check at 0 (the mountain mindset's dial: realistic leans
    /// real, so its line rides as baked).
    /// </summary>
    public sealed class LineAssistTune
    {
        public static readonly LineAssistTune Arcade = new LineAssistTune(1, 1, 0.8, 6, 35, 0.25, 18, 3);
        public static readonly LineAssistTune Real = new LineAssistTune(0, 0, 0.8, 6, 35, 0.25, 18, 3);
        /// <summary>no assist (the Rider's default, so the tools, traces and tests ride as before)</summary>
        public static readonly LineAssistTune Off = Real;

        /// <summary>the pull's and the speed check's strength, 0 off and 1 Arcade's</summary>
        public readonly double Pull, Speed;
        /// <summary>the pull's heading rate at full strength (rad/s)</summary>
        public readonly double Rate;
        /// <summary>how far along the centreline the pull aims (m)</summary>
        public readonly double Aim;
        /// <summary>the heading's angle off the line (degrees) past which there is no assist</summary>
        public readonly double Cone;
        /// <summary>the share of the stick steered against the pull that lets go of it completely</summary>
        public readonly double Free;
        /// <summary>how far ahead the speed check looks for a turn (m)</summary>
        public readonly double Ahead;
        /// <summary>the speed check's most drag (m/s^2)</summary>
        public readonly double Check;

        public LineAssistTune(double pull, double speed, double rate, double aim, double cone, double free, double ahead, double check)
        {
            Pull = pull; Speed = speed; Rate = rate; Aim = Math.Max(1, aim); Cone = Math.Min(90, cone); Free = free; Ahead = ahead; Check = check;
        }

        public bool IsOff => !(Pull > 0) && !(Speed > 0);

        /// <summary>the jump mode's assist</summary>
        public static LineAssistTune For(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : Real;

        /// <summary>
        /// Reads `-lineAssist`: `off`, `on` (Arcade's), then knobs `pull`, `speed`, `rate`, `aim`, `cone`, `free`, `ahead`,
        /// `check` as name=number (any subset), over the jump mode's assist; left to right, a later word wins. Null or empty
        /// is <see cref="For"/>. Throws <see cref="FormatException"/> on an unknown name or a bad or negative number.
        /// </summary>
        public static LineAssistTune Parse(string text, JumpMode mode)
        {
            var d = For(mode);
            if (string.IsNullOrWhiteSpace(text)) return d;
            double pull = d.Pull, speed = d.Speed, rate = d.Rate, aim = d.Aim, cone = d.Cone, free = d.Free, ahead = d.Ahead, check = d.Check;
            foreach (var raw in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = raw.Trim();
                if (part.Equals("off", StringComparison.OrdinalIgnoreCase)) { pull = speed = 0; continue; }
                if (part.Equals("on", StringComparison.OrdinalIgnoreCase)) { pull = Arcade.Pull; speed = Arcade.Speed; continue; }
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || !double.IsFinite(v) || v < 0)
                    throw new FormatException($"line assist: '{part}' is not name=number (0 or more)");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "pull": pull = v; break;
                    case "speed": speed = v; break;
                    case "rate": rate = v; break;
                    case "aim": aim = v; break;
                    case "cone": cone = v; break;
                    case "free": free = v; break;
                    case "ahead": ahead = v; break;
                    case "check": check = v; break;
                    default:
                        throw new FormatException(
                            $"line assist: unknown knob '{kv[0].Trim()}' (off, on, pull, speed, rate, aim, cone, free, ahead, check)");
                }
            }
            return new LineAssistTune(pull, speed, rate, aim, cone, free, ahead, check);
        }

        /// <summary>
        /// What a time trial's best records: null with the assist off, `on` for Arcade's, else every knob. Bests with
        /// different labels never mix.
        /// </summary>
        public string Label => IsOff ? null : ToString() == Arcade.ToString() ? "on" : ToString();

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "pull={0},speed={1},rate={2},aim={3},cone={4},free={5},ahead={6},check={7}", Pull, Speed, Rate, Aim, Cone, Free, Ahead, Check);
    }
}
