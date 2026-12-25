using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the menu names: counted from the pack and the shot, never typed (TS MainMenuOpts)</summary>
    public struct MenuInfo
    {
        public string place, region, facts, resortName, resortMeta, start;
        public int built;
        /// <summary>the pack did not pass the resort quality gate yet: its card says Preview</summary>
        public bool preview;

        /// <summary>
        /// The title's facts and the resort card's line, as the TS main menu builds them (port of game/src/ui/MainMenu.ts).
        /// A zero count, top or vertical is left out, as JS truthiness drops it there. `metric` is Settings > Units,
        /// read once when the menu is built, as TS does.
        /// </summary>
        public static MenuInfo For(PackMeta meta, ResortNumbers numbers, AttractShot shot, int built, bool metric)
        {
            string H(double m) => Units.Height(m, metric);
            string elev = shot.elev != null ? $"Elev. {H(shot.elev.Value)} {shot.elevWhere}" : null;
            string runs = numbers.runs > 0 ? $"{numbers.runs} runs" : null;
            string lifts = numbers.lifts > 0 ? $"{numbers.lifts} lifts" : null;
            string top = numbers.top is double t && t != 0 ? $"top {H(t)}" : null;
            string vertical = numbers.vertical is double v && v != 0 ? $"{H(v)} vertical" : null;
            return new MenuInfo
            {
                place = shot.place, region = shot.region, facts = Join(elev, runs, lifts, vertical),
                resortName = meta.Name ?? meta.Slug, resortMeta = Join(top, vertical, runs, lifts), start = StartLine(meta), built = built,
            };
        }

        /// <summary>where RIDE starts, as TS Session.ts startLabel: the start's label, else its run, else the resort start</summary>
        public static string StartLine(PackMeta meta) =>
            meta.StartLabel ?? (meta.StartRun != null ? $"Starts on {meta.StartRun}" : "Starts at the resort start");

        /// <summary>the resort card's line under its name, the pack's version ("" for none) first</summary>
        public static string CardLine(string version, string resortMeta) => Join(version, resortMeta);

        static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}
