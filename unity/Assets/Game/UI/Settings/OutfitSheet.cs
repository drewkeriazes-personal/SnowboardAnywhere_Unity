using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The player's own outfits, used by Settings and the gear room: keep what is worn, wear one, save changes to it, rename
    /// it (a keyboard's; the pad has the name made from the colours) and delete it on a second press.
    /// </summary>
    public sealed class OutfitSheet : SideSheet
    {
        static readonly string[] ChipOrder = { "helmet", "jacket", "gloves", "pants", "board" };

        readonly ScrollView _list = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden };
        readonly VisualElement _edit;
        readonly TextField _name;
        readonly Button _keep, _update, _delete;
        readonly Label _note;
        readonly DoublePress _sure = new DoublePress();

        Settings _settings;
        Action<bool> _changed;
        Action _closed;

        public OutfitSheet() : base("outfits")
        {
            _keep = Act(panel, "outfit-keep", "KEEP WHAT YOU WEAR", KeepWorn);
            _note = SettingsScreen.Text(panel, "note", "");
            _list.AddToClassList("list");
            panel.Add(_list);
            _edit = SettingsScreen.Add(panel, "edit");
            SettingsScreen.Text(_edit, "cap", "NAME");
            _name = Box(_edit, "outfit-name", OwnOutfits.MaxName);
            _update = Act(_edit, "outfit-update", "SAVE CHANGES", Update);
            _delete = Act(_edit, "outfit-delete", "", Delete);
            SettingsScreen.Add(panel, "spacer");
            var done = Act(SettingsScreen.Add(panel, "acts"), "outfits-done", "DONE", Close);
            done.AddToClassList("primary");
            Finish();

            nav.primary = () => _list.Query(className: "own").Where(e => e.ClassListContains("on")).First() ?? _keep;
            nav.onIntent = Intend;
            nav.onFrame = (_, __) => { if (_sure.Expire(Time.realtimeSinceStartup)) LabelDelete(); };
            nav.onFocus = e =>
            {
                Type(e);
                if (e != _name) TakeName();
                if (e == _delete || _sure.Armed == null) return;
                _sure.Clear();
                LabelDelete();
            };
        }

        /// <param name="changed">the list changed and wants saving; true when what the rider wears did too</param>
        public void Open(VisualElement over, bool covers, Settings settings, Action<bool> changed, Action closed)
        {
            if (IsOpen) return;
            (_settings, _changed, _closed) = (settings, changed, closed);
            _sure.Clear();
            Draw();
            Note(OwnOutfits.All(settings).Count == 0 ? "None yet. Dress the rider the way you like, then keep it here." : "");
            Show(over, covers, "Outfit", "My outfits");
        }

        void Draw()
        {
            var picked = OwnOutfits.Picked(_settings);
            string worn = OwnOutfits.Worn(_settings)?.Name;
            _list.Clear();
            foreach (var o in OwnOutfits.All(_settings))
            {
                var row = SettingsScreen.Add(_list, "own");
                row.AddToClassList("nav");
                row.userData = o.Name;
                row.EnableInClassList("on", o.Name == (picked?.Name ?? worn));
                SettingsScreen.Text(row, "lbl", o.Name);
                SettingsScreen.Text(row, "worn", o.Name == worn ? "WORN" : o.Name == picked?.Name ? "CHANGED" : "");
                foreach (string k in ChipOrder) SettingsScreen.Add(row, "chip").style.backgroundColor = Colour(o.Colours[k]);
                row.RegisterCallback<ClickEvent>(_ => Wear(row));
            }
            _edit.style.display = picked != null ? DisplayStyle.Flex : DisplayStyle.None;
            _name.SetValueWithoutNotify(picked?.Name ?? "");
            _update.style.display = picked != null && !OwnOutfits.IsWorn(_settings, picked) ? DisplayStyle.Flex : DisplayStyle.None;
            LabelDelete();
        }

        void Redraw(string focus)
        {
            Draw();
            nav.Focus(_list.Query(className: "own").Where(e => (string)e.userData == focus).First() ?? _keep);
        }

        void Note(string text) => _note.text = text;

        void LabelDelete() => _delete.text = _sure.Armed != null ? "PRESS AGAIN TO DELETE" : "DELETE";

        bool Intend(Intent i, bool down)
        {
            if (!down || i != Intent.select || nav.focused is Button) return false;
            if (nav.focused == _name) nav.Focus(_list.Query(className: "own").Where(e => e.ClassListContains("on")).First());
            else if (nav.focused != null) Wear(nav.focused);
            return true;
        }

        // ---------------------------------------------------------------- what the buttons do

        public void KeepWorn()
        {
            TakeName();
            if (OwnOutfits.Worn(_settings) is OwnOutfit had)
            {
                Note($"You have this one already: {had.Name}.");
                return;
            }
            var o = OwnOutfits.Keep(_settings);
            if (o == null)
            {
                Note($"{OwnOutfits.Max} is all there is room for. Delete one first.");
                return;
            }
            _changed(false);
            Redraw(o.Name);
            Note($"Kept as {o.Name}.");
            if (MenuNav.lastWasPad) return;
            nav.Focus(_name); // a keyboard can type its own name over the suggested one
            _name.SelectAll();
        }

        void Wear(VisualElement row)
        {
            TakeName(); // it may be this row's
            string name = (string)row.userData;
            if (!OwnOutfits.Wear(_settings, name)) return;
            _changed(true);
            Redraw(name);
            Note("");
        }

        void Update()
        {
            TakeName();
            string name = OwnOutfits.Picked(_settings)?.Name;
            if (!OwnOutfits.Update(_settings, name)) return;
            _changed(false);
            Redraw(name);
            Note($"{name} is now what you wear.");
        }

        void Delete()
        {
            string name = OwnOutfits.Picked(_settings)?.Name;
            if (name == null) return;
            if (!_sure.Press(name, Time.realtimeSinceStartup))
            {
                LabelDelete();
                return;
            }
            OwnOutfits.Delete(_settings, name);
            _changed(false);
            Redraw(null);
            Note($"{name} is deleted. You are still wearing it.");
        }

        /// <summary>the name as typed onto the picked outfit, when it was changed; an empty one is put back</summary>
        void TakeName()
        {
            var o = OwnOutfits.Picked(_settings);
            if (o == null || _name.value == o.Name) return;
            string now = OwnOutfits.Rename(_settings, o.Name, _name.value);
            _name.SetValueWithoutNotify(now ?? o.Name);
            if (now == null) return;
            var row = _list.Query(className: "own").Where(e => (string)e.userData == o.Name).First();
            row.userData = now;
            row.Q<Label>(className: "lbl").text = now;
            _changed(false);
        }

        // ---------------------------------------------------------------- out

        protected override void Back() => Close();

        /// <summary>shut, a name still being typed taken; nothing when it is not open</summary>
        public void Close()
        {
            if (!IsOpen) return;
            TakeName();
            Hide();
            _closed();
        }

        protected override (string what, string label)[] HintList => new[] { ("move", "Move"), ("select", "Wear / press"), ("back", "Done") };
    }
}
