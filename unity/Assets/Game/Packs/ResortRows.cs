using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>what a row does when picked: ride the pack, download it, nothing (a format this game can't read, a build
    /// under way), or start its build</summary>
    public enum RowAct { load, get, none, build }

    public sealed class Row
    {
        public string slug, name, note;
        public RowAct act;
        /// <summary>the resort being ridden</summary>
        public bool on, preview, fav;
        /// <summary>a resort to build: its place and size ("" when only its slug is known); null on every other row</summary>
        public string detail;
        /// <summary>how the resort's build is going; null when it has none</summary>
        public RowBuild build;
        public Row With(bool fav) { var r = (Row)MemberwiseClone(); r.fav = fav; return r; }
        public Row With(RowBuild build) { var r = (Row)MemberwiseClone(); r.build = build; return r; }
    }

    /// <summary>
    /// FEAT-457 (U-74): the TS resort picker's list (ui/ResortPicker.ts rows, staleNote, favoritesFirst, nameMatches) as
    /// pure functions. The packs on disk first, each with "here now", "Update (size)" (a catalog download with a newer
    /// release, or an older format), "needs rebuild" / "needs a newer game" (built here in a format the game does not
    /// read, so no Load: the reader refuses it) or BUG-175's stale note; then the catalog's resorts not on disk:
    /// "Download (size)", or "needs rebuild" / "needs a newer game" for another format.
    /// </summary>
    public static class ResortRows
    {
        /// <summary>FEAT-302: the save key of the starred slugs (a JSON array), as TS localStorage</summary>
        public const string FAVORITES_KEY = "favoriteResorts";

        public static string Mb(long b) => $"{Math.Max(1, (long)Math.Round(b / 1e6))} MB";

        public static List<Row> Rows(string current, IReadOnlyDictionary<string, LocalPack> local, Catalog catalog, PackFormats formats)
        {
            var cat = catalog?.resorts ?? new List<CatalogEntry>();
            var rows = new List<Row>();
            // TS resortsFromIndex: by name, the synthetic mountain last
            foreach (var l in local.Values.OrderBy(l => l.slug == "synth").ThenBy(l => l.name, StringComparer.CurrentCultureIgnoreCase))
            {
                var c = Catalog.Newest(cat.Where(e => e.slug == l.slug), formats);
                string stale = StaleNote(l, c, formats);
                var r = new Row { slug = l.slug, name = l.name, on = l.slug == current, preview = l.status == "preview", act = RowAct.load, note = stale };
                if (r.on) r.note = stale != "" ? $"here now. {stale}" : "here now";
                // BUG-106: a catalog download (it has a version) is replaced on its own, also from an older format;
                // a pack built here is not, so an old one says needs rebuild
                else if (l.version != null && c != null && (!formats.Reads(l.formatVersion) || c.pack.version > l.version))
                {
                    r.note = $"Update ({Mb(c.pack.bytes)})";
                    r.act = RowAct.get;
                }
                else if (!formats.Reads(l.formatVersion))
                {
                    r.note = OtherFormat(l.formatVersion, formats);
                    r.act = RowAct.none;
                }
                rows.Add(r);
            }
            foreach (var c in cat)
            {
                if (c.pack == null || local.ContainsKey(c.slug)) continue;
                int f = c.pack.formatVersion;
                rows.Add(new Row
                {
                    slug = c.slug, name = c.name, preview = c.status == "preview", act = formats.Reads(f) ? RowAct.get : RowAct.none,
                    note = formats.Reads(f) ? $"Download ({Mb(c.pack.bytes)})" : OtherFormat(f, formats),
                });
            }
            return rows;
        }

        static string OtherFormat(int format, PackFormats formats) => format < formats.Lowest ? "needs rebuild" : "needs a newer game";

        static readonly string[] MONTHS = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        static readonly Regex STAMP = new Regex(@"^\d{8}T\d{6}Z");
        static string Stamp(string b) => b != null && STAMP.Match(b) is var m && m.Success ? m.Value : "";
        static string Day(string s) => $"{MONTHS[int.Parse(s.Substring(4, 2)) - 1]} {int.Parse(s.Substring(6, 2))}";

        /// <summary>
        /// BUG-175: a pack built or copied in here (no version) older than the published one at this game's format:
        /// "Local Vail build from Nov 17; v9 from Nov 21 is published". "" otherwise.
        /// </summary>
        public static string StaleNote(LocalPack l, CatalogEntry c, PackFormats formats, string name = "")
        {
            if (l == null || l.version != null || c?.pack == null || !formats.Reads(c.pack.formatVersion)) return "";
            string mine = Stamp(l.build), pub = Stamp(c.pack.build);
            if (mine == "" || pub == "" || string.CompareOrdinal(pub, mine) <= 0) return "";
            return $"Local {(name != "" ? name + " " : "")}{(l.copy ? "copy" : "build")} from {Day(mine)}; v{c.pack.version} from {Day(pub)} is published";
        }

        public static HashSet<string> Favorites(ISaveStore store)
        {
            try
            {
                return Json.Parse(store?.getItem(FAVORITES_KEY) ?? "[]") is List<object> a ? new HashSet<string>(a.OfType<string>()) : new HashSet<string>();
            }
            catch (FormatException) { return new HashSet<string>(); }
        }

        /// <summary>star or unstar; true when it is a favorite now</summary>
        public static bool ToggleFavorite(ISaveStore store, string slug)
        {
            var f = Favorites(store);
            bool on = !f.Remove(slug);
            if (on) f.Add(slug);
            store.setItem(FAVORITES_KEY, JsonText.Arr(f.Select(JsonText.Quote)));
            return on;
        }

        /// <summary>the favorites first (in list order, marked fav), then the rest</summary>
        public static List<Row> FavoritesFirst(List<Row> rows, ICollection<string> favs) =>
            rows.Where(r => favs.Contains(r.slug)).Select(r => r.With(true)).Concat(rows.Where(r => !favs.Contains(r.slug))).ToList();

        /// <summary>lower case, no accents: "Sölden" finds "solden"</summary>
        static string Fold(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormKD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        /// <summary>every word of the query is in the name (or the slug)</summary>
        public static bool NameMatches(string query, string name, string slug = "")
        {
            string hay = $"{Fold(name)} {slug}";
            return Regex.Split(Fold(query), "[^a-z0-9]+").Where(w => w != "").All(hay.Contains);
        }
    }
}
