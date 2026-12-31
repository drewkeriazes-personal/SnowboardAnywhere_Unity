using System;
using System.Globalization;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>a shots.json `conditions` object, null for a field it leaves out or has as another kind of value</summary>
    public sealed class SavedConditions
    {
        public string Clouds { get; set; }
        /// <summary>"pack" or an hour</summary>
        public object TimeOfDay { get; set; }
        public double? Month { get; set; }
        public string NewSnow { get; set; }
        public string SnowDay { get; set; }
        public bool? ValleyFog { get; set; }
        public double? CloudTime { get; set; }
    }

    /// <summary>
    /// What a menu shot looks like, whatever the player saved: the Settings fields that change the picture, which the
    /// menu draws while it is up and its still was shot in. Port of ShotConditions in game/src/world/AttractShots.ts.
    /// </summary>
    public sealed class ShotConditions
    {
        /// <summary>the conditions of a shot that names none, and of the start shot (TS DEFAULT_CONDITIONS)</summary>
        public static readonly ShotConditions Default = new ShotConditions(Cover.Few, null, 2, "none", SnowDay.mid, false, 0);

        /// <summary>the Settings fields a shot overrides; picking one in the menu's Settings shows the player's (TS CONDITION_FIELDS)</summary>
        public static readonly string[] Fields = { "clouds", "timeOfDay", "month", "newSnow", "snowDay", "valleyFog" };

        public Cover Clouds { get; }
        /// <summary>the local hour, or null for the pack's own sun</summary>
        public double? Hour { get; }
        /// <summary>1..12, the season for a set hour</summary>
        public int Month { get; }
        /// <summary>the New snow setting's value ("none", "dusting", "6in", "powder")</summary>
        public string NewSnow { get; }
        public SnowDay Day { get; }
        public bool ValleyFog { get; }
        /// <summary>seconds of wind the cumulus start at, so the clouds stand where the still has them</summary>
        public double CloudTime { get; }

        public ShotConditions(Cover clouds, double? hour, int month, string newSnow, SnowDay day, bool valleyFog, double cloudTime)
        {
            Clouds = clouds;
            Hour = hour;
            Month = month;
            NewSnow = newSnow;
            Day = day;
            ValleyFog = valleyFog;
            CloudTime = cloudTime;
        }

        /// <summary>
        /// The conditions a shot was saved with. A field it leaves out, or one this build cannot read, takes the default's
        /// value (an unknown weather reads as scattered and a month outside 1..12 as February, as a saved setting does);
        /// <paramref name="complete"/> says whether every field was there and readable.
        /// </summary>
        public static ShotConditions Of(SavedConditions saved, out bool complete)
        {
            var d = Default;
            complete = saved?.Clouds != null && saved.TimeOfDay != null && saved.Month != null && saved.NewSnow != null
                && saved.SnowDay != null && saved.ValleyFog != null && saved.CloudTime != null;
            if (saved == null) return d;
            return new ShotConditions(
                saved.Clouds == null ? d.Clouds : Weather.Parse(saved.Clouds) ?? Cover.Scattered,
                saved.TimeOfDay as double?,
                saved.Month is double month && month >= 1 && month <= 12 ? (int)month : d.Month,
                saved.NewSnow ?? d.NewSnow,
                WireText.ParseOr(saved.SnowDay, d.Day),
                saved.ValleyFog ?? d.ValleyFog,
                saved.CloudTime ?? d.CloudTime);
        }

        /// <summary>every field the same (a still made in other conditions shows another picture)</summary>
        public bool SameAs(ShotConditions o) =>
            o != null && Clouds == o.Clouds && Hour == o.Hour && Month == o.Month && NewSnow == o.NewSnow && Day == o.Day
            && ValleyFog == o.ValleyFog && CloudTime.Equals(o.CloudTime);

        /// <summary>the fields as one path-safe text, for the kept still's key</summary>
        public string Key => string.Join("_", Weather.Names[(int)Clouds],
            Hour is double h ? h.ToString("R", CultureInfo.InvariantCulture) : "pack", Month.ToString(CultureInfo.InvariantCulture),
            NewSnow, WireText.Of(Day), ValleyFog ? "fog" : "nofog", CloudTime.ToString("R", CultureInfo.InvariantCulture));

        public static bool IsField(string what) => Array.IndexOf(Fields, what) >= 0;
    }
}
