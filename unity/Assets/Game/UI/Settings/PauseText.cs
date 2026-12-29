using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    public enum PauseAction { resume, restart, map, quit, quitGame, replay, freeride, trial, outrunStart, outrunStop }

    /// <summary>a time trial course in the Mode screen</summary>
    public struct PauseCourse
    {
        public string id, name;
        public double length;
        public double? best;
        /// <summary>how far the rider is from its start (m), or null if not known</summary>
        public double? away;
    }

    /// <summary>what the pause menu shows, read from the ride each time it opens (TS PauseInfo)</summary>
    public sealed class PauseInfo
    {
        public string resort, place;
        /// <summary>this run so far (null: no run going)</summary>
        public (double time, double distance, double vertical, double topSpeed)? run;
        public int dayRuns;
        public double dayVertical;
        public bool metric;
        /// <summary>free, trial or outrun; for a trial, the course id</summary>
        public Mode mode;
        public string course;
        /// <summary>null when the replay viewer can open, else why not</summary>
        public string replayBlocked;
        public List<PauseCourse> courses = new List<PauseCourse>();
        /// <summary>the hour of the day at the resort (0..24), or null on the pack's own sun</summary>
        public double? hour;
    }

    /// <summary>
    /// The pause menu's words, apart from its drawing: the head, the run's stats, the mode, the quick rows' values and the
    /// Weather summary. Port of the text in game/src/ui/PauseMenu.ts.
    /// </summary>
    public static class PauseText
    {
        public static readonly IReadOnlyDictionary<string, string> QuickLabel = new Dictionary<string, string>
        {
            ["camera"] = "Camera", ["clouds"] = "Weather", ["timeOfDay"] = "Time of day", ["dayClock"] = "Clock", ["playlist"] = "Music",
            ["snowDay"] = "Snow", ["newSnow"] = "New snow", ["valleyFog"] = "Valley fog",
        };

        public static string Eyebrow(PauseInfo i) =>
            $"PAUSED · {i.resort.ToUpperInvariant()}" + (i.hour is double h ? " · " + DayTime(h).ToUpperInvariant() : "");

        /// <summary>an hour of the day 0..24 as "4:05 pm" (to the minute below; 0 and 24 are 12:00 am)</summary>
        public static string DayTime(double hour)
        {
            int minutes = (int)Math.Floor((hour % 24 + 24) % 24 * 60 + 1e-6) % (24 * 60);
            int h = minutes / 60, m = minutes % 60;
            return $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "am" : "pm")}";
        }

        /// <summary>the run you are on, else the resort</summary>
        public static string Place(PauseInfo i) => (string.IsNullOrEmpty(i.place) ? i.resort : i.place).ToUpperInvariant();

        /// <summary>this run's stats, or the day's totals with no run going (rich text: the numbers bold)</summary>
        public static string Stats(PauseInfo i)
        {
            bool m = i.metric;
            string st(string v, string l) => $"<b>{v}</b> {l.ToUpperInvariant()}    ";
            if (i.run is { } r)
                return st(Clock(r.time), "time") + st(Units.Distance(r.distance, m), "distance")
                    + st(Units.Height(r.vertical, m), "vertical") + st(Units.Speed(r.topSpeed, m), "top speed");
            string day = i.dayRuns > 0
                ? st(i.dayRuns.ToString(), i.dayRuns == 1 ? "run today" : "runs today")
                    + st(Units.Height(i.dayVertical, m), "vertical today")
                : "";
            return "No run going.    " + day;
        }

        /// <summary>Mode's value: Free ride, Outrun, or the time trial's course</summary>
        public static string ModeLabel(PauseInfo i) =>
            i.mode == Mode.free ? "Free ride"
            : i.mode == Mode.outrun ? "Outrun"
            : i.courses.FirstOrDefault(c => c.id == i.course).name ?? "Time trial";

        /// <summary>a course's best time, or that it has none</summary>
        public static string Best(PauseCourse c) => c.best != null ? Clock(c.best.Value) : "no time yet";

        /// <summary>"1:05.3" past a minute, else "42.0 s"</summary>
        public static string Clock(double t)
        {
            int m = (int)Math.Floor(t / 60);
            double s = t - m * 60;
            return m > 0 ? $"{m}:{Units.F(s, 1).PadLeft(4, '0')}" : $"{Units.F(s, 1)} s";
        }

        /// <summary>a quick row's value as Settings shows it ("" for a row with neither a toggle nor options)</summary>
        public static string Shown(Settings s, string id)
        {
            var r = SettingsRows.ById(id);
            var v = r.get(s);
            if (r.kind == RowKind.toggle) return v is bool b && b ? "On" : "Off";
            if (r.opts == null) return "";
            var opts = r.opts(s);
            int i = SettingsRows.IndexOf(opts, v);
            return i >= 0 ? opts[i].label : SettingsRows.Str(v);
        }

        /// <summary>what the closed Weather group names: "Fresh · 6 in · Valley fog" (no new snow and no fog say nothing)</summary>
        public static string WeatherSummary(Settings s)
        {
            var parts = new[]
            {
                Shown(s, "snowDay"),
                s.str("newSnow") != null && s.str("newSnow") != "none" ? Shown(s, "newSnow") : "",
                s.on("valleyFog") ? QuickLabel["valleyFog"] : "",
            };
            return string.Join(" · ", parts.Where(p => p != ""));
        }
    }
}
