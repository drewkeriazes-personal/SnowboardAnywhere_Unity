using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The settings' TS key codes and pad indices as Input System binding paths, and the hint bar's glyphs.</summary>
    public sealed class BindingPathsTests
    {
        [TestCase("KeyA", "<Keyboard>/a")]
        [TestCase("Digit1", "<Keyboard>/1")]
        [TestCase("ArrowLeft", "<Keyboard>/leftArrow")]
        [TestCase("ShiftLeft", "<Keyboard>/leftShift")]
        [TestCase("AltRight", "<Keyboard>/rightAlt")]
        [TestCase("MetaLeft", "<Keyboard>/leftMeta")]
        [TestCase("Equal", "<Keyboard>/equals")]
        [TestCase("NumpadAdd", "<Keyboard>/numpadPlus")]
        [TestCase("Backquote", "<Keyboard>/backquote")]
        [TestCase("Space", "<Keyboard>/space")]
        [TestCase("F12", "<Keyboard>/f12")]
        [TestCase("Mouse2", "<Mouse>/rightButton")]
        public void ACodeIsItsKeysPath(string code, string path) => Assert.AreEqual(path, Bindings.KeyPath(code));

        [TestCase("Nope")]
        [TestCase("")]
        [TestCase(null)]
        [TestCase("None")]
        [TestCase("F13")]
        public void ACodeWithNoKeyHasNoPath(string code) => Assert.IsNull(Bindings.KeyPath(code));

        [Test]
        public void EveryKeyBelowTheImeKeysHasACodeThatComesBack()
        {
            Assert.AreEqual(111, Bindings.KeyNames.Length, "Key.None through Key.OEM5 in Input System 1.20.1");
            var codes = Enumerable.Range(1, Bindings.KeyNames.Length - 1).Select(Bindings.Code).ToList();
            Assert.That(codes, Is.Unique);
            foreach (var c in codes) Assert.IsNotNull(Bindings.KeyPath(c), c);
            Assert.AreEqual("KeyA", Bindings.Code(15));
            Assert.AreEqual("ArrowUp", Bindings.Code(63));
            Assert.IsNull(Bindings.Code(Bindings.KeyNames.Length), "IMESelected and the keys after it");
            Assert.IsNull(Bindings.Code(-1));
        }

        [Test]
        public void PadIndicesAreStandardMappingPaths()
        {
            Assert.AreEqual("<Gamepad>/buttonSouth", Bindings.PadPath(0));
            Assert.AreEqual("<Gamepad>/rightTrigger", Bindings.PadPath(7));
            Assert.AreEqual("<Gamepad>/dpad/right", Bindings.PadPath(15));
            Assert.IsNull(Bindings.PadPath(16), "the PS / Guide button: none on a plain gamepad");
            Assert.AreEqual("<DualShockGamepad>/touchpadButton", Bindings.PadPath(17));
            Assert.IsNull(Bindings.PadPath(18));
        }

        [Test]
        public void PathsListTheKeysThenTheButtonsOfTheDefaults()
        {
            var s = Settings.Defaults();
            Assert.AreEqual(new[] { "<Keyboard>/a", "<Keyboard>/leftArrow" }, Bindings.Paths(s, "left"));
            Assert.AreEqual(new[] { "<Keyboard>/m", "<Gamepad>/dpad/right", "<DualShockGamepad>/touchpadButton" },
                Bindings.Paths(s, "map"));
            Assert.AreEqual(new[] { "<Keyboard>/e", "<Gamepad>/buttonNorth" }, Bindings.Paths(s, "lift"));
            Assert.AreEqual(new[] { "<Keyboard>/space", "<Gamepad>/buttonSouth" }, Bindings.Paths(s, "jump"));
        }

        [Test]
        public void EveryRideActionHasDefaultPaths()
        {
            var s = Settings.Defaults();
            foreach (var (action, ts) in Bindings.RIDE.Where(a => a.ts != "squat"))
                Assert.IsNotEmpty(Bindings.Paths(s, ts), action);
            Assert.IsEmpty(Bindings.Paths(s, "squat"), "the squat-only slot has no default");
        }

        [TestCase("ps", 0, "✕")]
        [TestCase("ps", 3, "△")]
        [TestCase("ps", 8, "Create")]
        [TestCase("ps", 16, "PS")]
        [TestCase("xbox", 0, "A")]
        [TestCase("xbox", 8, "View")]
        [TestCase("xbox", 9, "Menu")]
        [TestCase("xbox", 16, "Guide")]
        [TestCase("generic", 8, "Select")]
        [TestCase("generic", 9, "Start")]
        [TestCase("generic", 16, "Home")]
        [TestCase("ps", 12, "D-pad ↑")]
        [TestCase("xbox", 10, "L3")]
        [TestCase("ps", 99, "")]
        public void PadGlyphsFollowThePadKind(string kind, int button, string glyph) =>
            Assert.AreEqual(glyph, MenuNav.PadGlyph(kind, button));

        [Test]
        public void EachHintHasAKeyChipAndAPadChip()
        {
            Assert.AreEqual("Enter / Space", MenuNav.KeyChip("select"));
            Assert.AreEqual("Q E", MenuNav.KeyChip("cat"));
            Assert.AreEqual("", MenuNav.KeyChip("other"));
            Assert.AreEqual("L1 R1", MenuNav.PadChip("ps", "cat"));
            Assert.AreEqual("D-pad ← D-pad →", MenuNav.PadChip("xbox", "adjust"));
            Assert.AreEqual("X", MenuNav.PadChip("xbox", "reset"));
            Assert.AreEqual("□", MenuNav.PadChip("ps", "discipline"));
            Assert.AreEqual("", MenuNav.PadChip("ps", "other"));
            Assert.AreEqual(("←→ ↑↓", "Left stick"), (MenuNav.KeyChip("wheel"), MenuNav.PadChip("ps", "wheel")));
            Assert.AreEqual(("", "LT RT"), (MenuNav.KeyChip("bright"), MenuNav.PadChip("xbox", "bright")));
            Assert.AreEqual(("Tab", ""), (MenuNav.KeyChip("tab"), MenuNav.PadChip("xbox", "tab")));
            Assert.AreEqual(("Del", "R3"), (MenuNav.KeyChip("putback"), MenuNav.PadChip("xbox", "putback")));
        }
    }
}
