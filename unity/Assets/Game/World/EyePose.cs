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
            var spot = GameJson.Read<Spot>(File.ReadAllText(spotJson));
            if (spot?.Views == null) throw new InvalidDataException($"{spotJson}: no views");
            var poses = new List<EyePose>();
            foreach (var v in spot.Views)
            {
                string id = v?.Id ?? throw new InvalidDataException($"{spotJson}: a view has no id");
                var at = v.Chase ?? v.Eye;
                poses.Add(new EyePose
                {
                    id = id,
                    x = at?.X ?? v.X ?? spot.Game?.X ?? throw new InvalidDataException($"{spotJson}: view {id} has no x"),
                    y = at?.Y ?? v.Y ?? spot.Game?.Y ?? throw new InvalidDataException($"{spotJson}: view {id} has no y"),
                    h = at?.H ?? v.H ?? v.Heading ?? 0,
                    pitch = at?.Pitch ?? v.Pitch ?? 0,
                    fov = at?.Fov ?? v.Fov ?? 75,
                    eye = at?.Eye ?? StandingEye,
                    chase = v.Chase == null ? (double?)null : v.Chase.Speed ?? DefaultChaseSpeed,
                    weather = v.Weather ?? spot.Weather,
                });
            }
            return poses;
        }

        /// <summary>
        /// A view list, a JSON array of poses (an `id` names one as a `label` does) in either TS tool's form: aerial.mjs's
        /// `label x y h pitch fov eye` (fov 50, eye 1.7 when absent) or views.mjs's free camera spots
        /// `label x y above yaw pitch` (an entry with `yaw`), drawn at fov 70 and at least 1.5 m over the snow (above 3 when absent), where TS's free camera holds itself.
        /// </summary>
        public static List<EyePose> FromList(string listJson)
        {
            var list = GameJson.Read<List<ListPose>>(File.ReadAllText(listJson))
                ?? throw new InvalidDataException($"{listJson}: not a list of poses");
            var poses = new List<EyePose>();
            foreach (var v in list)
            {
                if (v == null) throw new InvalidDataException($"{listJson}: a pose is not an object");
                string id = v.Label ?? v.Id ?? $"pose{poses.Count + 1}";
                poses.Add(new EyePose
                {
                    id = id,
                    x = v.X ?? throw new InvalidDataException($"{listJson}: {id} has no x"),
                    y = v.Y ?? throw new InvalidDataException($"{listJson}: {id} has no y"),
                    h = v.Yaw ?? v.H ?? 0,
                    pitch = v.Pitch ?? 0,
                    fov = v.Yaw != null ? FreeFov : v.Fov ?? AerialFov,
                    eye = v.Yaw != null ? System.Math.Max(FreeFloor, v.Above ?? 3) : v.Eye ?? StandingEye,
                });
            }
            return poses;
        }

        /// <summary>TS views.mjs's free camera: its fov and its floor over the snow (m), ChaseCamera.updateFree</summary>
        const double FreeFov = 70, FreeFloor = 1.5;
        /// <summary>TS aerial.mjs's eye camera fov when a pose gives none</summary>
        const double AerialFov = 50;

        /// <summary>m/s: TS compare.mjs --chase's default</summary>
        const double DefaultChaseSpeed = 8;

        /// <summary>m over the ground, for a pose that gives none</summary>
        const double StandingEye = 1.7;

        class SavedPose
        {
            public double? X { get; set; }
            public double? Y { get; set; }
            public double? H { get; set; }
            public double? Pitch { get; set; }
            public double? Fov { get; set; }
        }

        /// <summary>a spot view's `eye` or `chase`</summary>
        sealed class EyePlace : SavedPose
        {
            public double? Eye { get; set; }
            public double? Speed { get; set; }
        }

        sealed class SpotView : SavedPose
        {
            public string Id { get; set; }
            public string Weather { get; set; }
            /// <summary>the Street View picture's</summary>
            public double? Heading { get; set; }
            public EyePlace Eye { get; set; }
            public EyePlace Chase { get; set; }
        }

        sealed class Spot
        {
            public SavedPose Game { get; set; }
            public string Weather { get; set; }
            public List<SpotView> Views { get; set; }
        }

        sealed class ListPose : SavedPose
        {
            public string Id { get; set; }
            public string Label { get; set; }
            public double? Eye { get; set; }
            public double? Above { get; set; }
            public double? Yaw { get; set; }
        }
    }
}
