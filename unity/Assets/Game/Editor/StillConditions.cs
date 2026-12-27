using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.EditorTools
{
    /// <summary>
    /// One -quality and -newsnow pairing of a <see cref="StillCapture"/> run: the game's Detail preset and New snow
    /// setting over the default settings, read through the ride's own <see cref="SceneLook"/> (Trees, Forest, Shadows and
    /// the new snow cover), so a still draws what the game draws at that setting. Each flag takes a comma list and the run
    /// shoots every pairing; with neither flag there is none and the stills keep their usual look.
    /// </summary>
    public sealed class StillConditions
    {
        public static readonly string[] Qualities = { "low", "medium", "high" };
        public static readonly string[] NewSnows = { "none", "dusting", "6in", "powder" };

        public string Quality { get; }
        public string NewSnow { get; }
        public SceneLook Look { get; }
        /// <summary>the new snow as a cover 0..1 (<see cref="SceneLook.NewSnow"/>), for steps outside the ride's assembly</summary>
        public double SnowCover => Look.NewSnow;
        /// <summary>Settings > Trees, Forest and Shadows at this Detail</summary>
        public float Trees => Look.TreeDensity;
        public float Forest => Look.Forest;
        public bool Shadows => Look.Shadows;
        /// <summary>what the still's file name gets after the view: -&lt;quality&gt;-&lt;newsnow&gt;</summary>
        public string Suffix => $"-{Quality}-{NewSnow}";

        StillConditions(string quality, string newSnow, GameOptions options)
        {
            Quality = quality;
            NewSnow = newSnow;
            var s = Settings.TsDefaults();
            Settings.ApplyQuality(s, quality);
            s["newSnow"] = newSnow;
            Look = SceneLook.Of(s, options, null);
        }

        /// <summary>
        /// Every pairing of the two lists, quality first; a list left out is the default setting's one value. Neither
        /// given: one null, the usual still. A value not in <see cref="Qualities"/> or <see cref="NewSnows"/> throws.
        /// </summary>
        public static List<StillConditions> Parse(string quality, string newSnow, GameOptions options)
        {
            if (quality == null && newSnow == null) return new List<StillConditions> { null };
            var d = Settings.TsDefaults();
            var qs = List(quality ?? d.str("quality"), Qualities, "-quality");
            var ns = List(newSnow ?? d.str("newSnow"), NewSnows, "-newsnow");
            return qs.SelectMany(q => ns.Select(n => new StillConditions(q, n, options))).ToList();
        }

        static string[] List(string text, string[] known, string flag)
        {
            var items = text.Split(',').Select(v => v.Trim().ToLowerInvariant()).ToArray();
            foreach (var v in items)
                if (!known.Contains(v)) throw new ArgumentException($"{flag} {v}: not one of {string.Join(", ", known)}");
            return items;
        }

        /// <summary>
        /// the day's snow on the trees at this new snow under the sky as it stands (RideScene.ApplyDaySnow: load, the
        /// storm's part shed since 7 am in the weather's mean wind, sun-side melt, snow ghosts), on TS's default mid-season day
        /// </summary>
        public TreeSnowState TreeSnow(SkyRig sky) =>
            TreeSnowDay.OfDay(SnowCover, SnowDay.mid, sky.Clock.Month, sky.Clock.Hour(DateTime.UtcNow), DaySnow.Clear(sky.Cover),
                WindClock.MeanSpeed(sky.Cover));

        public override string ToString() => $"quality {Quality} newsnow {NewSnow}";
    }
}
