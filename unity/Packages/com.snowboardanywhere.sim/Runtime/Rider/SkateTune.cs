using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The feel numbers of skating on his own (<see cref="Skater"/>) and the `-autoSkate` knobs over them. Realistic only:
    /// Arcade skates on the button alone, and so does a rider nobody sets. Unity-only (no TS twin).
    /// </summary>
    public sealed class SkateTune
    {
        public static readonly SkateTune Off = new SkateTune(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, Tuning.SkateUnclip, Tuning.SkateClip);
        public static readonly SkateTune Real =
            new SkateTune(true, 2.5, 4.2, 3, 2, 60, 9, 45, 0.3, 0.5, 1, Tuning.SkateUnclip, Tuning.SkateClip);

        static readonly string[] Names = { "from", "top", "again", "low", "ahead", "climb", "up", "pull", "settle", "rest", "unclip", "clip" };

        public readonly bool On;
        /// <summary>he unclips under this speed; pushes no faster than Top; and glides down to Again before the next push (m/s)</summary>
        public readonly double From, Top, Again;
        /// <summary>the slowest he means to be going anywhere on the way (m/s), over this far ahead (m, at most 200)</summary>
        public readonly double Low, Ahead;
        /// <summary>the steepest climb he skates (degrees): past about 10 one foot can't hold him on groomed snow</summary>
        public readonly double Climb;
        /// <summary>facing within this of straight up it (degrees) he means to climb it; further round, forward is down it. Past about
        /// 45 the hill pulls the one-footed board round</summary>
        public readonly double Up;
        /// <summary>a hill carries him when it pulls this much harder than the snow drags (m/s^2)</summary>
        public readonly double Pull;
        /// <summary>carried for this long he clips in, and then stays in for this long (s)</summary>
        public readonly double Settle, Rest;
        /// <summary>how long the foot takes out of its binding, and back in (s)</summary>
        public readonly double Unclip, Clip;

        SkateTune(bool on, double from, double top, double again, double low, double ahead, double climb, double up, double pull,
            double settle, double rest, double unclip, double clip)
        {
            On = on; From = from; Top = top; Again = again; Low = low; Ahead = ahead; Climb = Math.Min(climb, 45); Up = up; Pull = pull;
            Settle = settle; Rest = rest;
            // both are divided by
            Unclip = Math.Max(Tuning.Step, unclip); Clip = Math.Max(Tuning.Step, clip);
        }

        /// <summary>
        /// Reads `-autoSkate`: `off`, or knobs over Realistic's numbers (<see cref="Knobs.Read"/>). Null or empty is Realistic's;
        /// Arcade is always off.
        /// </summary>
        public static SkateTune Parse(string text, JumpMode mode)
        {
            var d = Real;
            text = (text ?? "").Trim();
            if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return Off;
            var v = new[] { d.From, d.Top, d.Again, d.Low, d.Ahead, d.Climb, d.Up, d.Pull, d.Settle, d.Rest, d.Unclip, d.Clip };
            Knobs.Read("auto skate", text, Names, v);
            return mode == JumpMode.Arcade ? Off
                : new SkateTune(true, v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11]);
        }

        public override string ToString() => On ? string.Format(CultureInfo.InvariantCulture,
            "from={0},top={1},again={2},low={3},ahead={4},climb={5},up={6},pull={7},settle={8},rest={9},unclip={10},clip={11}",
            From, Top, Again, Low, Ahead, Climb, Up, Pull, Settle, Rest, Unclip, Clip) : "off";
    }
}
