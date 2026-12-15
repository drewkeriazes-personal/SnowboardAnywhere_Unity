using System.Collections.Generic;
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
        public static MenuInfo For(PackMeta meta, ResortNumbers numbers, AttractShot shot, string start, int built, bool metric)
        {
            string H(double m) => Units.Height(m, metric);
            bool top = numbers.top != null && numbers.top.Value != 0, vertical = numbers.vertical != null && numbers.vertical.Value != 0;
            var facts = new List<string>();
            if (shot.elev != null) facts.Add($"Elev. {H(shot.elev.Value)} {shot.elevWhere}");
            if (numbers.runs > 0) facts.Add($"{numbers.runs} runs");
            if (numbers.lifts > 0) facts.Add($"{numbers.lifts} lifts");
            if (vertical) facts.Add($"{H(numbers.vertical.Value)} vertical");
            var line = new List<string>();
            if (top) line.Add($"top {H(numbers.top.Value)}");
            if (vertical) line.Add($"{H(numbers.vertical.Value)} vertical");
            if (numbers.runs > 0) line.Add($"{numbers.runs} runs");
            if (numbers.lifts > 0) line.Add($"{numbers.lifts} lifts");
            return new MenuInfo
            {
                place = shot.place, region = shot.region, facts = string.Join(" · ", facts),
                resortName = meta.Name ?? meta.Slug, resortMeta = string.Join(" · ", line), start = start, built = built,
            };
        }
    }
}
