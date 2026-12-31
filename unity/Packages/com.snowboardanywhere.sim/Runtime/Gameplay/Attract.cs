using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-28: a ghost take for the main menu (TS world/AttractGhosts.ts `AttractTake`, version 1): a run Drew recorded (or
    /// the pack's bot rode), replayed behind the menu with no physics. The samples are Replay samples (20 Hz) with times
    /// from 0, so `replay.at(lt)` is the pose at take time `lt` and `replay.overlay` puts it on a Rider for the view.
    /// </summary>
    public sealed class AttractTake
    {
        /// <summary>the pack slug it was ridden on, "board" or "ski" (whatever the player's setting), "regular" or "goofy",
        /// an OUTFIT_PRESETS name</summary>
        public string pack, discipline, stance, outfit;
        /// <summary>FEAT-179 / FEAT-181: made for the far slopes; the shot it was made for and the pack build it was ridden on</summary>
        public bool backdrop;
        public string shot, build;
        /// <summary>FEAT-181: seconds after the menu goes live before it first sets off, and how often it sets off again (null: at once, on its own length)</summary>
        public double? delay, every;
        public readonly Replay replay = new Replay();

        /// <summary>the take in `json`, or null when it is not a version 1 take with 2 samples or more (TS `add` drops those)</summary>
        public static AttractTake parse(string json)
        {
            var o = JsonOut.parse(json) as Dictionary<string, object>;
            if (o == null || JsonOut.numOr(o, "version", 0) != 1 || !(o.TryGetValue("samples", out var sv) && sv is List<object> list)) return null;
            var raw = list.OfType<Dictionary<string, object>>().ToList();
            if (raw.Count < 2) return null;
            string text(string k) => o.TryGetValue(k, out var v) ? v as string : null;
            double? numOrNull(string k) => o.TryGetValue(k, out var v) && v is double d ? d : (double?)null;
            var take = new AttractTake
            {
                pack = text("pack"), discipline = text("discipline") ?? "board", stance = text("stance") ?? "regular", outfit = text("outfit"),
                backdrop = o.TryGetValue("backdrop", out var b) && b is bool bb && bb, shot = text("shot"), build = text("build"),
                delay = numOrNull("delay"), every = numOrNull("every"),
            };
            double t0 = JsonOut.numOr(raw[0], "t", 0);
            foreach (var s in raw)
            {
                double N(string k) => JsonOut.numOr(s, k, 0);
                take.replay.samples.Add(new ReplaySample
                {
                    t = N("t") - t0, x = N("x"), y = N("y"), z = N("z"), h = N("h"), lg = N("lg"), e = N("e"), f = (int)N("f"),
                    hd = N("hd"), vx = N("vx"), vy = N("vy"), vz = N("vz"), ln = N("ln"), fl = N("fl"), sq = N("sq"), jc = N("jc"),
                    on = N("on"), hc = N("hc"), cf = N("cf"), cs = N("cs"), ph = N("ph"),
                    trick = TrickPose.Read(N),
                });
            }
            return take;
        }

        /// <summary>
        /// The recording's samples from <paramref name="from"/> to <paramref name="to"/> (recording time, both kept) as a
        /// take, its times from 0 to the millisecond. Port of TS world/AttractGhosts.ts takeFrom.
        /// </summary>
        public static AttractTake Of(Replay recording, double from, double to, string pack, string discipline, string stance,
            string outfit)
        {
            var take = new AttractTake { pack = pack, discipline = discipline, stance = stance, outfit = outfit };
            foreach (var s in recording.samples)
            {
                if (s.t < from || s.t > to) continue;
                var c = s.Copy();
                c.t = Math.Round(s.t - from, 3, MidpointRounding.AwayFromZero);
                take.replay.samples.Add(c);
            }
            return take;
        }

        /// <summary>the take as a version 1 file, the numbers to 4 places (what <see cref="parse"/> reads back)</summary>
        public string ToJson()
        {
            var fields = new List<(string k, string v)>
            {
                ("version", "1"), ("pack", JsonOut.str(pack)), ("discipline", JsonOut.str(discipline)), ("stance", JsonOut.str(stance)),
                ("outfit", JsonOut.str(outfit)), ("backdrop", backdrop ? "true" : "false"), ("shot", JsonOut.str(shot)),
                ("build", JsonOut.str(build)),
            };
            if (delay.HasValue) fields.Add(("delay", Num(delay.Value)));
            if (every.HasValue) fields.Add(("every", Num(every.Value)));
            fields.Add(("samples", JsonOut.arr(replay.samples.Select(Json))));
            return JsonOut.obj(fields.ToArray());
        }

        static string Json(ReplaySample s)
        {
            var fields = new List<(string k, string v)>
            {
                ("t", Num(s.t)), ("x", Num(s.x)), ("y", Num(s.y)), ("z", Num(s.z)), ("h", Num(s.h)), ("lg", Num(s.lg)),
                ("e", Num(s.e)), ("f", Num(s.f)), ("hd", Num(s.hd)), ("vx", Num(s.vx)), ("vy", Num(s.vy)), ("vz", Num(s.vz)),
                ("ln", Num(s.ln)), ("fl", Num(s.fl)), ("sq", Num(s.sq)), ("jc", Num(s.jc)), ("on", Num(s.on)), ("hc", Num(s.hc)),
                ("cf", Num(s.cf)), ("cs", Num(s.cs)),
            };
            if (s.ph != 0) fields.Add(("ph", Num(s.ph)));
            if (s.trick != null) fields.AddRange(s.trick.Fields().Select(f => (f.key, Num(f.value))));
            return JsonOut.obj(fields.ToArray());
        }

        static string Num(double v) => JsonOut.num(Math.Round(v, 4, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// U-28: one resort's menu entry (TS world/AttractShots.ts `AttractEntry`): the take files and the folder they are in.
    /// The game's hand-made `attract/index.json` (keyed by slug; the TS game's `game/public/attract/`) wins; a resort it
    /// has no entry for takes its pack's own `attract/index.json` (FEAT-175), with the files read from the pack.
    /// </summary>
    public sealed class AttractEntry
    {
        public string dir;
        public string[] ghosts = new string[0], stills = new string[0];
        public bool shots;
        /// <summary>
        /// the riders taking turns (`cast`): `every` is the cycle they share (s) and `delay` when each take first sets off,
        /// by its file name. Both go over the take file's own, so a take is swapped in the index alone; a listed take with
        /// no delay here keeps its own timing
        /// </summary>
        double? castEvery;
        Dictionary<string, object> castDelays;
        /// <summary>the Unity still layer, `engines.unity` (MapPacker pack-format: Stills per engine), or null</summary>
        public Dictionary<string, object> unity;

        /// <summary>the entry for `slug` (null when neither has one): `gameDir` the game's attract folder (or null), `packDir` the pack's folder</summary>
        public static AttractEntry find(string gameDir, string slug, string packDir)
        {
            if (gameDir != null && read(Path.Combine(gameDir, "index.json")) is Dictionary<string, object> man
                && man.TryGetValue(slug, out var e) && e is Dictionary<string, object> mine)
                return from(mine, Path.Combine(gameDir, slug));
            return ofPack(packDir);
        }

        /// <summary>the pack's own entry (null when it has none)</summary>
        public static AttractEntry ofPack(string packDir)
        {
            string own = packDir == null ? null : Path.Combine(packDir, "attract");
            return own != null && read(Path.Combine(own, "index.json")) is Dictionary<string, object> pe ? from(pe, own) : null;
        }

        static object read(string path)
        {
            try { return File.Exists(path) ? JsonOut.parse(File.ReadAllText(path)) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        static AttractEntry from(Dictionary<string, object> o, string dir)
        {
            string[] texts(string k) => o.TryGetValue(k, out var v) && v is List<object> a ? a.OfType<string>().ToArray() : new string[0];
            Dictionary<string, object> map(Dictionary<string, object> of, string k) =>
                of != null && of.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
            var cast = map(o, "cast");
            return new AttractEntry
            {
                dir = dir, ghosts = texts("ghosts"), stills = texts("stills"), shots = o.TryGetValue("shots", out var s) && s is bool b && b,
                unity = map(map(o, "engines"), "unity"),
                castEvery = cast != null && cast.TryGetValue("every", out var every) ? every as double? : null,
                castDelays = map(cast, "delay"),
            };
        }

        /// <summary>every take that loads, in the entry's order (a missing or broken file is left out, as TS does)</summary>
        public List<AttractGhost> load()
        {
            var list = new List<AttractGhost>();
            foreach (string f in ghosts)
            {
                string p = Path.Combine(dir, f);
                AttractTake take = null;
                try { if (File.Exists(p)) take = AttractTake.parse(File.ReadAllText(p)); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                if (take == null) continue;
                if (castDelays != null && castDelays.TryGetValue(f, out var at) && at is double delay)
                {
                    take.delay = delay;
                    take.every = castEvery ?? take.every;
                }
                list.Add(new AttractGhost(take, f));
            }
            return list;
        }
    }

    /// <summary>
    /// U-28: one take on the menu's clock (TS AttractGhosts minus the view): when it is out, where it is, and the part of
    /// it that is shown. `t` is seconds since the menu went live. FEAT-181: it first sets off after `delay` and again every
    /// `every` seconds; FEAT-177: it shows only over `from..to`, fitted to the backdrop camera by `fitWindow`, and fades
    /// in (out) over FADE where that window starts (ends) in frame. The view, LOD and terrain culling are U-71's.
    /// </summary>
    public sealed class AttractGhost
    {
        /// <summary>take seconds between the in-frame tests, and the fade (s)</summary>
        public const double VIEW_STEP = 0.1, FADE = 0.5;

        public readonly AttractTake take;
        public readonly string file;
        public readonly double dur, delay, every;
        public double from, to;
        public bool fadeIn, fadeOut;

        public AttractGhost(AttractTake take, string file)
        {
            this.take = take; this.file = file;
            dur = take.replay.end; to = dur;
            every = Math.Max(dur, take.every ?? 0); delay = Math.Max(0, take.delay ?? 0);
        }

        /// <summary>the take time at menu time `t`, -1 when it is not out (before its delay, or between its runs)</summary>
        public double localTime(double t)
        {
            if (dur <= 0) return 0;
            if (t < delay) return -1;
            double lt = (t - delay) % every;
            return lt <= dur ? lt : -1;
        }

        /// <summary>FEAT-177: fit the shown window to a camera: `seen` says whether a pose is in frame (TS: the frustum against a 3 m sphere round the rider)</summary>
        public void fitWindow(Func<ReplaySample, bool> seen)
        {
            bool at(double lt) { var s = take.replay.at(lt); return s != null && seen(s); }
            double first = -1, last = -1;
            for (double lt = 0; lt <= dur; lt += VIEW_STEP) if (at(lt)) { if (first < 0) first = lt; last = lt; }
            from = first < 0 ? 0 : Math.Max(0, first - VIEW_STEP);
            to = last < 0 ? dur : Math.Min(dur, last + VIEW_STEP);
            fadeIn = first >= 0 && at(from);
            fadeOut = last >= 0 && at(to);
        }

        /// <summary>is it shown at take time `lt` (localTime)?</summary>
        public bool shown(double lt) => lt >= from && lt <= to;

        /// <summary>its opacity at take time `lt` while shown</summary>
        public double alpha(double lt) => Math.Min(Math.Min(fadeIn ? (lt - from) / FADE : 1, fadeOut ? (to - lt) / FADE : 1), 1);

        /// <summary>the pose at menu time `t`, null when it is not shown (the same object each call, as Replay.at)</summary>
        public ReplaySample poseAt(double t)
        {
            double lt = localTime(t);
            return shown(lt) ? take.replay.at(lt) : null;
        }
    }
}
