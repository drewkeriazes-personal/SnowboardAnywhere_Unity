using System;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The settings' keys and buttons as a hint or prompt reads them, with the pad's glyphs after pad input
    /// (<see cref="MenuNav.lastWasPad"/>). <c>mark</c> styles a key: the prompt's gold keycap, or none for the corner
    /// hints. Port of game/src/ui/KeyLabels.ts.
    /// </summary>
    public sealed class KeyLabels : IKeyLabels
    {
        readonly Settings _settings;
        readonly Func<string, string> _mark;

        public KeyLabels(Settings settings, Func<string, string> mark)
        {
            _settings = settings;
            _mark = mark;
        }

        static bool UsingPad => MenuNav.lastWasPad;

        public string PadKey(string action) => UsingPad
            ? string.Join(" / ", _settings.padKeys(action).Select(b => MenuNav.PadGlyph(MenuNav.padKind, b)))
            : "";

        public string Keys(string action) => _settings.KeysOf(action);

        public string K(string action) => PadKey(action) is var p && p.Length > 0 ? _mark(p) : _mark(Keys(action));

        public string K1(string action) => Settings.KeyName(_settings.keys(action).FirstOrDefault() ?? "");

        public string Pg(int button) => _mark(MenuNav.PadGlyph(MenuNav.padKind, button));

        public string Stick(char side) => _mark(side == 'L' ? "L stick" : "R stick");

        /// <summary>the free look: the right stick on a pad, else its keys (Alt with none bound)</summary>
        public string Look() => UsingPad ? Stick('R') : _mark(Keys("look") is var k && k.Length > 0 ? k : "Alt");
    }
}
