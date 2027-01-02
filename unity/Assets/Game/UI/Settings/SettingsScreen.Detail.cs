using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What the settings screen says about the focused element: the panel on the right and the hint bar below.</summary>
    public sealed partial class SettingsScreen
    {
        void ShowDetail(VisualElement f)
        {
            if (detail == null) return;
            detail.Clear();
            var rowE = f;
            while (rowE != null && !(rowE.userData is Row)) rowE = rowE.parent;
            if (rowE?.userData is Row r)
            {
                var src = editor.Source(r);
                string keyLabel = f.ClassListContains("key") ? f.parent.parent.Q<Label>(className: "lbl")?.text : null;
                Text(detail, "eyebrow", SettingsRows.HomeOf(r).ToUpperInvariant());
                Text(detail, "h3", (keyLabel ?? r.label).ToUpperInvariant());
                Text(detail, "p", r.desc(src));
                if (r.id == "outfit.boardArt") ShowBoard(src);
                if (rowE.Q<Label>(className: "sdesc") is Label sdesc) sdesc.text = r.desc(src);
                var note = editor.Overridden(r, RunOptions.Current);
                if (note != null) Text(detail, "note", note);
                if (rowE.ClassListContains("pending")) Text(detail, "note", "Waiting for Apply (Graphics > Apply).");
                if (r.cost != null) { Text(detail, "b", "COST"); Text(detail, "p", r.cost); }
                var pl = SettingsRows.PresetLine(r, src);
                if (pl != null) { Text(detail, "b", "PRESETS"); Text(detail, "p", pl); }
                if (Waiting.TryGetValue(r.id, out var card)) Text(detail, "note", $"Saved. The Unity version does not use it yet ({card}).");
                if (NotNeeded.TryGetValue(r.id, out var why)) Text(detail, "note", $"Saved, but not needed here: {why}");
                if (r.id == "keys" || r.id == "padkeys") Text(detail, "note", "The Unity ride uses steer, tuck, brake, jump, grab, the presses, skate and restart so far; the rest are saved for their cards.");
            }
            else if (f?.userData is string c && c.StartsWith("reset:"))
            {
                Text(detail, "h3", $"RESET {SettingsRows.CatLabel(c.Substring(6)).ToUpperInvariant()}");
                Text(detail, "p", c.EndsWith(SettingsRows.Flags)
                    ? "Puts every feature on this page back to its default, here and in its own category. Press twice."
                    : "Puts every setting in this category back to its default. Press twice.");
            }
            else if (f?.userData is string cc)
            {
                Text(detail, "eyebrow", "CATEGORY");
                Text(detail, "h3", SettingsRows.CatLabel(cc).ToUpperInvariant());
                Text(detail, "p", cc == SettingsRows.Flags
                    ? "The features you can switch on and off, in one place. Each also lives in its own category, with the same value."
                    : string.Join(", ", SettingsRows.SectionsOf(cc).Select(x => x.title)) + ".");
            }
            else if (f?.name == "reset-all") { Text(detail, "h3", "RESET ALL"); Text(detail, "p", "Puts every setting back to its default, keys and controller buttons included. Press twice."); }
            else if (f == changedB)
            {
                Text(detail, "h3", "CHANGED");
                Text(detail, "p", "Lists only the settings that differ from their defaults.");
            }
            else if (f == search) { Text(detail, "h3", "SEARCH"); Text(detail, "p", "Type to find a setting in any category by its name or description."); }
            detail.style.display = detail.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void ShowBoard(Settings src)
        {
            var card = new BoardCard();
            card.Show(src);
            detail.Add(card.Root);
        }

        void Hints()
        {
            if (screen == null) return;
            var h = new List<(string, string)> { ("select", "Select"), ("adjust", "Change"), ("cat", "Category") };
            if (o?.overGame == true) h.Add(("peek", "Hold to peek"));
            if (CanPutBack(screen.focused)) h.Add(("putback", "Put back"));
            if (!Filtering && SettingsEditor.CanReset(cat)) h.Add(("reset", SettingsEditor.ResetLabel(cat, resetArm.Armed == cat)));
            h.Add(("back", changedOnly ? "Show all" : search.value != "" ? "Clear search" : "Back"));
            MenuNav.Hints(hintBar, h.ToArray());
            cathint.Clear();
            bool pad = MenuNav.lastWasPad;
            foreach (var k in pad ? new[] { MenuNav.PadGlyph(MenuNav.padKind, 4), MenuNav.PadGlyph(MenuNav.padKind, 5) } : new[] { "Q", "E" }) Text(cathint, "kbd", k);
        }
    }
}
