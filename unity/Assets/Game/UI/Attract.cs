using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): a main menu backdrop shot, as TS world/AttractShots.ts AttractShot: the eye pose (pack metres,
    /// heading clockwise from north, pitch up, vertical FOV, eye metres above the snow), the title, the slow drift, and
    /// the conditions the menu draws it in.
    /// </summary>
    public sealed class AttractShot
    {
        public string id, place, region, elevWhere;
        public double x, y, h, pitch, fov, eye, dolly, pan, period;
        public double? elev;
        public ShotConditions conditions = ShotConditions.Default;

        /// <summary>the pose at time t: a slow dolly along the view and a pan, eased in and out (TS shotPose)</summary>
        public EyePose Pose(double t)
        {
            double k = 0.5 - 0.5 * Math.Cos(t / period * Math.PI * 2), hr = h * Math.PI / 180;
            return new EyePose { id = id, x = x + Math.Sin(hr) * dolly * k, y = y + Math.Cos(hr) * dolly * k, h = h + pan * (k - 0.5), pitch = pitch, fov = fov, eye = eye };
        }
    }

    /// <summary>
    /// A resort's attract content: its shots and its ghost takes. The entry and the takes come from U-28's loader
    /// (`AttractEntry.find`): the game's own `StreamingAssets/attract/` (the TS game/public/attract copied in its layout,
    /// index.json keyed by slug, Vail's and Breckenridge's hand-made shots and takes) wins, else the pack's `attract/`
    /// (MapPacker gen_content.py, FEAT-175). The shots are read here (TS loadAttractShots), from the entry's shots.json.
    /// The menu's still is the newer of the game's and the pack's.
    /// </summary>
    public sealed partial class AttractContent
    {
        public readonly List<AttractShot> shots = new List<AttractShot>();
        public List<AttractGhost> ghosts = new List<AttractGhost>();
        public string dir;
        /// <summary>the entry's Unity still layer (`engines.unity`), or null</summary>
        UnityStills unityStills;
        /// <summary>the pack's own entry when the game's is the one above, or null: only its still is used</summary>
        AttractEntry packs;

        /// <param name="gameAttractDir">the game's own attract folder (StreamingAssets/attract in Unity)</param>
        public static AttractContent Load(PackReader pack, string gameAttractDir)
        {
            var entry = AttractEntry.find(gameAttractDir, pack.Meta.Slug ?? Path.GetFileName(pack.Dir), pack.Dir);
            var own = AttractEntry.ofPack(pack.Dir);
            var a = From(entry);
            if (own != null && own.dir != a.dir) a.packs = own;
            return a;
        }

        /// <summary>the content of `entry` (null: none, the start shot and no takes)</summary>
        public static AttractContent From(AttractEntry entry)
        {
            var a = new AttractContent();
            if (entry == null) return a;
            a.dir = entry.dir;
            a.unityStills = GameJson.To<UnityStills>(entry.unity);
            a.ghosts = entry.load();
            if (entry.shots && GameJson.ReadFile<List<SavedShot>>(Path.Combine(entry.dir, "shots.json")) is List<SavedShot> shots)
                a.shots.AddRange(shots.Where(s => s?.Id != null).Select(s => s.ToShot()));
            return a;
        }

        /// <summary>the menu's shot: the first one, else the start looking downhill from 15 m up (TS attractShot)</summary>
        public AttractShot Shot(string name, double x, double y, double headingRad) => shots.Count > 0 ? shots[0] : new AttractShot
        {
            id = "start", x = x, y = y, h = headingRad * 180 / Math.PI, pitch = -10, fov = 55, eye = 15,
            place = name, region = "", dolly = 4, pan = 1.5, period = 26,
        };

        /// <summary>
        /// The Unity still for `shot` (`attract/unity/&lt;id&gt;.jpg`), or null when the entry has none for it or it shows
        /// something else (TS shippedStill, on MapPacker's Unity layer): a look that records its `shot` is shown on any
        /// pack build while that pose and those conditions are the shot's; one without needs `packBuild`. When the game and
        /// the pack both have one, the later `taken` is shown; a still with no time is the older, and the game's wins a tie.
        /// </summary>
        public string StillFor(AttractShot shot, string packBuild)
        {
            string mine = Still(unityStills, dir, shot, packBuild, out var taken);
            string theirs = Still(GameJson.To<UnityStills>(packs?.unity), packs?.dir, shot, packBuild, out var packTaken);
            return theirs != null && (mine == null || packTaken > taken) && File.Exists(theirs) ? theirs : mine;
        }

        static string Still(UnityStills layer, string dir, AttractShot shot, string packBuild, out DateTime taken)
        {
            taken = DateTime.MinValue;
            if (layer == null || !layer.Stills.Contains(shot.id) || !(layer.Looks[shot.id] is JObject saved)) return null;
            var look = GameJson.To<StillLook>(saved);
            bool shows = look.Shot != null ? SameShot(look.Shot, shot) : look.Pack != null && look.Pack == (packBuild ?? "");
            if (look.Taken != null)
                DateTime.TryParseExact(look.Taken, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out taken);
            return shows ? Path.Combine(dir, "unity", shot.id + ".jpg") : null;
        }

        /// <summary>the still's pose and conditions are the shot's: positions to the cm, angles to a hundredth (TS sameShot)</summary>
        static bool SameShot(SavedShot made, AttractShot shot)
        {
            static bool Near(double? v, double want) => v is double d && Math.Abs(d - want) < 0.01;
            if (!(Near(made.X, shot.x) && Near(made.Y, shot.y) && Near(made.H, shot.h) && Near(made.Pitch, shot.pitch)
                && Near(made.Fov, shot.fov) && Near(made.Eye, shot.eye)))
                return false;
            var c = ShotConditions.Of(made.Conditions, out bool complete);
            return complete && c.SameAs(shot.conditions);
        }

        // ---------------------------------------------------------------- the files' shapes (MapPacker docs/pack-format.md)

        /// <summary>an entry's `engines.unity`: the shots that have a still, and by shot id what each one shows</summary>
        sealed class UnityStills
        {
            public HashSet<string> Stills { get; set; } = new HashSet<string>();
            public JObject Looks { get; set; } = new JObject();
        }

        sealed class StillLook
        {
            public SavedShot Shot { get; set; }
            /// <summary>the pack build it was made on, for one with no shot</summary>
            public string Pack { get; set; }
            public string Taken { get; set; }
        }

        /// <summary>a shot in shots.json, or the one a still was made of; null for a field it leaves out</summary>
        sealed class SavedShot
        {
            public string Id { get; set; }
            public string Place { get; set; }
            public string Region { get; set; }
            public double? X { get; set; }
            public double? Y { get; set; }
            public double? H { get; set; }
            public double? Pitch { get; set; }
            public double? Fov { get; set; }
            public double? Eye { get; set; }
            public double? Dolly { get; set; }
            public double? Pan { get; set; }
            public double? Period { get; set; }
            public Elevation Elev { get; set; }
            public SavedConditions Conditions { get; set; }

            public AttractShot ToShot() => new AttractShot
            {
                id = Id, place = Place ?? "", region = Region ?? "", x = X ?? 0, y = Y ?? 0, h = H ?? 0, pitch = Pitch ?? 0,
                fov = Fov ?? 75, eye = Eye ?? 1.7, dolly = Dolly ?? 0, pan = Pan ?? 0, period = Period ?? 26,
                elev = Elev?.M, elevWhere = Elev?.Where ?? "", conditions = ShotConditions.Of(Conditions, out _),
            };
        }

        sealed class Elevation
        {
            public double? M { get; set; }
            public string Where { get; set; }
        }
    }

    /// <summary>Resort numbers counted from the pack, never typed (TS resortNumbers): named runs, lifts, the lift-served top and vertical.</summary>
    public struct ResortNumbers
    {
        public int runs, lifts;
        public double? top, vertical;

        public static ResortNumbers Count(Features f)
        {
            var zs = f.Lifts.Where(l => l.Stations != null).SelectMany(l => l.Stations).Where(s => s.Length > 2 && !double.IsNaN(s[2]) && !double.IsInfinity(s[2])).Select(s => s[2]).ToList();
            var n = new ResortNumbers
            {
                runs = f.Runs.Where(r => !string.IsNullOrEmpty(r.Name) && !r.Area).Select(r => r.Name).Distinct().Count(),
                lifts = f.Lifts.Count,
            };
            if (zs.Count > 0) { n.top = zs.Max(); n.vertical = zs.Max() - zs.Min(); }
            return n;
        }
    }
}
