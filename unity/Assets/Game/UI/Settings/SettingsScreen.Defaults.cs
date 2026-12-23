using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The settings screen's defaults: the line under every row and key saying its default, putting one back (a click on the
    /// line, Delete or R3), the Changed list, and the double press resets.
    /// </summary>
    public sealed partial class SettingsScreen
    {
        /// <summary>only the settings that differ from their defaults are listed</summary>
        bool changedOnly;

        /// <summary>a search or the Changed list spans the pages, instead of one category's page</summary>
        bool Filtering => changedOnly || search.value != "";

        void ToggleChanged()
        {
            changedOnly = !changedOnly;
            resetArm.Clear(); ArmLabels();
            ApplySearch();
            screen.Refresh();
        }

        static void DefaultBtn(VisualElement parent, Action putBack) => Btn(parent, "dflt", "", putBack);

        /// <summary>the default line of a row or key row; at its default a click falls through to the row</summary>
        static void FillDefault(VisualElement row, bool changed, string line)
        {
            row.EnableInClassList("changed", changed);
            var b = row.Q<Button>(className: "dflt");
            b.text = line;
            b.pickingMode = changed ? PickingMode.Position : PickingMode.Ignore;
        }

        bool CanPutBack(VisualElement f) => f?.userData is Row r ? editor.IsChanged(r)
            : f?.userData is Slot slot && editor.IsSlotChanged(slot.action, slot.pad);

        void PutBackFocused()
        {
            var f = screen.focused;
            if (!CanPutBack(f)) return;
            if (f.userData is Slot slot) PutBackSlot(slot);
            // while a colour's hex field has the keys, Delete edits its text
            else if (!(f.focusController?.focusedElement is TextField t && f.Contains(t))) PutBack((Row)f.userData);
        }

        void PutBack(Row r)
        {
            Took(r, editor.PutBack(r));
            Relist();
        }

        void PutBackSlot(Slot slot)
        {
            Commit(editor.PutBackSlot(slot.action, slot.pad));
            DrawSlots();
            screen.Focus(SlotButton(slot), false);
            Relist();
        }

        /// <summary>
        /// the Changed list without what was just put back. An edit leaves it alone, so a slider stepped past its default stays
        /// under the focus.
        /// </summary>
        void Relist()
        {
            if (!changedOnly) return;
            ApplySearch();
            screen.Refresh();
        }

        // ---------------------------------------------------------------- reset

        /// <summary>the first press arms, a second within 3 s resets</summary>
        void AskReset(string what)
        {
            if (resetArm.Press(what, Time.realtimeSinceStartup)) { Commit(editor.Reset(what)); DrawSlots(); }
            ArmLabels(); Hints();
        }

        void ArmLabels()
        {
            el.Query<Button>(className: "reset-cat").ForEach(b =>
            {
                string c = ((string)b.userData).Substring(6);
                bool on = resetArm.Armed == c;
                b.EnableInClassList("armed", on);
                b.text = SettingsEditor.ResetLabel(c, on);
            });
            var all = el.Q<Button>("reset-all");
            all.EnableInClassList("armed", resetArm.Armed == "all");
            all.text = resetArm.Armed == "all" ? "Press again" : "Reset all";
        }
    }
}
