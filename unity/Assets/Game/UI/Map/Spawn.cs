using System;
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
            store?.setItem(Key(slug), GameJson.Write(new { x, y, h }));

        sealed class Place
        {
            public double? X { get; set; }
            public double? Y { get; set; }
            public double? H { get; set; }
        }

        /// <summary>the saved drop-in [x, y, h], or null (none saved, or not readable)</summary>
        public static double[] Load(ISaveStore store, string slug)
        {
            var p = GameJson.Read<Place>(store?.getItem(Key(slug)));
            return p?.X is double x && p.Y is double y && p.H is double h ? new[] { x, y, h } : null;
        }

        /// <summary>
        /// The next ride's custom start (TS Session.ts:92-95): -x, -y and -h (degrees) over the saved drop-in [x, y, h],
        /// each on its own, the resort start under both. Null, the resort start, unless -x, -y or a drop-in gives one
        /// (TS hasCustomStart); -h alone turns the resort start instead (<see cref="StartHeading"/>).
        /// </summary>
        public static double[] Over(double[] saved, double? x, double? y, double? hDeg, double startX, double startY,
            double startHeading)
        {
            if (x == null && y == null && saved == null) return null;
            double heading = hDeg is double h ? h * Math.PI / 180 : saved?[2] ?? startHeading;
            return new[] { x ?? saved?[0] ?? startX, y ?? saved?[1] ?? startY, heading };
        }

        /// <summary>the resort start's heading, radians, or -h (degrees) over it</summary>
        public static double StartHeading(double? hDeg, double heading) => hDeg is double h ? h * Math.PI / 180 : heading;

        /// <summary>forget the drop-in: the next ride starts at the resort start</summary>
        public static void Reset(ISaveStore store, string slug) => store?.removeItem(Key(slug));
    }
}
