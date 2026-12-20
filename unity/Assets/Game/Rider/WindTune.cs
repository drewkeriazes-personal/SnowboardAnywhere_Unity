using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the clothes flutter in the wind of the rider's speed (RiderWind.hlsl draws it): the flap's size, the wave's rate,
    /// the speeds it starts and fills at, how much more a loose fit flaps, the share the whole jacket takes, and how far
    /// each part's cloth may billow off the body (its reach). Bigger and slower than real cloth so it reads from the chase
    /// camera a few metres back. Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class WindTune
    {
        /// <summary>the flutter with no -wind: full from 10 m/s, the bottom of a groomed blue's cruising speed</summary>
        public static readonly WindTune Default = new WindTune(0.05, 0.5, 2, 10, 1.6, 0.3, 0.03, 0.04, 0.04);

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
        /// <summary>
        /// the share of the flap the whole jacket (torso and sleeves) takes below the collar, so the top moves and not only
        /// its hem, cuffs and hood (0..1; the rig bakes it into the sway mask, so it reads at the rig's build)
        /// </summary>
        public readonly double Top;
        /// <summary>
        /// the most a sleeve's cloth billows off the arm (m): about its ease over the arm, so a sleeve ripples along the arm
        /// and never flares into a bell toward the cuff (RiderWindBodyTests measures it on V3)
        /// </summary>
        public readonly double Sleeve;
        /// <summary>the most the jacket's body, hem and hood billow off the torso (m)</summary>
        public readonly double Torso;
        /// <summary>the most the pants' legs billow off the legs (m)</summary>
        public readonly double Legs;

        /// <summary>the jacket's share rises from none at the neck to all of <see cref="Top"/> this far below it (m)</summary>
        public const double CollarRamp = 0.12;

        /// <summary>
        /// every value finite and not negative, <paramref name="full"/> above <paramref name="from"/> and
        /// <paramref name="top"/> at most 1
        /// </summary>
        public WindTune(double amp, double rate, double from, double full, double baggy, double top, double sleeve, double torso,
            double legs)
        {
            foreach (var v in new[] { amp, rate, from, full, baggy, top, sleeve, torso, legs })
                if (!double.IsFinite(v) || v < 0) throw new FormatException($"wind: {v} is not a finite number of 0 or more");
            if (full <= from) throw new FormatException($"wind: full ({full}) must be above from ({from})");
            if (top > 1) throw new FormatException($"wind: top ({top}) is a share of the flap, at most 1");
            Amp = amp; Rate = rate; From = from; Full = full; Baggy = baggy; Top = top; Sleeve = sleeve; Torso = torso; Legs = legs;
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
        /// a jacket point's sway mask from the whole top, <paramref name="belowNeck"/> m under the neck bone: a smoothstep
        /// from none at the neck to <see cref="Top"/> at <see cref="CollarRamp"/>, so the collar stays on the neck
        /// </summary>
        public double TopSway(double belowNeck)
        {
            if (!(belowNeck > 0)) return 0; // NaN too
            double t = Math.Min(1, belowNeck / CollarRamp);
            return Top * t * t * (3 - 2 * t);
        }

        /// <summary>
        /// Reads `amp=0.05,rate=0.5,from=2,full=10,baggy=1.6,top=0.3,sleeve=0.03,torso=0.04,legs=0.04` (any subset; the rest
        /// stay <see cref="Default"/>'s). Null or
        /// empty is <see cref="Default"/>. Throws <see cref="FormatException"/> on an unknown name, a bad, negative or
        /// infinite number, or full not above from.
        /// </summary>
        public static WindTune Parse(string text)
        {
            var d = Default;
            if (string.IsNullOrWhiteSpace(text)) return d;
            double amp = d.Amp, rate = d.Rate, from = d.From, full = d.Full, baggy = d.Baggy, top = d.Top;
            double sleeve = d.Sleeve, torso = d.Torso, legs = d.Legs;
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
                    case "top": top = v; break;
                    case "sleeve": sleeve = v; break;
                    case "torso": torso = v; break;
                    case "legs": legs = v; break;
                    default: throw new FormatException(
                        $"wind: unknown knob '{kv[0].Trim()}' (amp, rate, from, full, baggy, top, sleeve, torso, legs)");
                }
            }
            return new WindTune(amp, rate, from, full, baggy, top, sleeve, torso, legs);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "amp={0},rate={1},from={2},full={3},baggy={4},top={5},sleeve={6},torso={7},legs={8}", Amp, Rate, From, Full, Baggy, Top,
            Sleeve, Torso, Legs);
    }
}
