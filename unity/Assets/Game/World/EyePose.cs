using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// An eye camera pose in the units of spot.json and the TS ?cam=eye link: pack metres x, y; heading h clockwise from
    /// pack (grid) north, pitch up, vertical FOV, all degrees; eye metres above the ground.
    /// </summary>
    public struct EyePose
    {
        public string id;
        public double x, y, h, pitch, fov, eye;
        /// <summary>the view's weather, else the spot's (a TS ?weather= value), or null</summary>
        public string weather;
        /// <summary>
        /// a chase view's rider speed (m/s): x, y and h are then the rider's, and the still is shot from the chase camera
        /// behind them (Cameras.ChaseStill); null for an eye view
        /// </summary>
        public double? chase;

        public override string ToString() => $"x {x} y {y} h {h} pitch {pitch} fov {fov} eye {eye}";

        /// <summary>
        /// A view of a compare spot (docs/compare/&lt;pack&gt;/&lt;spot&gt;/spot.json), as TS game/tools/shoot_spots.mjs reads
        /// it: the view's saved `eye` pose, else the view's x, y, h, pitch, fov, else the spot's game x, y and the view's
        /// Street View heading; pitch 0, fov 75 and eye 1.7 when absent. A view with `chase` (x, y, h and an optional
        /// speed, default 8 m/s) is a chase view of a rider there. The weather is the view's, else the spot's.
        /// </summary>
        public static List<EyePose> FromSpot(string spotJson)
        {
            var spec = (Dictionary<string, object>)Json.Parse(File.ReadAllText(spotJson));
            var game = spec.TryGetValue("game", out var g) ? g as Dictionary<string, object> : null;
            var poses = new List<EyePose>();
            foreach (var o in (List<object>)spec["views"])
            {
                var v = (Dictionary<string, object>)o;
                var c = v.TryGetValue("chase", out var co) ? co as Dictionary<string, object> : null;
                var e = c ?? (v.TryGetValue("eye", out var eo) ? eo as Dictionary<string, object> : null);
                poses.Add(new EyePose
                {
                    id = (string)v["id"],
                    x = Num(e, "x") ?? Num(v, "x") ?? Num(game, "x") ?? throw new InvalidDataException($"{spotJson}: view {v["id"]} has no x"),
                    y = Num(e, "y") ?? Num(v, "y") ?? Num(game, "y") ?? throw new InvalidDataException($"{spotJson}: view {v["id"]} has no y"),
                    h = Num(e, "h") ?? Num(v, "h") ?? Num(v, "heading") ?? 0,
                    pitch = Num(e, "pitch") ?? Num(v, "pitch") ?? 0,
                    fov = Num(e, "fov") ?? Num(v, "fov") ?? 75,
                    eye = Num(e, "eye") ?? 1.7,
                    chase = c == null ? (double?)null : Num(c, "speed") ?? DefaultChaseSpeed,
                    weather = (v.TryGetValue("weather", out var w) ? w : spec.TryGetValue("weather", out w) ? w : null) as string,
                });
            }
            return poses;
        }

        /// <summary>m/s: TS compare.mjs --chase's default</summary>
        const double DefaultChaseSpeed = 8;

        static double? Num(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is double n ? n : (double?)null;
    }
}
