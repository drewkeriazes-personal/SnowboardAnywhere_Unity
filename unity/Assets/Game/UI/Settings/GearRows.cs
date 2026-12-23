using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>where the gear room's camera stands: the rider whole, his clothes, his goggles with the window beyond</summary>
    public enum GearStop { Rider, Outfit, Goggles }

    /// <summary>what of the rider a row changes, which the Outfit stop looks at</summary>
    public enum GearPart { Whole, Head, Top, Hands, Legs }

    /// <summary>
    /// The gear room's rows: Settings > Rider's own and the goggle lens, sorted by camera stop, so both screens write the
    /// same settings. A colour steps here through the colours the presets use for that piece, and opens the wheel for
    /// any other. Plain C#, no UnityEngine.
    /// </summary>
    public static class GearRows
    {
        static readonly (string id, GearPart part, string label)[] Rider =
        {
            ("outfit.preset", GearPart.Whole, null), (SettingsRows.MyOutfits, GearPart.Whole, null),
            ("outfit.model", GearPart.Whole, null), ("outfit.v1Look", GearPart.Whole, null),
            ("outfit.board", GearPart.Whole, "Board colour"),
        };
        static readonly (string id, GearPart part, string label)[] Outfit =
        {
            ("outfit.head", GearPart.Head, null), ("outfit.helmet", GearPart.Head, "Head colour"),
            (SettingsRows.Face, GearPart.Head, null), (SettingsRows.FaceColour, GearPart.Head, "Balaclava colour"),
            ("outfit.top", GearPart.Top, null), ("outfit.jacket", GearPart.Top, "Top colour"),
            ("outfit.hands", GearPart.Hands, null), ("outfit.gloves", GearPart.Hands, "Hands colour"),
            ("outfit.bottom", GearPart.Legs, null), ("outfit.pants", GearPart.Legs, "Bottom colour"),
            ("outfit.onePiece", GearPart.Legs, null),
        };
        static readonly (string id, GearPart part, string label)[] Goggles =
        {
            ("goggleLens", GearPart.Head, null), ("lensStrength", GearPart.Head, null),
        };

        static (string id, GearPart part, string label)[] All(GearStop stop) =>
            stop == GearStop.Rider ? Rider : stop == GearStop.Outfit ? Outfit : Goggles;

        /// <summary>the row opens a sheet on select: the colour wheel, or the player's outfits</summary>
        public static bool Opens(string id) => id == SettingsRows.MyOutfits || SettingsRows.ById(id).kind == RowKind.color;

        static IEnumerable<(string id, GearPart part, string label)> Every => Rider.Concat(Outfit).Concat(Goggles);

        /// <summary>every row id at a stop, shown or not</summary>
        public static IEnumerable<string> Ids(GearStop stop) => All(stop).Select(r => r.id);

        /// <summary>
        /// the row has something to change: a piece the picked body wears only one way is left out, and so is the v1 look
        /// off the body it belongs to, and the balaclava's colour without a custom one
        /// </summary>
        public static bool Shown(Settings s, string id)
        {
            if (id == "outfit.v1Look") return SettingsRows.Str(SettingsRows.ById("outfit.model").get(s)) == "original";
            if (id == SettingsRows.FaceColour) return Off(s, id) == null;
            var opts = SettingsRows.ById(id).opts?.Invoke(s);
            return opts == null || opts.Length > 1;
        }

        /// <summary>why the row, though shown, can't be changed right now, or null</summary>
        public static string Off(Settings s, string id) => SettingsRows.ById(id).off?.Invoke(s);

        public static GearPart Part(string id) => Every.First(r => r.id == id).part;

        public static string Label(string id) => Every.First(r => r.id == id).label ?? SettingsRows.ById(id).label;

        /// <summary>a colour row's hex, or null for any other row</summary>
        public static string Hex(Settings s, string id)
        {
            var row = SettingsRows.ById(id);
            return row.kind == RowKind.color ? SettingsRows.Str(row.get(s)) : null;
        }

        /// <summary>
        /// the colours a colour row steps through: each preset's for that piece, once, named by the first that has it. The
        /// presets leave the face bare, so the balaclava takes their jackets'.
        /// </summary>
        public static (string name, string hex)[] Colours(string id)
        {
            string piece = id == SettingsRows.FaceColour ? "jacket" : id.Substring("outfit.".Length);
            return Settings.OUTFIT_PRESETS.Select(p => (name: p.Key, hex: p.Value[piece])).GroupBy(c => c.hex).Select(g =>
                g.First()).ToArray();
        }

        /// <summary>the row's value in words; a colour by the preset it comes from, Custom for one of your own</summary>
        public static string Value(Settings s, string id)
        {
            if (id == SettingsRows.MyOutfits) return $"{OwnOutfits.All(s).Count} of {OwnOutfits.Max}";
            if (Off(s, id) != null) return "Unavailable";
            var row = SettingsRows.ById(id);
            if (row.kind == RowKind.color) return Colours(id).FirstOrDefault(c => c.hex == Hex(s, id)).name ?? "Custom";
            return SettingsRows.ValueText(row, s, row.get(s));
        }

        /// <summary>
        /// The row's value one step left (-1) or right (1), round past the ends; a slider stops at its ends. False when
        /// nothing changes. A colour of your own steps onto the first or the last.
        /// </summary>
        public static bool TryStep(Settings s, string id, int d, out object next)
        {
            var row = SettingsRows.ById(id);
            if (row.kind != RowKind.color) return RowStep.TryStep(row, s, d, row.kind ==
                RowKind.slider ? StepRule.Adjust : StepRule.Cycle, out next);
            var colours = Colours(id);
            int i = System.Array.FindIndex(colours, c => c.hex == Hex(s, id)), n = colours.Length;
            next = colours[i < 0 ? (d > 0 ? 0 : n - 1) : (i + d + n) % n].hex;
            return true;
        }
    }
}
