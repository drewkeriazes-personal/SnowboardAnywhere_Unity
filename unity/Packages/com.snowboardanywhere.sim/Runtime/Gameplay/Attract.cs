using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-28: a ghost take for the main menu (TS world/AttractGhosts.ts `AttractTake`, version 1): a run Drew recorded (or
    /// the pack's bot rode), replayed behind the menu with no physics. The samples are Replay samples (20 Hz) with times
    /// from 0, so `replay.at(lt)` is the pose at take time `lt` and `replay.overlay` puts it on a Rider for the view.
    /// </summary>
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class AttractTake
    {
        const int Version = 1;
        /// <summary>the decimals a file's numbers are kept to</summary>
        const int Places = 4;

        [JsonProperty("version", Order = -2)] int FileVersion => Version;
        /// <summary>the pack slug it was ridden on, "board" or "ski" (whatever the player's setting), "regular" or "goofy",
        /// an OUTFIT_PRESETS name</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string pack;
        [JsonProperty] public string discipline = "board", stance = "regular";
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string outfit;
        /// <summary>FEAT-179 / FEAT-181: made for the far slopes; the shot it was made for and the pack build it was ridden on</summary>
        [JsonProperty] public bool backdrop;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string shot, build;
        /// <summary>FEAT-181: seconds after the menu goes live before it first sets off, and how often it sets off again (null: at once, on its own length)</summary>
        [JsonProperty] public double? delay, every;
        /// <summary>its inputs (<see cref="RunRecording"/>), its times from <see cref="RunRecording.From"/>; null: none kept</summary>
        [JsonProperty(Order = 2)] public string run;
        public readonly Replay replay = new Replay();
        [JsonProperty("samples", Order = 1, ObjectCreationHandling = ObjectCreationHandling.Reuse)]
        List<ReplaySample> Samples => replay.samples;

        /// <summary>the take in `json`, or null when it is not a version 1 take with 2 samples or more (TS `add` drops those)</summary>
        public static AttractTake parse(string json)
        {
            if (!(GameJson.Parse(json) is JObject o) || GameJson.Num(o["version"]) != Version || !(o["samples"] is JArray)) return null;
            var take = GameJson.To<AttractTake>(o);
            var samples = take.replay.samples;
            samples.RemoveAll(s => s == null);
            if (samples.Count < 2) return null;
            double t0 = samples[0].t;
            foreach (var s in samples) s.t -= t0;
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

        /// <summary>the take as a version 1 file (what <see cref="parse"/> reads back)</summary>
        public string ToJson() => GameJson.Write(this, Places);
    }

    /// <summary>
    /// U-28: one resort's menu entry (TS world/AttractShots.ts `AttractEntry`): the take files and the folder they are in.
    /// The game's hand-made `attract/index.json` (keyed by slug; the TS game's `game/public/attract/`) wins; a resort it
    /// has no entry for takes its pack's own `attract/index.json` (FEAT-175), with the files read from the pack.
    /// </summary>
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class AttractEntry
    {
        public string dir;
        [JsonProperty] public string[] ghosts = new string[0], stills = new string[0];
        [JsonProperty] public bool shots;
        [JsonProperty] Cast cast;
        /// <summary>the Unity still layer, `engines.unity` (MapPacker pack-format: Stills per engine), or null</summary>
        public JObject unity;
        [JsonProperty("engines")] JToken Engines { set => unity = (value as JObject)?["unity"] as JObject; }

        /// <summary>the entry for `slug` (null when neither has one): `gameDir` the game's attract folder (or null), `packDir` the pack's folder</summary>
        public static AttractEntry find(string gameDir, string slug, string packDir)
        {
            var man = gameDir == null ? null : GameJson.ReadFile<JObject>(Path.Combine(gameDir, "index.json"));
            if (man?[slug] is JObject mine) return from(mine, Path.Combine(gameDir, slug));
            return ofPack(packDir);
        }

        /// <summary>the pack's own entry (null when it has none)</summary>
        public static AttractEntry ofPack(string packDir)
        {
            string own = packDir == null ? null : Path.Combine(packDir, "attract");
            return own != null && GameJson.ReadFile<JObject>(Path.Combine(own, "index.json")) is JObject pe ? from(pe, own) : null;
        }

        static AttractEntry from(JObject saved, string dir)
        {
            var e = GameJson.To<AttractEntry>(saved);
            e.dir = dir;
            return e;
        }

        /// <summary>
        /// The riders taking turns: `every` is the cycle they share (s) and `delay` when each take first sets off, by its file
        /// name. Both go over the take file's own, so a take is swapped in the index alone; a listed take with no delay here
        /// keeps its own timing.
        /// </summary>
        [JsonObject(MemberSerialization.OptIn)]
        sealed class Cast
        {
            [JsonProperty] public double? every;
            [JsonProperty] public Dictionary<string, double> delay;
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
                if (cast?.delay != null && cast.delay.TryGetValue(f, out double delay))
                {
                    take.delay = delay;
                    take.every = cast.every ?? take.every;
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
