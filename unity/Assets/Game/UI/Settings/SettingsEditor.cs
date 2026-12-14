using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What a change on the settings screen did</summary>
    public enum EditResult
    {
        /// <summary>the row has no setter: nothing changed</summary>
        None,
        /// <summary>the value lives outside the settings (the launcher): set, not saved</summary>
        Outside,
        /// <summary>a held graphics row: the draft changed, waiting for Apply</summary>
        Held,
        /// <summary>the live settings changed: save and pass the row's `what` on</summary>
        Saved,
    }

    /// <summary>
    /// The settings screen's rules, apart from its drawing: the live settings and the draft the held graphics rows edit
    /// until Apply, the per-category and full resets, search and the category order. Port of the rules in
    /// game/src/ui/SettingsOverlay.ts; the screen (SettingsScreen.cs) saves and redraws after each call.
    /// </summary>
    public sealed class SettingsEditor
    {
        /// <summary>the categories with no per-category reset</summary>
        static readonly HashSet<string> NoReset = new HashSet<string> { "credits", "launcher" };

        public Settings Live { get; }
        /// <summary>a copy of the live settings the held graphics rows read and write</summary>
        public Settings Draft { get; private set; }

        public SettingsEditor(Settings live)
        {
            Live = live;
            Draft = live.Copy();
        }

        /// <summary>the settings a row reads and writes: the draft for a held graphics row, else the live settings</summary>
        public Settings Source(Row r) => r.held ? Draft : Live;

        /// <summary>the held fields changed in the draft and not applied yet</summary>
        public List<string> Pending() => SettingsRows.HELD_FIELDS.Where(f => !Equals(Draft[f], Live[f])).ToList();

        /// <summary>a held row whose draft value differs from the applied one (it shows Pending)</summary>
        public bool IsPending(Row r) => r.held && SettingsRows.Str(r.get(Draft)) != SettingsRows.Str(r.get(Live));

        public EditResult Change(Row r, object v)
        {
            if (r.set == null) return EditResult.None;
            if (r.external) { r.set(Live, v); return EditResult.Outside; }
            if (r.held) { r.set(Draft, v); return EditResult.Held; }
            r.set(Live, v);
            return EditResult.Saved;
        }

        /// <summary>the held fields from the draft into the live settings; false with none waiting</summary>
        public bool ApplyDraft()
        {
            if (Pending().Count == 0) return false;
            foreach (var f in SettingsRows.HELD_FIELDS) Live[f] = Draft[f];
            return true;
        }

        /// <summary>the draft back to the live settings: a Discard, or after Apply has gone live</summary>
        public void ResetDraft() => Draft = Live.Copy();

        /// <summary>Settings > Controls > Reset keys; returns the `what` to pass on</summary>
        public string ResetKeys()
        {
            Live["keys"] = Settings.MigrateKeys(null).keys;
            Live["keysNote"] = false;
            return "keys";
        }

        /// <summary>Settings > Controller > Reset buttons; returns the `what` to pass on</summary>
        public string ResetPadKeys()
        {
            Live["padKeys"] = Settings.MigratePadKeys(null);
            return "padKeys";
        }

        /// <summary>
        /// "all" or one category back to the defaults; returns the `what`s to pass on. The held graphics rows reset in the
        /// draft and wait for Apply like any other change to them. A category's reset keeps the goggle lens, which the Rider
        /// outfit preset carries but is Camera's setting; Controls' also resets the keys and the controller buttons.
        /// </summary>
        public string[] Reset(string what)
        {
            var d = Settings.Defaults();
            if (what == "all")
            {
                var applied = SettingsRows.HELD_FIELDS.ToDictionary(f => f, f => Live[f]);
                foreach (var kv in d.v) Live[kv.Key] = kv.Value;
                foreach (var f in SettingsRows.HELD_FIELDS) { Draft[f] = Live[f]; Live[f] = applied[f]; }
                return new[] { "reset", "clouds" };
            }
            var whats = new List<string>();
            var lens = Live["goggleLens"];
            foreach (var r in SettingsRows.RowsOf(what))
            {
                if (r.set == null || r.external) continue;
                r.set(Source(r), r.get(d));
                if (!r.held) whats.Add(r.What);
            }
            if (what == "rider") Live["goggleLens"] = lens;
            if (what == "controls")
            {
                Live["keys"] = d["keys"];
                Live["padKeys"] = d["padKeys"];
                Live["keysNote"] = false;
                whats.Add("keys");
                whats.Add("padKeys");
            }
            return whats.ToArray();
        }

        /// <summary>a category with a Reset button (and the R / Square reset)</summary>
        public static bool CanReset(string cat) => !NoReset.Contains(cat);

        /// <summary>a category's reset button and hint: "Reset camera", or the second-press prompt while armed</summary>
        public static string ResetLabel(string cat, bool armed) =>
            armed ? "Press again to reset" : $"Reset {SettingsRows.CatLabel(cat).ToLowerInvariant()}";

        /// <summary>Graphics > Apply's status: how many held changes wait</summary>
        public static string ApplyStatus(int pending) =>
            pending > 0 ? $"{pending} {(pending == 1 ? "change" : "changes")} waiting" : "Nothing to apply";

        /// <summary>the shown category <paramref name="d"/> steps from <paramref name="cat"/>, round past either end</summary>
        public static string NextCategory(string cat, int d)
        {
            var shown = SettingsRows.CATEGORIES.Where(c => !SettingsRows.CatHidden(c.id)).Select(c => c.id).ToList();
            int i = shown.IndexOf(cat);
            return shown[((i + d) % shown.Count + shown.Count) % shown.Count];
        }

        /// <summary>a search box's text as the lower-case words every match must contain</summary>
        public static string[] SearchWords(string query) =>
            query.Trim().ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>true when the text holds every word (no words: everything matches)</summary>
        public static bool Matches(string text, string[] words) => words.All(text.Contains);

        /// <summary>what search reads of a row: its label and description, lower case</summary>
        public static string SearchText(Row r, Settings s) => $"{r.label} {r.desc(s)}".ToLowerInvariant();
    }
}
