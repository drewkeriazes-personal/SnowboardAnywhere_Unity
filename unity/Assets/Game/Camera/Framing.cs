using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// How a third-person camera frames the rider, in metres: <see cref="Dist"/> back and <see cref="Height"/> up from the
    /// board, at least <see cref="Clear"/> over the snow under itself (on a steep slope that, not the height, sets how high
    /// it sits), looking <see cref="LookAhead"/> in front of the rider and <see cref="LookUp"/> over the board, or with
    /// <see cref="AimGround"/> over the snow there. <see cref="TuckDrop"/> lowers it in a tuck, <see cref="Side"/> swings it
    /// off to one side, and <see cref="Lead"/> (0..1) is the share of the follow lag cancelled so the distance holds at speed.
    /// </summary>
    public struct Framing
    {
        public float Dist, Height, Clear, LookAhead, LookUp, TuckDrop, Side, Lead;
        public bool AimGround;

        /// <summary>the most a knob in <see cref="Parse"/> takes (m)</summary>
        public const float MaxKnob = 30;
        /// <summary>the least dist <see cref="Parse"/> takes (m): over the head the view would look straight down</summary>
        public const float MinDist = 0.5f;

        /// <summary>
        /// <paramref name="over"/> with <c>dist=3.2,height=2.8,clear=1.6,ahead=2.5,up=0.15</c> laid on it (any subset), each
        /// clamped to 0..<see cref="MaxKnob"/> (dist from <see cref="MinDist"/>). Null or empty is <paramref name="over"/>.
        /// Throws <see cref="FormatException"/> on an unknown name or a bad number.
        /// </summary>
        public static Framing Parse(string text, Framing over)
        {
            var f = over;
            if (string.IsNullOrWhiteSpace(text)) return f;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float and would pass the clamps, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    || double.IsNaN(d) || double.IsInfinity(d))
                    throw new FormatException($"camera framing: '{part}' is not name=number");
                float v = (float)Math.Max(0, Math.Min(MaxKnob, d));
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "dist": f.Dist = Math.Max(MinDist, v); break;
                    case "height": f.Height = v; break;
                    case "clear": f.Clear = v; break;
                    case "ahead": f.LookAhead = v; break;
                    case "up": f.LookUp = v; break;
                    default:
                        throw new FormatException($"camera framing: unknown knob '{kv[0].Trim()}' (dist, height, clear, ahead, up)");
                }
            }
            return f;
        }
    }
}
