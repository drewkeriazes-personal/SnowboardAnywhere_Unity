using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// A tile of the outfit grid: a small rider in the outfit's colours, its name and whether it is worn. The element takes
    /// the pointer and the focus whole, its gaps included, so a sweep over the grid never falls between two tiles.
    /// </summary>
    sealed class OutfitTileView : VisualElement
    {
        /// <summary>the goggles of an outfit on Auto</summary>
        static readonly Color AnyLens = new Color32(0x8a, 0x93, 0xa0, 0xff);

        readonly VisualElement _helmet, _goggles, _jacket, _gloveL, _gloveR, _legL, _legR, _board;
        readonly Label _name, _tag;

        /// <summary>the Preset row's value for the outfit shown</summary>
        public string Value { get; private set; }

        public OutfitTileView()
        {
            AddToClassList("tile");
            AddToClassList("nav");
            var card = SettingsScreen.Add(this, "card");
            _helmet = SettingsScreen.Add(card, "helmet");
            _goggles = SettingsScreen.Add(_helmet, "goggles");
            var top = SettingsScreen.Add(card, "top");
            _gloveL = SettingsScreen.Add(top, "glove");
            _jacket = SettingsScreen.Add(top, "jacket");
            _gloveR = SettingsScreen.Add(top, "glove");
            var legs = SettingsScreen.Add(card, "legs");
            _legL = SettingsScreen.Add(legs, "leg");
            _legR = SettingsScreen.Add(legs, "leg");
            _board = SettingsScreen.Add(card, "board");
            _name = SettingsScreen.Text(card, "lbl", "");
            _tag = SettingsScreen.Text(card, "tag", "");
            this.Query().ForEach(e => { if (e != this) e.pickingMode = PickingMode.Ignore; });
        }

        public void Fill(OutfitTile t)
        {
            Value = t.Value;
            _helmet.style.backgroundColor = SideSheet.Colour(t.Helmet);
            _goggles.style.backgroundColor = t.Goggles == null ? AnyLens : SideSheet.Colour(t.Goggles);
            _jacket.style.backgroundColor = SideSheet.Colour(t.Jacket);
            _gloveL.style.backgroundColor = _gloveR.style.backgroundColor = SideSheet.Colour(t.Gloves);
            _legL.style.backgroundColor = _legR.style.backgroundColor = SideSheet.Colour(t.Pants);
            _board.style.backgroundColor = SideSheet.Colour(t.Board);
            _name.text = t.Name;
            _tag.text = t.Worn ? "WORN" : t.Changed ? "CHANGED" : "";
            _tag.style.display = _tag.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
            EnableInClassList("on", t.Worn || t.Changed);
        }
    }
}
