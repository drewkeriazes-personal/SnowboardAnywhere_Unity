using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Knobs on the mogul field's shape (<see cref="Moguls"/>): taller, less even, leaning and shelved bumps against the
    /// field ported from TS. <see cref="Default"/> is the shape the game rides (Drew's pick, bigger and harder than TS's);
    /// <see cref="Ported"/> is TS's field exactly, bit for bit. The shader reads the same values (Moguls.hlsl).
    /// </summary>
    public sealed class MogulShape
    {
        /// <summary>under 1, so the lane's warp keeps going one way and each bump keeps one crest</summary>
        public const double MaxSkew = 0.8;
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

        /// <summary>TS's field: every knob at its ported value</summary>
        public static readonly MogulShape Ported = new MogulShape(1, PortedVariety, 0, 0, 0, 0, 0);
        /// <summary>
        /// The shape the game rides with no -mogulShape: big bumps with hard shelves on the steep, the preset Drew rode and
        /// picked over the ported field. Moguls.hlsl's MOGUL_DEFAULT holds the same numbers.
        /// </summary>
        public static readonly MogulShape Default = new MogulShape(1, 0.4, 0.3, 0, 0.15, 0.7, 0.7);

        /// <summary>multiplies every bump's height</summary>
        public readonly double Height;
        /// <summary>each bump's height varies by up to this share either way</summary>
        public readonly double Variety;
        /// <summary>each bump leans across its lane by up to this (0.6 moves the crest from the middle to 0.38 or 0.62 of the
        /// lane): one side steep, one gentle</summary>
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
        /// <summary>how much closer the bumps sit on the steep (0 none, 1 the most: Moguls.tightPitch, TIGHT_MAX)</summary>
        public readonly double Tight;

        public MogulShape(double height, double variety, double skew, double drop, double wander, double shelf, double tight)
        {
            Height = Math.Max(0, height);
            Variety = Math.Max(0, Math.Min(MaxVariety, variety));
            Skew = Math.Max(0, Math.Min(MaxSkew, skew));
            Drop = Math.Max(0, Math.Min(MaxDrop, drop));
            Wander = Math.Max(0, Math.Min(MaxWander, wander));
            Shelf = Math.Max(0, Math.Min(MaxShelf, shelf));
            Tight = Math.Max(0, Math.Min(1, tight));
        }

        /// <summary>
        /// Reads `height=1.4,variety=0.6,skew=0.3,drop=0.7,wander=0.25,shelf=0.8,tight=0.7` (any subset; the rest stay
        /// <see cref="Default"/>'s). The word `ported` sets every knob to <see cref="Ported"/>'s where it stands, so
        /// `ported` alone is TS's field and `ported,height=1.4` is TS's field taller; left to right, a later knob wins.
        /// Null or empty is <see cref="Default"/>. Throws <see cref="FormatException"/> on an unknown name or a bad number.
        /// </summary>
        public static MogulShape Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Default;
            var d = Default;
            double height = d.Height, variety = d.Variety, skew = d.Skew, drop = d.Drop, wander = d.Wander, shelf = d.Shelf, tight = d.Tight;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Trim().Equals("ported", StringComparison.OrdinalIgnoreCase))
                {
                    height = 1; variety = PortedVariety; skew = drop = wander = shelf = tight = 0;
                    continue;
                }
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float and pass the clamps, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || !double.IsFinite(v))
                    throw new FormatException($"mogul shape: '{part}' is not name=number");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "height": height = v; break;
                    case "variety": variety = v; break;
                    case "skew": skew = v; break;
                    case "drop": drop = v; break;
                    case "wander": wander = v; break;
                    case "shelf": shelf = v; break;
                    case "tight": tight = v; break;
                    default:
                        throw new FormatException(
                            $"mogul shape: unknown knob '{kv[0].Trim()}' (ported, height, variety, skew, drop, wander, shelf, tight)");
                }
            }
            return new MogulShape(height, variety, skew, drop, wander, shelf, tight);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "height={0},variety={1},skew={2},drop={3},wander={4},shelf={5},tight={6}", Height, Variety, Skew, Drop, Wander, Shelf, Tight);
    }
}
