using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using Pad = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>KeyLabels on a fake pad: the bound keys on the keyboard, the pad's glyphs once it gave the last input.</summary>
    public sealed class KeyLabelsTests
    {
        sealed class FakePad : IPadGlyphs
        {
            public bool InUse { get; set; }
            public string Kind = "ps";
            public string Glyph(int button) => $"{Kind}{button}";
        }

        static string Mark(string k) => $"[{k}]";

        FakePad _pad;
        Game.UI.Settings _settings;
        KeyLabels _keys;

        [SetUp]
        public void Make()
        {
            // NUnit keeps one fixture instance for all its tests: a fresh pad each, so one test's pad state never leaks
            _pad = new FakePad();
            _settings = Game.UI.Settings.Defaults();
            _keys = new KeyLabels(_settings, Mark, _pad);
        }

        [Test]
        public void TheKeyboardReadsTheBoundKeys()
        {
            Assert.AreEqual("", _keys.PadKey("lift"), "no pad glyphs");
            Assert.AreEqual(Mark(_settings.KeysOf("lift")), _keys.K("lift"));
            Assert.AreEqual("E", _keys.K1("lift"));
            Assert.AreEqual(Mark(_settings.KeysOf("look")), _keys.Look());
        }

        [Test]
        public void APadInUseReadsItsGlyphs()
        {
            _pad.InUse = true;
            Assert.AreEqual($"ps{Pad.Y}", _keys.PadKey("lift"));
            Assert.AreEqual(Mark($"ps{Pad.Y}"), _keys.K("lift"));
            Assert.AreEqual(Mark("ps3"), _keys.Pg(3));
            Assert.AreEqual(Mark("R stick"), _keys.Look());
            _pad.Kind = "xbox";
            Assert.AreEqual($"xbox{Pad.Y}", _keys.PadKey("lift"), "a pad swapped in relabels at once");
            Assert.AreEqual(Mark(_settings.KeysOf("restart")), _keys.K("restart"), "no button bound: the keys");
        }

        [Test]
        public void LookIsAltWithNoKeyBound()
        {
            _settings.obj("keys")["look"] = new List<object>();
            Assert.AreEqual(Mark("Alt"), _keys.Look());
        }

        [Test]
        public void NeedsAPad() => Assert.Throws<ArgumentNullException>(() => new KeyLabels(_settings, Mark, null));
    }
}
