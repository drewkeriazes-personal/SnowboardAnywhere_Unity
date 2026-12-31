using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Every outfit as a tile, the presets and the player's own, used by Settings and the gear room. On a tile the rider
    /// tries it on; on anything else he has on what he really wears, which is what the buttons keep, save, rename (a
    /// keyboard's; the pad has the name made from the colours) and delete, on a second press.
    /// </summary>
    public sealed class OutfitSheet : SideSheet
    {
        readonly ScrollView _list = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden,
        };
        readonly VisualElement _grid, _edit;
        readonly TextField _name;
        readonly Button _keep, _update, _delete;
        readonly Label _note;
        readonly DoublePress _sure = new DoublePress();

        Settings _settings;
        OutfitTryOn _on;
        Action _tried, _closed;
        Action<bool> _changed;

        public OutfitSheet() : base("outfits")
        {
            _list.AddToClassList("list");
            _grid = SettingsScreen.Add(_list, "grid");
            panel.Add(_list);
            _note = SettingsScreen.Text(panel, "note", "");
            _keep = Act(panel, "outfit-keep", "KEEP WHAT YOU WEAR", KeepWorn);
            _edit = SettingsScreen.Add(panel, "edit");
            SettingsScreen.Text(_edit, "cap", "YOUR OUTFIT");
            _name = Box(_edit, "outfit-name", OwnOutfits.MaxName);
            var acts = SettingsScreen.Add(_edit, "acts");
            _update = Act(acts, "outfit-update", "SAVE CHANGES", Update);
            _delete = Act(acts, "outfit-delete", "", Delete);
            SettingsScreen.Add(panel, "spacer");
            var done = Act(SettingsScreen.Add(panel, "acts"), "outfits-done", "DONE", Close);
            done.AddToClassList("primary");
            Finish();

            nav.primary = Primary;
            nav.onIntent = Intend;
            nav.onFrame = (_, __) => { if (_sure.Expire(Time.realtimeSinceStartup)) LabelDelete(); };
            nav.onFocus = Focused;
            // the sheet opening, a tile added or the edit box coming up moves the focused tile, laid out only now
            _list.RegisterCallback<GeometryChangedEvent>(_ => ShowFocused());
            _grid.RegisterCallback<GeometryChangedEvent>(_ => ShowFocused());
        }

        /// <param name="tried">the settings hold another outfit, not saved, or the old one again: show it on the rider</param>
        /// <param name="changed">the list changed and wants saving; true when what the rider wears did too</param>
        public void Open(VisualElement over, bool covers, Settings settings, Action tried, Action<bool> changed, Action closed)
        {
            if (IsOpen) return;
            (_settings, _on, _tried, _changed, _closed) = (settings, new OutfitTryOn(settings), tried, changed, closed);
            _sure.Clear();
            Draw();
            Note(Worn == null && OwnOutfits.Picked(settings) == null ? "What you wear is not kept yet." : "");
            Show(over, covers, "Outfit", "Outfits");
        }

        IEnumerable<OutfitTileView> TileViews => _grid.Children().Cast<OutfitTileView>();

        /// <summary>the tile of an outfit by its Preset value, or null</summary>
        public VisualElement Tile(string value) => TileViews.FirstOrDefault(t => t.Value == value);

        VisualElement Worn => Tile((string)SettingsRows.ById(SettingsRows.Outfit).get(_settings));

        /// <summary>
        /// where the focus starts, never on a tile he is not wearing: an outfit changed since it was kept is likely open to
        /// save it, one never kept to keep it
        /// </summary>
        VisualElement Primary() => Worn ?? (OwnOutfits.Picked(_settings) != null ? _update : _keep);

        void Draw()
        {
            var tiles = OutfitTryOn.Tiles(_settings);
            while (_grid.childCount > tiles.Count) _grid.RemoveAt(_grid.childCount - 1);
            while (_grid.childCount < tiles.Count) _grid.Add(NewTile());
            foreach (var (view, tile) in TileViews.Zip(tiles, (v, t) => (v, t))) view.Fill(tile);

            var picked = OwnOutfits.Picked(_settings);
            _edit.style.display = picked != null ? DisplayStyle.Flex : DisplayStyle.None;
            _name.SetValueWithoutNotify(picked?.Name ?? "");
            bool kept = picked != null && OwnOutfits.IsWorn(_settings, picked);
            _keep.style.display = kept ? DisplayStyle.None : DisplayStyle.Flex;
            _update.style.display = picked != null && !kept ? DisplayStyle.Flex : DisplayStyle.None;
            LabelDelete();
        }

        OutfitTileView NewTile()
        {
            var tile = new OutfitTileView();
            tile.RegisterCallback<ClickEvent>(_ => Wear(tile));
            // a move, not an enter: a tile scrolled under a resting mouse must not take the focus from the keys
            tile.RegisterCallback<PointerMoveEvent>(_ => { if (MenuNav.typing == null) nav.Focus(tile, false); });
            return tile;
        }

        void Redraw(string value)
        {
            Draw();
            nav.Focus(Tile(value) ?? Primary());
        }

        void ShowFocused()
        {
            if (nav.focused is OutfitTileView t && t.parent == _grid) _list.ScrollTo(t);
        }

        void Note(string text) => _note.text = text;

        void LabelDelete() => _delete.text = _sure.Armed != null ? "DELETE FOR GOOD?" : "DELETE";

        // ---------------------------------------------------------------- trying

        void Focused(VisualElement e)
        {
            Type(e);
            bool was = _on.PutBack(); // first: the name typed is the worn outfit's
            if (e != _name) TakeName();
            if (e is OutfitTileView t) _on.Try(t.Value);
            if (was || _on.Trying)
            {
                _tried();
                Note(!_on.Trying ? "" : MenuNav.lastWasPad ? "Trying it on." : "Trying it on. Click or Enter wears it.");
            }
            if (e == _delete || _sure.Armed == null) return;
            _sure.Clear();
            LabelDelete();
        }

        /// <summary>what he really wears back on, and its name as typed, before anything reads or changes them</summary>
        void Settle()
        {
            if (_on.PutBack()) _tried();
            TakeName();
        }

        bool Intend(Intent i, bool down)
        {
            if (!down || i != Intent.select || nav.focused is Button) return false;
            if (nav.focused == _name) nav.Focus(Primary());
            else if (nav.focused is OutfitTileView t) Wear(t);
            return true;
        }

        // ---------------------------------------------------------------- what the buttons do

        public void KeepWorn()
        {
            Settle();
            if (OwnOutfits.Worn(_settings) is OwnOutfit had)
            {
                Note($"You have this one already: {had.Name}.");
                return;
            }
            var o = OwnOutfits.Keep(_settings);
            if (o == null)
            {
                Note($"{OwnOutfits.Max} of your own is all there is room for. Delete one first.");
                return;
            }
            _changed(false);
            Redraw(SettingsRows.OwnValue(o.Name));
            Note($"Kept as {o.Name}.");
            if (MenuNav.lastWasPad) return;
            nav.Focus(_name); // a keyboard can type its own name over the suggested one
            _name.SelectAll();
        }

        void Wear(OutfitTileView tile)
        {
            Settle(); // the name typed may be this tile's
            string value = tile.Value;
            _on.Wear(value);
            _changed(true);
            Redraw(value);
            Note("");
        }

        void Update()
        {
            Settle();
            string name = OwnOutfits.Picked(_settings)?.Name;
            if (!OwnOutfits.Update(_settings, name)) return;
            _changed(false);
            Redraw(SettingsRows.OwnValue(name));
            Note($"{name} is now what you wear.");
        }

        void Delete()
        {
            Settle();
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

        /// <summary>
        /// the name as typed onto the picked outfit, when it was changed; an empty one is put back. Never while a tile is
        /// tried on: the picked outfit is then the tile's
        /// </summary>
        void TakeName()
        {
            var o = OwnOutfits.Picked(_settings);
            if (o == null || _name.value == o.Name) return;
            string now = OwnOutfits.Rename(_settings, o.Name, _name.value);
            _name.SetValueWithoutNotify(now ?? o.Name);
            if (now == null) return;
            Draw();
            _changed(false);
        }

        // ---------------------------------------------------------------- out

        protected override void Back() => Close();

        /// <summary>shut: a tile only tried on comes off, a name still being typed is taken; nothing when it is not open</summary>
        public void Close()
        {
            if (!IsOpen) return;
            Settle();
            Hide();
            _closed();
        }

        protected override (string what, string label)[] HintList => new[] { ("move", "Try on"), ("select", "Wear"), ("back", "Done") };
    }
}
