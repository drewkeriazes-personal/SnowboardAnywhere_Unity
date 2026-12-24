using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The colour wheel and the player's own outfits, from Settings and from the gear room's screen, on a virtual pad and
    /// keyboard: the colour is worn as it moves and saved only when kept, every way out but Use puts the old one back, an
    /// outfit is made, worn and deleted without a keyboard, and both sheets fit a small window.
    /// </summary>
    public sealed class SideSheetTests : InputTestFixture
    {
        Gamepad pad;
        Keyboard keys;
        GameObject go;
        VisualElement root;
        Settings s;
        readonly List<string> changes = new List<string>();
        int previews;

        public override void Setup()
        {
            base.Setup();
            keys = InputSystem.AddDevice<Keyboard>();
            pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Side sheet test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 720;
            Viewport.Track(root);
            s = Settings.Defaults();
            changes.Clear();
            previews = 0;
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.typing = null;
            Object.Destroy(go);
            yield return null;
        }

        IEnumerator Tap(ButtonControl b)
        {
            Press(b);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(b);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        IEnumerator Stick(Vector2 to, float seconds)
        {
            Set(pad.leftStick, to);
            yield return null;
            for (float t = 0; t < seconds; t += 0.02f) MenuNav.Frame(0.02f);
            Set(pad.leftStick, Vector2.zero);
            yield return null;
            MenuNav.Frame(0.02f);
        }

        string Worn(string piece) => (string)s.obj("outfit")[piece];

        IEnumerator OpenSettings(System.Action<SettingsScreen> got)
        {
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            screen.Open(new SettingsOpen { overGame = true, onChange = changes.Add, onPreview = () => previews++, cat = "rider" });
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
            screen.screen.Focus(screen.el.Q("row-outfit.jacket"));
            got(screen);
        }

        IEnumerator OpenGear(System.Action<GearScreen> got)
        {
            var gear = new GearScreen(s) { onChange = changes.Add, previewed = () => previews++ };
            root.Add(gear.el);
            gear.Show("Vail");
            gear.Panel(true);
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
            got(gear);
        }

        [UnityTest]
        public IEnumerator ThePadSteersTheWheelFromSettings()
        {
            SettingsScreen screen = null;
            yield return OpenSettings(x => screen = x);
            string was = Worn("jacket");
            yield return Tap(pad.buttonSouth);
            Assert.True(screen.Colours.IsOpen, "A on a colour row opens the wheel");
            Assert.AreEqual(0, screen.el.style.opacity.value, "Settings steps aside over the ride");
            yield return Stick(Vector2.right, 0.5f);
            string first = Worn("jacket");
            Assert.AreNotEqual(was, first, "worn as the stick moves");
            Assert.Greater(previews, 5);
            Assert.IsEmpty(changes, "and not saved");
            Assert.AreEqual("wheel", MenuNav.top.focused.name, "the stick never walks the focus");
            Set(pad.leftTrigger, 1);
            yield return null;
            for (int i = 0; i < 20; i++) MenuNav.Frame(0.02f);
            Set(pad.leftTrigger, 0);
            yield return null;
            Assert.Less(Hsv.Of(Worn("jacket")).Val, Hsv.Of(first).Val, "the left trigger darkens");

            yield return Tap(pad.buttonEast);
            Assert.False(screen.Colours.IsOpen);
            Assert.True(screen.isOpen, "B shuts the wheel alone");
            Assert.AreEqual(was, Worn("jacket"), "the old colour is back");
            Assert.IsEmpty(changes);
            Assert.AreEqual(1, screen.el.style.opacity.value);

            yield return Tap(pad.buttonSouth);
            yield return Stick(Vector2.down, 0.5f);
            string picked = Worn("jacket");
            yield return Tap(pad.buttonSouth);
            Assert.False(screen.Colours.IsOpen);
            Assert.AreEqual(picked, Worn("jacket"));
            CollectionAssert.AreEqual(new[] { "save", "outfit" }, changes, "saved once, then worn");
            CollectionAssert.AreEqual(new[] { picked }, OwnOutfits.Recent(s));
        }

        [UnityTest]
        public IEnumerator SettingsShowsTheColourAmongTheOutfits()
        {
            SettingsScreen screen = null;
            yield return OpenSettings(x => screen = x);
            screen.PickColour(SettingsRows.ById("outfit.jacket"));
            screen.Colours.Try("#00ff00");
            yield return null;
            yield return null;
            var band = screen.Colours.el.Q("band-outfit.jacket").Q(className: "fill");
            Assert.AreEqual(Color.green, band.style.backgroundColor.value, "live, whatever hides the rider");
            Assert.Greater(band.worldBound.height, 40, "and big enough to judge");
            Assert.NotNull(screen.Colours.el.Q("band-outfit.pants"));
            Assert.Null(screen.Colours.el.Q("band-outfit.faceColor"), "no balaclava worn");
            screen.Close();
        }

        [UnityTest]
        public IEnumerator ClosingSettingsUnderTheWheelPutsTheColourBack()
        {
            SettingsScreen screen = null;
            yield return OpenSettings(x => screen = x);
            string was = Worn("jacket");
            screen.PickColour(SettingsRows.ById("outfit.jacket"));
            screen.Colours.Try("#00ff00");
            Assert.AreEqual("#00ff00", Worn("jacket"));
            screen.Close();
            Assert.False(screen.Colours.IsOpen);
            Assert.AreEqual(was, Worn("jacket"));
            Assert.IsEmpty(changes);
            Assert.IsNull(MenuNav.top, "nothing keeps the keys");
        }

        [UnityTest]
        public IEnumerator TheArrowsStepAndTheHexBoxTakesItsLetters()
        {
            SettingsScreen screen = null;
            yield return OpenSettings(x => screen = x);
            yield return Tap(keys.enterKey);
            Assert.True(screen.Colours.IsOpen);
            screen.Colours.Try("#ff0000");
            yield return Tap(keys.rightArrowKey);
            Assert.AreEqual(5, Hsv.Of(Worn("jacket")).Hue, 0.5);
            yield return Tap(keys.downArrowKey);
            Assert.AreEqual(0.96, Hsv.Of(Worn("jacket")).Sat, 0.01);
            yield return Tap(keys.tabKey);
            Assert.AreEqual("hex", MenuNav.top.focused.name);
            var box = (TextField)MenuNav.top.focused;
            string before = Worn("jacket");
            yield return Tap(keys.eKey);
            yield return Tap(keys.deleteKey);
            Assert.AreEqual(before, Worn("jacket"), "letters and Delete are the box's while it has the keys");
            box.value = "#12";
            Assert.AreEqual(before, Worn("jacket"), "half a hex changes nothing");
            box.value = "#ABCDEF";
            Assert.AreEqual("#abcdef", Worn("jacket"));
            yield return Tap(keys.enterKey);
            Assert.False(screen.Colours.IsOpen, "Enter keeps it");
            Assert.AreEqual("#abcdef", Worn("jacket"));
        }

        [UnityTest]
        public IEnumerator AnOutfitIsMadeWornAndDeletedWithAPad()
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            yield return Tap(pad.dpad.down);
            Assert.AreEqual(SettingsRows.MyOutfits, gear.nav.focused.userData);
            s.obj("outfit")["jacket"] = "#0f766e";
            yield return Tap(pad.buttonSouth);
            Assert.True(gear.Outfits.IsOpen);
            Assert.AreEqual("outfit-keep", MenuNav.top.focused.name);
            yield return Tap(pad.rightShoulder);
            Assert.AreEqual(GearStop.Rider, gear.stop, "the bumpers leave the stop alone");
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual("Teal and tan", OwnOutfits.All(s).Single().Name);
            Assert.AreEqual("Teal and tan", MenuNav.top.focused.userData, "the new one has the focus");
            Assert.Contains("save", changes);
            yield return Tap(pad.buttonEast);
            Assert.False(gear.Outfits.IsOpen);
            Assert.AreEqual("Teal and tan", GearRows.Value(s, "outfit.preset"));

            gear.Change("outfit.preset", 1);
            Assert.AreNotEqual("#0f766e", Worn("jacket"));
            gear.OpenSheet(SettingsRows.MyOutfits);
            yield return null;
            MenuNav.Frame(0.016f);
            MenuNav.top.Focus(gear.Outfits.el.Q(className: "own"));
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual("#0f766e", Worn("jacket"), "worn again");
            MenuNav.top.Focus(gear.Outfits.el.Q("outfit-delete"));
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(1, OwnOutfits.All(s).Count, "the first press asks");
            yield return Tap(pad.buttonSouth);
            Assert.IsEmpty(OwnOutfits.All(s));
            Assert.AreEqual("#0f766e", Worn("jacket"), "and it stays on");
        }

        [UnityTest]
        public IEnumerator ATypedNameIsKeptOnTheWayOut()
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            yield return Tap(keys.downArrowKey);
            gear.OpenSheet(SettingsRows.MyOutfits);
            gear.Outfits.KeepWorn();
            yield return null;
            Assert.AreEqual("outfit-name", MenuNav.top.focused.name, "a keyboard goes on to the name");
            ((TextField)MenuNav.top.focused).value = "Pow day";
            yield return Tap(keys.escapeKey);
            Assert.False(gear.Outfits.IsOpen);
            Assert.AreEqual("Pow day", OwnOutfits.All(s).Single().Name);
            Assert.IsNull(MenuNav.typing);
        }

        /// <summary>1920x1080 at UI scale 1 and 1.5, and 1280x720 at 1.5</summary>
        [UnityTest]
        public IEnumerator BothSheetsFit()
        {
            for (int i = 0; i < 9; i++) OwnOutfits.AddRecent(s, $"#00{i}0ff");
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            foreach (var (w, h) in new[] { (1920f, 1080f), (1280f, 720f), (853f, 480f) })
                foreach (string id in new[] { "outfit.jacket", SettingsRows.MyOutfits })
                {
                    root.style.width = w; root.style.height = h;
                    gear.OpenSheet(id);
                    if (id == SettingsRows.MyOutfits) gear.Outfits.KeepWorn();
                    yield return null;
                    yield return null;
                    yield return null;
                    var sheet = id == SettingsRows.MyOutfits ? (SideSheet)gear.Outfits : gear.Colours;
                    var panel = sheet.el.Q(className: "panel").worldBound;
                    float bottom = 0;
                    foreach (var e in sheet.el.Q(className: "panel").Children().Where(NavScreen.Shown))
                    {
                        Assert.LessOrEqual(e.worldBound.yMax, panel.yMax + 0.5f, $"{w}x{h} {id}: .{e.GetClasses().First()} is on the panel");
                        Assert.GreaterOrEqual(e.worldBound.yMin, bottom - 0.5f, $"{w}x{h} {id}: .{e.GetClasses().First()} overlaps the one above");
                        bottom = e.worldBound.yMax;
                    }
                    foreach (var key in sheet.el.Query(className: "kbd").ToList())
                    {
                        var word = key.parent.Q(className: "hint-text").worldBound;
                        Assert.Less(key.worldBound.width, panel.width / 2, $"{w}x{h} {id}: a key is a small cap");
                        Assert.GreaterOrEqual(word.xMin, key.worldBound.xMax - 0.5f, $"{w}x{h} {id}: its word is beside it");
                    }
                    if (id == SettingsRows.MyOutfits) gear.Outfits.Close(); else gear.Colours.Cancel();
                }
        }
    }
}
