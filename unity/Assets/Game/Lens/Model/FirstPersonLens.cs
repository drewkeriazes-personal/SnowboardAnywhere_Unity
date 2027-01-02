using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// First person's own lens, after the camera in a pair of sport smart glasses: how wide it sees and how much its picture
    /// curves (<see cref="LensCurve"/>).
    /// </summary>
    public struct FirstPersonLens
    {
        /// <summary>the setting's range: from a narrow everyday pair to a little past the sport pair</summary>
        public const double LeastFov = 90, MostFov = 130;
        /// <summary>the camera's vertical degrees with the boost and the replay's zoom on: no further in or out</summary>
        const double LeastVertical = 15, MostVertical = 120;

        /// <summary>degrees corner to corner at 16:9</summary>
        public double Fov;
        /// <summary>0 flat to 1, the most</summary>
        public double Curve;

        /// <summary>the Oakley Meta Vanguard's 122 degrees, taken as diagonal; the curve is a taste call</summary>
        public static readonly FirstPersonLens Default = new FirstPersonLens { Fov = 122, Curve = 0.4 };

        /// <summary>the camera's vertical field of view</summary>
        /// <param name="wider">vertical degrees on it: Outrun's boost, the replay's zoom</param>
        public double Vertical(double wider) =>
            Math.Max(LeastVertical, Math.Min(MostVertical, LensCurve.Vertical(Fov) + wider));

        /// <summary>
        /// <paramref name="over"/> with <c>fov=122,curve=0.4</c> laid on it (either or both), clamped to the setting's range
        /// and to 0..1. Null or empty is <paramref name="over"/>. Throws <see cref="FormatException"/> on an unknown name or a
        /// bad number.
        /// </summary>
        public static FirstPersonLens Parse(string text, FirstPersonLens over)
        {
            var lens = over;
            if (string.IsNullOrWhiteSpace(text)) return lens;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    || double.IsNaN(d) || double.IsInfinity(d))
                    throw new FormatException($"first person lens: '{part}' is not name=number");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "fov": lens.Fov = Math.Max(LeastFov, Math.Min(MostFov, d)); break;
                    case "curve": lens.Curve = Math.Max(0, Math.Min(1, d)); break;
                    default: throw new FormatException($"first person lens: unknown knob '{kv[0].Trim()}' (fov, curve)");
                }
            }
            return lens;
        }
    }
}
