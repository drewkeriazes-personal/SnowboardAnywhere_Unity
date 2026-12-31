using System;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The controller as the key labels read it: whether it gave the last input, and its button glyphs.</summary>
    public interface IPadGlyphs
    {
        bool InUse { get; }
        /// <summary>one button (the standard mapping's index) as the connected pad labels it</summary>
        string Glyph(int button);
    }

    /// <summary>
    /// The settings' keys and buttons as a hint or prompt reads them, with the pad's glyphs after pad input
    /// (<see cref="IPadGlyphs.InUse"/>). <c>mark</c> styles a key: the prompt's gold keycap, or none for the corner
    /// hints. Port of game/src/ui/KeyLabels.ts.
    /// </summary>
    public sealed partial class KeyLabels : IKeyLabels
    {
        readonly Settings _settings;
        readonly Func<string, string> _mark;
        readonly IPadGlyphs _pad;

        public KeyLabels(Settings settings, Func<string, string> mark, IPadGlyphs pad)
        {
            _settings = settings;
            _mark = mark;
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
        }

        bool UsingPad => _pad.InUse;

        public string PadKey(string action) => UsingPad
            ? string.Join(" / ", _settings.padKeys(action).Select(_pad.Glyph))
            : "";

        public string Keys(string action) => _settings.KeysOf(action);

        public string K(string action) => PadKey(action) is var p && p.Length > 0 ? _mark(p) : _mark(Keys(action));

        /// <summary>the action's buttons on a pad in use, else its keys, "" with none bound there: never the other device's</summary>
        public string InHand(string action) => _mark(UsingPad ? PadKey(action) : Keys(action));

        public string K1(string action) => Settings.KeyName(_settings.keys(action).FirstOrDefault() ?? "");

        public string Pg(int button) => _mark(_pad.Glyph(button));

        public string Stick(char side) => _mark(side == 'L' ? "L stick" : "R stick");

        /// <summary>the free look: the right stick on a pad, else its keys (Alt with none bound)</summary>
        public string Look() => UsingPad ? Stick('R') : _mark(Keys("look") is var k && k.Length > 0 ? k : "Alt");
    }
}
