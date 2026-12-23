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
    /// <see cref="Sight"/> (0 for off) swings it up over the rider on a slope, as <see cref="SeeOver"/> says.
    /// </summary>
    public struct Framing
    {
        public float Dist, Height, Clear, LookAhead, LookUp, TuckDrop, Side, Lead, Sight;
        public bool AimGround;

        /// <summary>the most a knob in <see cref="Parse"/> takes (m)</summary>
        public const float MaxKnob = 30;
        /// <summary>the least dist <see cref="Parse"/> takes (m): over the head the view would look straight down</summary>
        public const float MinDist = 0.5f;

        /// <summary>
        /// <paramref name="over"/> with <c>dist=3.2,height=2.8,side=0.8,clear=1.6,ahead=2.5,up=0.15,sight=2.4</c>
        /// laid on it (any subset), each clamped to 0..<see cref="MaxKnob"/> (dist from <see cref="MinDist"/>). Null or empty is <paramref name="over"/>.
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
                    case "side": f.Side = v; break;
                    case "clear": f.Clear = v; break;
                    case "ahead": f.LookAhead = v; break;
                    case "up": f.LookUp = v; break;
                    case "sight": f.Sight = v; break;
                    default:
                        throw new FormatException($"camera framing: unknown knob '{kv[0].Trim()}' (dist, height, side, clear, ahead, up, sight)");
                }
            }
            return f;
        }

        /// <summary>
        /// The camera's offset from the board, back and up (m), on snow falling <paramref name="fall"/> m per m ahead: the
        /// framing's own (<paramref name="dist"/>, <paramref name="height"/>) until that would leave the lens less than
        /// <paramref name="sight"/> over the slope through the board (measured square to it), then swung up round the board at
        /// the same distance until it is that high. Then the fall line ahead, which from any point runs off at the slope's
        /// angle, passes that much over the slope where the rider stands, so it stays in view over their head however steep;
        /// a lens held to a fixed height over the snow behind sinks to head height on the steep, and the rider hides the run.
        /// </summary>
        public static (float back, float up) SeeOver(float dist, float height, float fall, float sight)
        {
            double s = Math.Max(0, (double)fall), q = 1 + s * s, over = sight * Math.Sqrt(q);
            if (sight <= 0 || s * dist + over <= height) return (dist, height);
            // back^2 + (s back + over)^2 = dist^2 + height^2: on the circle the framing's own offset is on
            double r2 = (double)dist * dist + (double)height * height;
            double back = Math.Max(MinDist, (-s * over + Math.Sqrt(Math.Max(0, q * r2 - over * over))) / q);
            return ((float)back, (float)(s * back + over));
        }
    }
}
