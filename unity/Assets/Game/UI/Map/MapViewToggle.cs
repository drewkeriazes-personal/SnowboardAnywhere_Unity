using System;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// The button that switches the map between the 2D map and the 3D mountain view, top right over both: the accent fill,
    /// and once a pad is in use a chip with its Triangle / Y glyph, the button that switches them (<see cref="MapScreen"/>).
    /// </summary>
    public sealed class MapViewToggle
    {
        /// <summary>the standard mapping's Triangle / Y</summary>
        const int PadNorth = 3;

        public Button El { get; }
        /// <summary>the pad glyph chip; hidden on the keyboard and mouse</summary>
        public Label Glyph { get; }

        public MapViewToggle(string name, string text, Action pressed)
        {
            El = new Button(pressed) { name = name };
            El.AddToClassList("map-view-toggle");
            Glyph = new Label { pickingMode = PickingMode.Ignore };
            Glyph.AddToClassList("map-view-key");
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            El.Add(Glyph);
            El.Add(label);
            Refresh();
        }

        /// <summary>once a frame while shown: the glyph follows the last input and the connected pad's kind</summary>
        public void Refresh()
        {
            bool pad = MenuNav.lastWasPad;
            Glyph.style.display = pad ? DisplayStyle.Flex : DisplayStyle.None;
            if (pad) Glyph.text = MenuNav.PadGlyph(MenuNav.padKind, PadNorth);
        }
    }
}
