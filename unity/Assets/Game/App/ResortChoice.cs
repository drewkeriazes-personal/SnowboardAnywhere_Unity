using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.App
{
    // inside the namespace, so a SnowboardAnywhere.Settings namespace (the tests') cannot shadow the type
    using Settings = SnowboardAnywhere.Game.UI.Settings;

    /// <summary>
    /// The player profile's rules apart from its files: which resort Start opens, the run it starts at, and the command
    /// line over the saved settings.
    /// </summary>
    public static class ResortChoice
    {
        /// <summary>the picker's choice, else the last resort ridden, else the default, else any installed pack (synth last)</summary>
        public static string PickResort(string picked, string lastRidden, string fallback, ICollection<string> installed) =>
            picked ?? new[] { lastRidden, fallback }
                .Concat(installed.OrderBy(k => k == "synth").ThenBy(k => k, StringComparer.Ordinal))
                .FirstOrDefault(k => k != null && installed.Contains(k));

        /// <summary>the highest named run (by its top point) that is not an area; null with none</summary>
        public static string TopRun(Features f) => f.Runs
            .Where(r => !r.Area && !string.IsNullOrEmpty(r.Name) && r.Points != null && r.Points.Length >= 2)
            .OrderByDescending(r => r.Points.Max(p => p.Length > 2 ? p[2] : 0)).FirstOrDefault()?.Name;

        /// <summary>the command line's -rider, -lens, -stance and -lowgfx over the settings, as TS Game.ts</summary>
        public static Settings WithCommandLine(Settings s, GameOptions opt)
        {
            if (opt.Rider != null) s["discipline"] = opt.Rider;
            if (opt.Lens != null) s["goggleLens"] = opt.Lens;
            if (opt.Stance != null) s["stance"] = opt.Stance;
            if (!opt.LowGfx) return s;
            s["quality"] = "low";
            s["shadows"] = false;
            s["treeDensity"] = 0.3;
            s["forestDensity"] = 0.35;
            s["pixelRatio"] = 1.0;
            return s;
        }
    }
}
