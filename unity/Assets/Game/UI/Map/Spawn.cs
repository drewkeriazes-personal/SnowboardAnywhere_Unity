using System.Collections.Generic;
using System.Globalization;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): the map drop-in as the next ride's start (TS spawn.ts, BUG-037): `spawn:&lt;slug&gt;` holding
    /// {"x":..,"y":..,"h":..} (pack metres, heading in radians), the TS localStorage key and JSON, so a TS save export reads in.
    /// </summary>
    public static class Spawn
    {
        public static string Key(string slug) => $"spawn:{slug}";

        public static void Save(ISaveStore store, string slug, double x, double y, double h) =>
            store?.setItem(Key(slug), "{\"x\":" + N(x) + ",\"y\":" + N(y) + ",\"h\":" + N(h) + "}");

        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>the saved drop-in [x, y, h], or null (none saved, or not readable)</summary>
        public static double[] Load(ISaveStore store, string slug)
        {
            string s = store?.getItem(Key(slug));
            if (s == null) return null;
            try
            {
                var o = (Dictionary<string, object>)Json.Parse(s);
                return new[] { (double)o["x"], (double)o["y"], (double)o["h"] };
            }
            catch { return null; } // TS: JSON.parse in a try, null on a bad value
        }

        /// <summary>forget the drop-in: the next ride starts at the resort start</summary>
        public static void Reset(ISaveStore store, string slug) => store?.removeItem(Key(slug));
    }
}
