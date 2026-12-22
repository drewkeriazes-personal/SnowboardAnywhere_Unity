using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Reads a tune's knobs from an option's text: name=number, any subset, a later one wins.</summary>
    public static class Knobs
    {
        /// <summary>
        /// Puts each named number in `text` over its entry in `values`. Throws <see cref="FormatException"/>, starting with
        /// `what`, on an unknown name or a bad or negative number.
        /// </summary>
        public static void Read(string what, string text, string[] names, double[] values)
        {
            foreach (var raw in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = raw.Trim();
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || !double.IsFinite(v) || v < 0)
                    throw new FormatException($"{what}: '{part}' is not name=number (0 or more)");
                int i = Array.IndexOf(names, kv[0].Trim().ToLowerInvariant());
                if (i < 0) throw new FormatException($"{what}: unknown knob '{kv[0].Trim()}' ({string.Join(", ", names)})");
                values[i] = v;
            }
        }
    }
}
