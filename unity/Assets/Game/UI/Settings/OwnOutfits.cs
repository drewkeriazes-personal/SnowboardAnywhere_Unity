using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>An outfit the player kept: its name, the five colours, the pieces picked and the goggle lens.</summary>
    public sealed class OwnOutfit
    {
        public string Name { get; internal set; }
        /// <summary>by the outfit's own keys (jacket, pants, helmet, board, gloves), as "#rrggbb"</summary>
        public Dictionary<string, string> Colours { get; } = new Dictionary<string, string>();
        /// <summary>the pieces that were picked, by the outfit's keys; one left out is worn at its default</summary>
        public Outfit Pieces { get; } = new Outfit();
        /// <summary>null for an outfit that leaves the lens alone</summary>
        public string Lens { get; internal set; }
    }

    /// <summary>
    /// The player's own outfits and recent colours, kept in the settings beside the defaults, so a reset leaves them. What
    /// is read back is checked entry by entry: a broken one is left out and the rest stay. An outfit does not carry the
    /// rider's body, which is a choice of its own. Plain C#, no UnityEngine.
    /// </summary>
    public static partial class OwnOutfits
    {
        public const int Max = 12, MaxName = 24, MaxRecent = 8;
        /// <summary>the setting that names the outfit of your own last picked</summary>
        internal const string PickKey = "outfitPick";
        const string ListKey = "outfits", RecentKey = "recentColours";

        static IEnumerable<string> ColourKeys => Settings.OUTFIT_PRESETS["Classic red"].Keys;
        static IEnumerable<string> PieceKeys => Settings.OUTFIT_LOOK.Names.Where(k => k != "model");

        // ---------------------------------------------------------------- reading

        public static List<OwnOutfit> All(Settings s)
        {
            var kept = new List<OwnOutfit>();
            foreach (var entry in s[ListKey] as JArray ?? new JArray())
            {
                if (kept.Count == Max) break;
                if (!(entry is JObject saved) || !TryRead(GameJson.To<Outfit>(saved), out var o) || o.Name == null) continue;
                o.Name = Unique(o.Name, kept.Select(k => k.Name));
                kept.Add(o);
            }
            return kept;
        }

        /// <summary>an entry is an outfit with its name and its lens among the pieces</summary>
        static bool TryRead(Outfit saved, out OwnOutfit o)
        {
            o = new OwnOutfit { Name = CleanName(saved.Str("name")), Lens = Lens(saved.Str("lens")) };
            foreach (string k in ColourKeys)
            {
                if (!Hsv.TryHex(saved.Str(k), out var hex)) return false;
                o.Colours[k] = hex;
            }
            TakePieces(saved, o);
            return true;
        }

        /// <summary>the pieces a saved object holds, each only as the kind of value its default is</summary>
        static void TakePieces(Outfit from, OwnOutfit o)
        {
            foreach (string k in PieceKeys)
                if (from[k] is object piece && piece.GetType() == Settings.OUTFIT_LOOK[k].GetType()) o.Pieces[k] = piece;
        }

        static string Lens(string id) => SettingsRows.LENSES.Any(l => l.id == id) ? id : null;

        static OwnOutfit Find(List<OwnOutfit> all, string name) => name == null ? null : all.Find(o => o.Name == name);

        /// <summary>the outfit of your own last picked, worn as kept or changed since; null after a preset</summary>
        public static OwnOutfit Picked(Settings s) => Find(All(s), s.str(PickKey));

        /// <summary>
        /// which of your own you wear, exactly as kept: the picked one first, so two that look alike stay apart; null for none
        /// </summary>
        public static OwnOutfit Worn(Settings s)
        {
            var all = All(s);
            var picked = Find(all, s.str(PickKey));
            return picked != null && IsWorn(s, picked) ? picked : all.Find(o => IsWorn(s, o));
        }

        public static bool IsWorn(Settings s, OwnOutfit o)
        {
            var on = s.Outfit;
            // the balaclava's colour counts only while there is one to show it
            object Piece(Outfit from, string k) => k == "face" ? SettingsRows.FaceOf(from)
                : k == "faceColor" && SettingsRows.FaceOf(from) != "custom" ? null
                : from[k] ?? Settings.OUTFIT_LOOK[k];
            return o.Colours.All(c => on.Str(c.Key) == c.Value) && PieceKeys.All(k => Equals(Piece(on, k), Piece(o.Pieces, k)));
        }

        // ---------------------------------------------------------------- keeping, wearing, changing

        /// <summary>what is worn, kept under a name made from its colours; null when there is no room for one more</summary>
        public static OwnOutfit Keep(Settings s)
        {
            var all = All(s);
            if (all.Count >= Max) return null;
            var o = Wearing(s);
            o.Name = Unique(ColourNames.Outfit(o.Colours["jacket"], o.Colours["pants"]), all.Select(k => k.Name));
            all.Add(o);
            Write(s, all);
            s[PickKey] = o.Name;
            return o;
        }

        static OwnOutfit Wearing(Settings s)
        {
            var o = new OwnOutfit { Lens = Lens(s.GoggleLens) };
            foreach (string k in ColourKeys)
                o.Colours[k] = Hsv.TryHex(s.Outfit.Str(k), out var hex) ? hex : "#ffffff";
            TakePieces(s.Outfit, o);
            return o;
        }

        public static bool Wear(Settings s, string name)
        {
            var o = Find(All(s), name);
            if (o == null) return false;
            PutOn(s, o);
            s[PickKey] = name;
            return true;
        }

        static void PutOn(Settings s, OwnOutfit o)
        {
            var next = s.Outfit.Copy();
            foreach (var c in o.Colours) next[c.Key] = c.Value;
            foreach (string k in PieceKeys)
                if (o.Pieces[k] is object piece) next[k] = piece;
                else next.Remove(k);
            s.Outfit = next;
            if (o.Lens != null) s.GoggleLens = o.Lens;
        }

        /// <summary>a preset was put on: the row reads as that preset, whichever of your own looks like it</summary>
        public static void Unpick(Settings s) => s.Remove(PickKey);

        /// <summary>the outfit takes what is worn now</summary>
        public static bool Update(Settings s, string name)
        {
            var all = All(s);
            int i = all.FindIndex(o => o.Name == name);
            if (i < 0) return false;
            all[i] = Wearing(s);
            all[i].Name = name;
            Write(s, all);
            s[PickKey] = name;
            return true;
        }

        /// <summary>the name it got (cut, cleaned, and numbered when taken), or null for a name with nothing in it</summary>
        public static string Rename(Settings s, string name, string to)
        {
            var all = All(s);
            var o = Find(all, name);
            to = CleanName(to);
            if (o == null || to == null) return null;
            o.Name = Unique(to, all.Where(k => k != o).Select(k => k.Name));
            Write(s, all);
            if (s.str(PickKey) == name) s[PickKey] = o.Name;
            return o.Name;
        }

        /// <summary>gone from the list; you keep wearing it</summary>
        public static bool Delete(Settings s, string name)
        {
            var all = All(s);
            if (all.RemoveAll(o => o.Name == name) == 0) return false;
            Write(s, all);
            if (s.str(PickKey) == name) Unpick(s);
            return true;
        }

        static void Write(Settings s, List<OwnOutfit> all) => s[ListKey] = new JArray(all.Select(Saved));

        static JObject Saved(OwnOutfit o)
        {
            var saved = new JObject { ["name"] = o.Name };
            foreach (var c in o.Colours) saved[c.Key] = c.Value;
            foreach (string k in o.Pieces.Names) saved[k] = new JValue(o.Pieces[k]);
            if (o.Lens != null) saved["lens"] = o.Lens;
            return saved;
        }

        // ---------------------------------------------------------------- names

        /// <summary>a name fit for a label: no control characters or markup, at most <see cref="MaxName"/> long; null when empty</summary>
        static string CleanName(string name)
        {
            string t = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return t.Length == 0 ? null : Cut(t, MaxName);
        }

        static string Cut(string t, int most)
        {
            if (t.Length <= most) return t;
            return t.Substring(0, char.IsHighSurrogate(t[most - 1]) ? most - 1 : most).TrimEnd();
        }

        /// <summary>the name, or the name and the first free number, when another outfit or a preset has it</summary>
        static string Unique(string name, IEnumerable<string> taken)
        {
            var all = new HashSet<string>(taken.Concat(Settings.OUTFIT_PRESETS.Keys), StringComparer.OrdinalIgnoreCase);
            string free = name;
            for (int n = 2; all.Contains(free); n++) free = $"{Cut(name, MaxName - 3)} {n}";
            return free;
        }

        // ---------------------------------------------------------------- recent colours

        /// <summary>the last colours kept from the wheel, the newest first</summary>
        public static List<string> Recent(Settings s) => (s[RecentKey] as JArray ?? new JArray())
            .Select(v => Hsv.TryHex(GameJson.Str(v), out var hex) ? hex : null).Where(h => h != null).Distinct().Take(MaxRecent).ToList();

        public static void AddRecent(Settings s, string hex) =>
            s[RecentKey] = new JArray(Recent(s).Prepend(hex).Distinct().Take(MaxRecent));
    }

    /// <summary>A colour in a word, for a name nobody has to type.</summary>
    public static class ColourNames
    {
        /// <summary>"Teal and black"; "All teal" for one colour</summary>
        public static string Outfit(string jacket, string pants)
        {
            string top = Of(jacket), bottom = Of(pants).ToLowerInvariant();
            return top.ToLowerInvariant() == bottom ? "All " + bottom : $"{top} and {bottom}";
        }

        public static string Of(string hex)
        {
            var c = Hsv.Of(hex);
            if (c.Val < 0.13) return "Black";
            if (c.Sat < 0.12) return c.Val > 0.85 ? "White" : c.Val > 0.35 ? "Grey" : "Charcoal";
            bool dark = c.Val < 0.55, soft = c.Sat < 0.6;
            if (c.Hue < 15 || c.Hue >= 345) return dark ? soft ? "Brown" : "Maroon" : soft ? "Pink" : "Red";
            if (c.Hue < 45) return dark ? "Brown" : soft ? "Tan" : "Orange";
            if (c.Hue < 66) return dark ? "Olive" : "Yellow";
            if (c.Hue < 90) return dark ? "Olive" : "Lime";
            if (c.Hue < 160) return "Green";
            if (c.Hue < 190) return "Teal";
            if (c.Hue < 210 && !dark) return "Sky";
            if (c.Hue < 255) return dark ? "Navy" : "Blue";
            return c.Hue < 290 ? "Purple" : dark ? "Plum" : "Pink";
        }
    }
}
