using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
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
    /// A resort's attract content (TS AttractManifest entry): its shots and its ghost takes. FEAT-454 reads the game's own
    /// copy first, `StreamingAssets/attract/&lt;slug&gt;/` (Vail's hand-made shot and 54 takes, copied from the TS
    /// game/public/attract; the game's entry wins in TS too), else the pack's `attract/` (MapPacker gen_content.py, FEAT-175).
    /// Each folder holds index.json (the entry: `shots`, `ghosts`), shots.json and the take files. A minimal reader until
    /// U-28 ports the TS loader.
    /// </summary>
    public sealed class AttractContent
    {
        public readonly List<AttractShot> shots = new List<AttractShot>();
        public readonly List<AttractTake> takes = new List<AttractTake>();
        public string dir;

        public static AttractContent Load(PackReader pack)
        {
            var a = new AttractContent();
            string slug = pack.Meta.Slug ?? Path.GetFileName(pack.Dir);
            foreach (var d in new[] { Path.Combine(Application.streamingAssetsPath, "attract", slug), Path.Combine(pack.Dir, "attract") })
            {
                string index = Path.Combine(d, "index.json");
                if (!File.Exists(index)) continue;
                a.dir = d;
                var entry = (Dictionary<string, object>)Json.Parse(File.ReadAllText(index));
                string shots = Path.Combine(d, "shots.json");
                if (File.Exists(shots))
                    foreach (Dictionary<string, object> s in (List<object>)Json.Parse(File.ReadAllText(shots)))
                        a.shots.Add(Shot(s));
                if (entry.TryGetValue("ghosts", out var g) && g is List<object> files)
                    foreach (string f in files)
                    {
                        // a missing or broken take is skipped, as TS fetchTakes does
                        try { var t = AttractTake.Read(File.ReadAllText(Path.Combine(d, f))); if (t != null) a.takes.Add(t); }
                        catch (Exception e) { Debug.LogWarning($"attract take {f}: {e.Message}"); }
                    }
                break;
            }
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

        internal static double Num(Dictionary<string, object> d, string k, double fallback) => d.TryGetValue(k, out var v) && v is double n ? n : fallback;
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
