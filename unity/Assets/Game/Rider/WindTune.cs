using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the clothes flutter in the wind of the rider's speed (RiderWind.hlsl draws it): the flap's size, the wave's rate,
    /// the speeds it starts and fills at, and how much more a loose fit flaps. Bigger and slower than real cloth so it reads
    /// from the chase camera a few metres back. Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class WindTune
    {
        /// <summary>the flutter with no -wind: full from 10 m/s, the bottom of a groomed blue's cruising speed</summary>
        public static readonly WindTune Default = new WindTune(0.05, 0.5, 2, 10, 1.6);

        /// <summary>the flap on a tight fit at full speed (m)</summary>
        public readonly double Amp;
        /// <summary>the wave's speed against the shader's two sines (13 and 21.7 rad/s at 1)</summary>
        public readonly double Rate;
        /// <summary>no flap below this speed (m/s)</summary>
        public readonly double From;
        /// <summary>all of the flap from this speed (m/s)</summary>
        public readonly double Full;
        /// <summary>the flap's multiplier on a loose fit</summary>
        public readonly double Baggy;

        /// <summary>every value finite and not negative, and <paramref name="full"/> above <paramref name="from"/></summary>
        public WindTune(double amp, double rate, double from, double full, double baggy)
        {
            foreach (var v in new[] { amp, rate, from, full, baggy })
                if (!double.IsFinite(v) || v < 0) throw new FormatException($"wind: {v} is not a finite number of 0 or more");
            if (full <= from) throw new FormatException($"wind: full ({full}) must be above from ({from})");
            Amp = amp; Rate = rate; From = from; Full = full; Baggy = baggy;
        }

        /// <summary>a baggy bottom, or a puffy, hoodie or tall-tee top; a shell or slim bottom under a shell top is tight</summary>
        public static bool Loose(FitShape fit) => fit.Thigh > 1 || fit.Torso > 1;

        /// <summary>the flap (m) at <paramref name="speed"/> m/s on <paramref name="fit"/>: a smoothstep from From to Full</summary>
        public double Flap(double speed, FitShape fit)
        {
            if (!(speed > From)) return 0; // NaN too
            double t = Math.Min(1, (speed - From) / (Full - From));
            return Amp * t * t * (3 - 2 * t) * (Loose(fit) ? Baggy : 1);
        }

        /// <summary>
        /// Reads `amp=0.05,rate=0.5,from=2,full=10,baggy=1.6` (any subset; the rest stay <see cref="Default"/>'s). Null or
        /// empty is <see cref="Default"/>. Throws <see cref="FormatException"/> on an unknown name, a bad, negative or
        /// infinite number, or full not above from.
        /// </summary>
        public static WindTune Parse(string text)
        {
            var d = Default;
            if (string.IsNullOrWhiteSpace(text)) return d;
            double amp = d.Amp, rate = d.Rate, from = d.From, full = d.Full, baggy = d.Baggy;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    throw new FormatException($"wind: '{part}' is not name=number");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "amp": amp = v; break;
                    case "rate": rate = v; break;
                    case "from": from = v; break;
                    case "full": full = v; break;
                    case "baggy": baggy = v; break;
                    default: throw new FormatException($"wind: unknown knob '{kv[0].Trim()}' (amp, rate, from, full, baggy)");
                }
            }
            return new WindTune(amp, rate, from, full, baggy);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "amp={0},rate={1},from={2},full={3},baggy={4}", Amp, Rate, From, Full, Baggy);
    }
}
