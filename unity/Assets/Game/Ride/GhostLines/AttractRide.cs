using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using T = SnowboardAnywhere.Game.Ride.GhostLineTuning;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>One variant of the start run: its riders, its side, the shift of its line and its turns' phase.</summary>
    public sealed class GhostVariant
    {
        public int Index;
        public string[] Outfits;
        public bool[] Goofy;
        public int Side;
        public double Shift, Phase;
    }

    /// <summary>A variant as ridden: the lead and its group, or why it was skipped.</summary>
    public sealed class VariantRide
    {
        public GhostVariant Variant;
        public LeadRide Lead;
        public List<GroupRider> Group;
        public string Skipped;
    }

    /// <summary>
    /// The menu's generated riders for a pack: the start run ridden by the ghost bot from the menu shot's point of view,
    /// written as takes into the pack's attract/ and listed in its index.json. Port of the ride half of TS
    /// game/tools/auto_attract.mjs; the Editor entry is AttractRideTool.
    /// </summary>
    public static class AttractRide
    {
        public const string Line = "start-run";
        /// <summary>fine tiles are read this far round the line, for the view tests (m)</summary>
        const double Around = 600;

        /// <summary>why the pack can't take generated riders (no generated menu, a hand-made index.json), null when it can</summary>
        public static string Refusal(string packDir)
        {
            string att = Path.Combine(packDir, "attract");
            var meta = JObject.Parse(File.ReadAllText(Path.Combine(packDir, "meta.json")));
            if (!Truthy(meta["attract"]) || !File.Exists(Path.Combine(att, "index.json"))
                || !File.Exists(Path.Combine(att, "shots.json")))
                return "the pack has no generated menu (meta.attract, attract/shots.json): run MapPacker's pipeline/gen_content.py first";
            if (!Truthy(JObject.Parse(File.ReadAllText(Path.Combine(att, "index.json")))["generated"]))
                return "attract/index.json is hand-made (no generated): left alone";
            if (!(JToken.Parse(File.ReadAllText(Path.Combine(att, "shots.json"))) is JArray shots) || shots.Count == 0)
                return "no shots in attract/shots.json";
            return null;
        }

        /// <summary>
        /// Ride the pack's start run (meta.start.run) from the start, <paramref name="variants"/> variants of
        /// <paramref name="riders"/> riders, seen from <paramref name="view"/>, and write the takes for
        /// <paramref name="shot"/>. Logs a line per rider; returns the count of what to look at (no start run, a
        /// variant skipped, a crash).
        /// </summary>
        public static int Run(RideSession session, ShotView view, string shot, int riders, int variants, Action<string> log)
        {
            var pack = session.Pack;
            var meta = pack.Meta;
            var start = GhostStartLine.Of(pack.Features, meta.StartX, meta.StartY, meta.StartRun);
            if (start == null)
            {
                log($"ride: no start run (meta.start.run {meta.StartRun ?? "none"}): no ghosts");
                return 1;
            }
            Preload(pack.Fine, start, view);
            var line = OnGround(start, view);
            var bot = new GhostLineBot(session, view);
            var rides = Plan(line, riders, variants).Select(v => Ride(bot, line, v, view)).ToList();
            // every variant skipped: keep the shot's last good takes rather than leave the menu empty
            bool ridden = rides.Any(r => r.Skipped == null);
            var written = ridden
                ? Write(Path.Combine(pack.Dir, "attract"), meta.Slug ?? Path.GetFileName(pack.Dir), meta.Build, shot, rides)
                : new List<string>();
            int problems = 0;
            foreach (var r in rides)
            {
                if (r.Skipped != null) { log($"  v{r.Variant.Index + 1}: skipped, {r.Skipped}"); problems++; continue; }
                var lead = r.Lead;
                for (int i = 0; i < r.Group.Count; i++)
                {
                    var g = r.Group[i];
                    log(string.Format(CultureInfo.InvariantCulture,
                        "  v{0} rider {1} {2,-14} {3,5:F1} s, {4,5:F1} s in view, starts {5}, ends {6}, nearest {7:F0} m{8}",
                        r.Variant.Index + 1, i + 1, r.Variant.Outfits[i], Length(g.Samples), g.InView,
                        g.Start, g.End, g.Nearest, i > 0 ? "" : string.Format(CultureInfo.InvariantCulture,
                            "; {0} crashes{1}, {2}/{3} waypoints, {4} stalls", lead.Crashes,
                            lead.LastHit != "" ? $" (hit {lead.LastHit})" : "", lead.Reached, lead.Waypoints, lead.Skipped)));
                }
                if (lead.Crashes > 0) problems++;
            }
            if (!ridden) { log("  nothing ridden: the shot's earlier takes are left as they were"); return problems; }
            double inView = rides.Where(r => r.Group != null).SelectMany(r => r.Group).Sum(g => g.InView);
            log(string.Format(CultureInfo.InvariantCulture,
                "  wrote {0} takes, listed in attract/index.json; {1:F0} rider-seconds in view{2}",
                written.Count, inView, inView < 5 ? ": the shot hardly sees the start run" : ""));
            return problems;
        }

        /// <summary>the fine heights over the line and <see cref="Around"/> m round it, and under the eye, read now</summary>
        public static void Preload(HeightSet fine, IReadOnlyList<(double X, double Y)> line, ShotView view)
        {
            if (fine == null) return;
            double minX = line.Min(p => p.X) - Around, maxX = line.Max(p => p.X) + Around;
            double minY = line.Min(p => p.Y) - Around, maxY = line.Max(p => p.Y) + Around;
            Load(fine, minX, minY, maxX, maxY);
            Load(fine, view.X, view.Y, view.X, view.Y);
        }

        static void Load(HeightSet f, double minX, double minY, double maxX, double maxY)
        {
            var m = f.Meta;
            int Tile(double v, double min, int n) => Math.Max(0, Math.Min(n - 1, (int)Math.Floor((v - min) / f.Size)));
            for (int ty = Tile(minY, m.MinY, m.TilesY); ty <= Tile(maxY, m.MinY, m.TilesY); ty++)
                for (int tx = Tile(minX, m.MinX, m.TilesX); tx <= Tile(maxX, m.MinX, m.TilesX); tx++)
                    if (!f.IsLoaded(tx, ty)) f.LoadTile(tx, ty);
        }

        /// <summary>the line on the snow, each point with its distance from the eye</summary>
        public static List<LinePoint> OnGround(IReadOnlyList<(double X, double Y)> line, ShotView view) =>
            line.Select(p => { double z = view.Ground(p.X, p.Y); return new LinePoint(p.X, p.Y, z, view.Distance(p.X, p.Y, z)); }).ToList();

        /// <summary>
        /// the variants: <paramref name="riders"/> each in outfits from the bright set when the line is mostly far out,
        /// every third goofy, the first partner on alternate sides, the lines shifted 0, +1, -1 (then wider) across
        /// </summary>
        public static List<GhostVariant> Plan(IReadOnlyList<LinePoint> line, int riders, int variants)
        {
            var d = line.Select(p => p.D).OrderBy(v => v).ToList();
            var pool = d[d.Count >> 1] > T.FarM ? T.BrightOutfits : T.Outfits;
            var shifts = new[] { 0, 1, -1 };
            return Enumerable.Range(0, variants).Select(v => new GhostVariant
            {
                Index = v,
                Outfits = Enumerable.Range(0, riders).Select(i => pool[(i + v * riders) % pool.Count]).ToArray(),
                Goofy = Enumerable.Range(0, riders).Select(i => (i + v) % 3 == 1).ToArray(),
                Side = v % 2 == 1 ? -1 : 1, Shift = shifts[v % 3] * (1 + v / 3), Phase = (double)v / variants,
            }).ToList();
        }

        /// <summary>the waypoints moved <paramref name="side"/> x VariantShiftFrac of their distance (clamped) across their way</summary>
        public static List<LinePoint> Shift(List<LinePoint> w, double side)
        {
            if (side == 0) return w;
            var o = new List<LinePoint>(w.Count);
            for (int i = 0; i < w.Count; i++)
            {
                var a = w[Math.Max(0, i - 1)];
                var b = w[Math.Min(w.Count - 1, i + 1)];
                double l = Geom2D.Length(b.X - a.X, b.Y - a.Y);
                if (l == 0) l = 1;
                double off = side * Math.Max(T.VariantShiftMinM, Math.Min(T.VariantShiftMaxM, T.VariantShiftFrac * w[i].D));
                o.Add(new LinePoint(w[i].X + (b.Y - a.Y) / l * off, w[i].Y - (b.X - a.X) / l * off, w[i].Z, w[i].D));
            }
            return o;
        }

        /// <summary>ride one variant down <paramref name="line"/>: the lead by the bot, its partners beside it</summary>
        public static VariantRide Ride(GhostLineBot bot, IReadOnlyList<LinePoint> line, GhostVariant v, ShotView view)
        {
            var res = new VariantRide { Variant = v };
            if (line.Count < T.MinRun) { res.Skipped = $"only {line.Count} points on the terrain"; return res; }
            res.Lead = bot.Ride(Shift(GhostLineBot.Waypoints(line), v.Shift), v.Phase, v.Goofy[0]);
            res.Group = GhostGroup.Form(res.Lead.Samples, v.Goofy, v.Side, Line, res.Lead.Crest, view);
            return res;
        }

        /// <summary>
        /// the rides' takes into <paramref name="attractDir"/> as &lt;shot&gt;-start-run[-v&lt;n&gt;]-&lt;i&gt;.json, replacing
        /// the shot's earlier generated ones (any other take stays), listed under ghosts and shotGhosts in index.json.
        /// The variants share a cycle (the longest ride plus RestS) and set off a share of it apart. The files written.
        /// </summary>
        public static List<string> Write(string attractDir, string slug, string build, string shot, IReadOnlyList<VariantRide> rides)
        {
            string indexFile = Path.Combine(attractDir, "index.json");
            var index = JObject.Parse(File.ReadAllText(indexFile));
            var old = (index["shotGhosts"]?[shot] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
            // only plain names: an index entry never reaches outside attract/
            foreach (var f in old) if (f != null && Path.GetFileName(f) == f) File.Delete(Path.Combine(attractDir, f));
            var ghosts = (index["ghosts"] as JArray)?.Select(t => (string)t).Where(f => !old.Contains(f)).ToList() ?? new List<string>();

            int variants = rides.Count;
            var ok = rides.Where(r => r.Skipped == null).ToList();
            double longest = ok.SelectMany(r => r.Group).Select(g => Length(g.Samples)).DefaultIfEmpty(0).Max();
            double every = Math.Round(longest + T.RestS, 2, MidpointRounding.AwayFromZero), step = every / variants;
            var written = new List<string>();
            foreach (var r in ok)
                for (int i = 0; i < r.Group.Count; i++)
                {
                    var g = r.Group[i];
                    var take = new AttractTake
                    {
                        pack = slug, discipline = "board", stance = r.Variant.Goofy[i] ? "goofy" : "regular", outfit = r.Variant.Outfits[i],
                        backdrop = true, shot = shot, build = build,
                        delay = variants > 1 ? Math.Round(r.Variant.Index * step, 2, MidpointRounding.AwayFromZero) : (double?)null,
                        every = variants > 1 ? every : (double?)null,
                    };
                    double t0 = g.Samples[0].t;
                    foreach (var s in g.Samples) { var c = s.Copy(); c.t -= t0; take.replay.samples.Add(c); }
                    string file = variants > 1
                        ? string.Format(CultureInfo.InvariantCulture, "{0}-{1}-v{2}-{3}.json", shot, Line, r.Variant.Index + 1, i + 1)
                        : string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2}.json", shot, Line, i + 1);
                    File.WriteAllText(Path.Combine(attractDir, file), take.ToJson() + "\n");
                    written.Add(file);
                }
            index["ghosts"] = new JArray(ghosts.Concat(written));
            if (!(index["shotGhosts"] is JObject byShot)) index["shotGhosts"] = byShot = new JObject();
            byShot[shot] = new JArray(written);
            File.WriteAllText(indexFile, index.ToString(Formatting.Indented) + "\n");
            return written;
        }

        static double Length(List<ReplaySample> s) => s[s.Count - 1].t - s[0].t;

        /// <summary>set and not false (meta.attract is an object, index.json's generated a bool)</summary>
        static bool Truthy(JToken t) => t != null && t.Type != JTokenType.Null && !(t.Type == JTokenType.Boolean && !(bool)t);
    }
}
