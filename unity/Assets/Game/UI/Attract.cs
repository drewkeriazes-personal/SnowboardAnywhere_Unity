using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): a main menu backdrop shot, as TS world/AttractShots.ts AttractShot: the eye pose (pack metres,
    /// heading clockwise from north, pitch up, vertical FOV, eye metres above the snow), the title, and the slow drift.
    /// The shot's conditions (weather, sun) wait for the sky port (U-56).
    /// </summary>
    public sealed class AttractShot
    {
        public string id, place, region, elevWhere;
        public double x, y, h, pitch, fov, eye, dolly, pan, period;
        public double? elev;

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
    /// </summary>
    public sealed class AttractContent
    {
        public readonly List<AttractShot> shots = new List<AttractShot>();
        public List<AttractGhost> ghosts = new List<AttractGhost>();
        public string dir;

        public static AttractContent Load(PackReader pack)
        {
            var a = new AttractContent();
            var entry = AttractEntry.find(Path.Combine(Application.streamingAssetsPath, "attract"), pack.Meta.Slug ?? Path.GetFileName(pack.Dir), pack.Dir);
            if (entry == null) return a;
            a.dir = entry.dir;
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

    /// <summary>TS ui/Units.ts fmtHeight: heights in m or ft (imperial is the TS default)</summary>
    public static class Units
    {
        public static string Height(double m, bool metric) =>
            metric ? m.ToString("F0", CultureInfo.InvariantCulture) + " m" : (m * 3.28084).ToString("N0", CultureInfo.InvariantCulture) + " ft";
    }
}
