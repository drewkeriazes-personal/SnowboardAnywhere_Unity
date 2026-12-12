using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Knobs on the mogul field's shape (<see cref="Moguls"/>), for ride-testing bumps that are taller, less even and
    /// steeper on their downhill faces than the ported field. <see cref="Ported"/> is the ported field exactly; each knob
    /// at its default leaves the field bit for bit as it was. The shader reads the same values (Moguls.hlsl).
    /// </summary>
    public sealed class MogulShape
    {
        /// <summary>the most <see cref="Skew"/> keeps the profile's 1.5 exponent times the lane's warp exponent at 1 or more, so a
        /// lane's edge has a finite slope</summary>
        public const double MaxSkew = 0.4;
        /// <summary>below 1 the warped gap keeps advancing down the fall line, so every bump keeps one crest</summary>
        public const double MaxDrop = 0.85;
        /// <summary>
        /// the most the spacing shift (with a tree line's own) reaches: the shift's slope down the fall line stays under 1,
        /// so the warped field never folds back on itself
        /// </summary>
        public const double MaxWander = 0.3;
        /// <summary>past 1 a shelf would tilt back into the hill</summary>
        public const double MaxShelf = 1;
        /// <summary>under 1, so a bump's height factor 1 - Variety stays above 0</summary>
        public const double MaxVariety = 0.95;
        /// <summary>the ported field's per-bump height spread</summary>
        public const double PortedVariety = 0.3;

        public static readonly MogulShape Ported = new MogulShape(1, PortedVariety, 0, 0, 0, 0);

        /// <summary>multiplies every bump's height</summary>
        public readonly double Height;
        /// <summary>each bump's height varies by up to this share either way</summary>
        public readonly double Variety;
        /// <summary>each bump leans across its lane by up to this (log of the lane's warp exponent): one side steep, one gentle</summary>
        public readonly double Skew;
        /// <summary>how much steeper a bump's downhill face is than its uphill one (0 symmetric, below 1)</summary>
        public readonly double Drop;
        /// <summary>how far each bump sits off the even spacing down the fall line, as a share of the spacing (0 even)</summary>
        public readonly double Wander;
        /// <summary>
        /// how far each bump's top is pulled toward level, as a share of the pitch (0 none, 1 level at its flattest), with a
        /// short steep drop off its downhill side: a staircase. Its height follows the pitch and the bump spacing.
        /// </summary>
        public readonly double Shelf;

        public MogulShape(double height, double variety, double skew, double drop, double wander, double shelf)
        {
            Height = Math.Max(0, height);
            Variety = Math.Max(0, Math.Min(MaxVariety, variety));
            Skew = Math.Max(0, Math.Min(MaxSkew, skew));
            Drop = Math.Max(0, Math.Min(MaxDrop, drop));
            Wander = Math.Max(0, Math.Min(MaxWander, wander));
            Shelf = Math.Max(0, Math.Min(MaxShelf, shelf));
        }

        /// <summary>
        /// Reads `height=1.4,variety=0.6,skew=0.3,drop=0.7,wander=0.25,shelf=0.8` (any subset, any order; the rest stay ported). Null
        /// or empty is <see cref="Ported"/>. Throws <see cref="FormatException"/> on an unknown name or a bad number.
        /// </summary>
        public static MogulShape Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Ported;
            double height = 1, variety = PortedVariety, skew = 0, drop = 0, wander = 0, shelf = 0;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    throw new FormatException($"mogul shape: '{part}' is not name=number");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "height": height = v; break;
                    case "variety": variety = v; break;
                    case "skew": skew = v; break;
                    case "drop": drop = v; break;
                    case "wander": wander = v; break;
                    case "shelf": shelf = v; break;
                    default:
                        throw new FormatException($"mogul shape: unknown knob '{kv[0].Trim()}' (height, variety, skew, drop, wander, shelf)");
                }
            }
            return new MogulShape(height, variety, skew, drop, wander, shelf);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "height={0},variety={1},skew={2},drop={3},wander={4},shelf={5}", Height, Variety, Skew, Drop, Wander, Shelf);
    }
}
