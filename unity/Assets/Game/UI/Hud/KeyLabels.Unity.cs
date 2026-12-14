using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary><see cref="KeyLabels"/> on the menus' pad state (<see cref="MenuNav"/> reads the Input System).</summary>
    public sealed partial class KeyLabels
    {
        public KeyLabels(Settings settings, Func<string, string> mark) : this(settings, mark, MenuPad.Instance) { }

        sealed class MenuPad : IPadGlyphs
        {
            public static readonly MenuPad Instance = new MenuPad();

            public bool InUse => MenuNav.lastWasPad;

            // the pad kind is read per glyph: a pad swapped mid-ride relabels at once
            public string Glyph(int button) => MenuNav.PadGlyph(MenuNav.padKind, button);
        }
    }
}
