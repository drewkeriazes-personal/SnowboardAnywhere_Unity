using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
        Dictionary<string, object> unityStills;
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
            a.unityStills = entry.unity;
            a.ghosts = entry.load();
            string shots = Path.Combine(entry.dir, "shots.json");
            if (entry.shots && File.Exists(shots))
                foreach (Dictionary<string, object> s in (List<object>)Json.Parse(File.ReadAllText(shots)))
                    a.shots.Add(Shot(s));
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
            string theirs = Still(packs?.unity, packs?.dir, shot, packBuild, out var packTaken);
            return theirs != null && (mine == null || packTaken > taken) && File.Exists(theirs) ? theirs : mine;
        }

        static string Still(Dictionary<string, object> layer, string dir, AttractShot shot, string packBuild, out DateTime taken)
        {
            taken = DateTime.MinValue;
            if (layer == null
                || !(layer.TryGetValue("stills", out var st) && st is List<object> stills && stills.Contains(shot.id)))
                return null;
            if (!(layer.TryGetValue("looks", out var lk) && lk is Dictionary<string, object> looks
                && looks.TryGetValue(shot.id, out var lo) && lo is Dictionary<string, object> look))
                return null;
            bool shows = look.TryGetValue("shot", out var so) && so is Dictionary<string, object> made
                ? SameShot(made, shot)
                : look.TryGetValue("pack", out var pb) && pb is string built && built == (packBuild ?? "");
            if (look.TryGetValue("taken", out var at) && at is string utc)
                DateTime.TryParseExact(utc, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out taken);
            return shows ? Path.Combine(dir, "unity", shot.id + ".jpg") : null;
        }

        /// <summary>the still's pose and conditions are the shot's: positions to the cm, angles to a hundredth (TS sameShot)</summary>
        static bool SameShot(Dictionary<string, object> made, AttractShot shot)
        {
            bool Near(string k, double v) => made.TryGetValue(k, out var m) && m is double d && Math.Abs(d - v) < 0.01;
            if (!(Near("x", shot.x) && Near("y", shot.y) && Near("h", shot.h) && Near("pitch", shot.pitch) && Near("fov", shot.fov)
                && Near("eye", shot.eye)))
                return false;
            var conditions = made.TryGetValue("conditions", out var co) ? co as Dictionary<string, object> : null;
            var c = ShotConditions.Parse(conditions, out bool complete);
            return complete && c.SameAs(shot.conditions);
        }

        static AttractShot Shot(Dictionary<string, object> s)
        {
            var e = s.TryGetValue("elev", out var eo) ? eo as Dictionary<string, object> : null;
            return new AttractShot
            {
                id = (string)s["id"], place = Str(s, "place"), region = Str(s, "region"),
                x = Num(s, "x", 0), y = Num(s, "y", 0), h = Num(s, "h", 0), pitch = Num(s, "pitch", 0), fov = Num(s, "fov", 75), eye = Num(s, "eye", 1.7),
                dolly = Num(s, "dolly", 0), pan = Num(s, "pan", 0), period = Num(s, "period", 26),
                elev = e != null && e.TryGetValue("m", out var m) && m is double md ? md : (double?)null,
                elevWhere = e != null ? Str(e, "where") : "",
                conditions = ShotConditions.Parse(s.TryGetValue("conditions", out var c) ? c as Dictionary<string, object> : null, out _),
            };
        }

        static double Num(Dictionary<string, object> d, string k, double fallback) => d.TryGetValue(k, out var v) && v is double n ? n : fallback;
        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is string s ? s : "";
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
