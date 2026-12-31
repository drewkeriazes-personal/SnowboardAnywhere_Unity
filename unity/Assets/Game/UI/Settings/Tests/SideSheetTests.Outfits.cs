using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The outfits as tiles and the colour rows' swatches: a tile is tried on as the focus or the mouse reaches it, only a
    /// press wears it, and every button acts on what is really worn, whatever tile was passed over on the way.
    /// </summary>
    public sealed partial class SideSheetTests
    {
        static readonly Row Preset = SettingsRows.ById(SettingsRows.Outfit);
        /// <summary>the Preset row's value for an outfit of your own</summary>
        string Own(string name) => (string)Preset.opts(s).Last(o => o.label == name).v;
        string WornNow => (string)Preset.get(s);

        /// <summary>as many outfits of your own as there is room for, in different colours; the last one worn</summary>
        void Dozen()
        {
            for (int i = 0; i < OwnOutfits.Max; i++)
            {
                s.obj("outfit")["jacket"] = $"#{i * 20:x2}5080";
                Assert.NotNull(OwnOutfits.Keep(s));
            }
        }

        IEnumerator OpenTiles(System.Action<GearScreen> got)
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            gear.OpenSheet(SettingsRows.Outfit);
            yield return null;
            yield return null;
            MenuNav.Frame(0.016f);
            got(gear);
        }

        static void Mouse(EventType type, VisualElement on)
        {
            var e = new Event { type = type, mousePosition = on.worldBound.center };
            using (var p = type == EventType.MouseMove ? PointerMoveEvent.GetPooled(e)
                : type == EventType.MouseDown ? PointerDownEvent.GetPooled(e) : (EventBase)PointerUpEvent.GetPooled(e))
            {
                p.target = on;
                on.SendEvent(p);
            }
        }

        static void Click(VisualElement on)
        {
            Mouse(EventType.MouseDown, on);
            Mouse(EventType.MouseUp, on);
        }

        [UnityTest]
        public IEnumerator ATileIsTriedOnWornOrPutBackWithAPad()
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            Assert.AreEqual(SettingsRows.Outfit, gear.nav.focused.userData);
            yield return Tap(pad.buttonSouth);
            Assert.True(gear.Outfits.IsOpen, "A on Whole outfit opens the tiles");
            Assert.AreSame(gear.Outfits.Tile("Snow day"), MenuNav.top.focused, "on the one worn");
            string before = s.json;
            Assert.AreEqual(0, previews, "opening changes nothing on him");
            yield return Tap(pad.dpad.up);
            string tried = WornNow;
            Assert.AreNotEqual("Snow day", tried);
            Assert.AreSame(gear.Outfits.Tile(tried), MenuNav.top.focused);
            Assert.AreEqual(1, previews);
            Assert.IsEmpty(changes, "tried, not saved");
            yield return Tap(pad.buttonEast);
            Assert.False(gear.Outfits.IsOpen);
            Assert.AreEqual(before, s.json, "B puts the old one back");
            Assert.AreEqual(2, previews, "and shows it");
            Assert.IsEmpty(changes);

            yield return Tap(pad.buttonSouth);
            yield return Tap(pad.dpad.up);
            yield return Tap(pad.buttonSouth);
            CollectionAssert.AreEqual(new[] { "save", "outfit" }, changes, "worn: saved once and applied");
            Assert.AreEqual("WORN", gear.Outfits.Tile(tried).Q<Label>(className: "tag").text);
            yield return Tap(pad.dpad.down);
            yield return Tap(pad.buttonEast);
            Assert.AreEqual(tried, WornNow, "the one worn is what comes back");
        }

        [UnityTest]
        public IEnumerator AnOutfitIsMadeWornAndDeletedWithAPad()
        {
            GearScreen gear = null;
            s.obj("outfit")["jacket"] = "#0f766e";
            yield return OpenTiles(x => gear = x);
            Assert.AreEqual("outfit-keep", MenuNav.top.focused.name, "worn and not kept: the focus is on Keep");
            yield return Tap(pad.rightShoulder);
            Assert.AreEqual(GearStop.Rider, gear.stop, "the bumpers leave the stop alone");
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual("Teal and tan", OwnOutfits.All(s).Single().Name);
            string own = Own("Teal and tan");
            Assert.AreSame(gear.Outfits.Tile(own), MenuNav.top.focused, "the new one has the focus");
            Assert.Contains("save", changes);
            yield return Tap(pad.buttonEast);
            Assert.False(gear.Outfits.IsOpen);

            gear.Change(SettingsRows.Outfit, 1);
            Assert.AreNotEqual("#0f766e", Worn("jacket"));
            gear.OpenSheet(SettingsRows.Outfit);
            yield return null;
            MenuNav.Frame(0.016f);
            MenuNav.top.Focus(gear.Outfits.Tile(own));
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual("#0f766e", Worn("jacket"), "worn again");
            MenuNav.top.Focus(gear.Outfits.el.Q("outfit-delete"));
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(1, OwnOutfits.All(s).Count, "the first press asks");
            yield return Tap(pad.buttonSouth);
            Assert.IsEmpty(OwnOutfits.All(s));
            Assert.IsNull(gear.Outfits.Tile(own), "its tile goes");
            Assert.AreEqual("#0f766e", Worn("jacket"), "and it stays on");
        }

        [UnityTest]
        public IEnumerator TheMouseTriesOnAndTheButtonsActOnWhatIsWorn()
        {
            GearScreen gear = null;
            s.obj("outfit")["jacket"] = "#0f766e";
            OwnOutfits.Keep(s);
            s.obj("outfit")["pants"] = "#ffffff"; // changed since, and wanted
            yield return OpenTiles(x => gear = x);
            var sheet = gear.Outfits;
            string own = Own("Teal and tan");
            Assert.AreEqual("outfit-update", MenuNav.top.focused.name, "changed: the focus is on Save changes");
            Assert.AreEqual("CHANGED", sheet.Tile(own).Q<Label>(className: "tag").text);
            Mouse(EventType.MouseMove, sheet.Tile("Neon 90s"));
            Assert.AreEqual("Neon 90s", WornNow, "the mouse over a tile tries it");
            NavScreen.Press(sheet.el.Q("outfit-update"));
            Assert.AreEqual(("#0f766e", "#ffffff"), (Worn("jacket"), Worn("pants")));
            var kept = OwnOutfits.All(s).Single();
            Assert.AreEqual(("#0f766e", "#ffffff"), (kept.Colours["jacket"], kept.Colours["pants"]), "saved as worn, not as tried");

            s.obj("outfit")["pants"] = "#111111";
            Mouse(EventType.MouseMove, sheet.Tile("Neon 90s"));
            NavScreen.Press(sheet.el.Q("outfit-keep"));
            Assert.AreEqual("#111111", OwnOutfits.All(s).Last().Colours["pants"], "kept as worn");
            Assert.AreEqual(2, OwnOutfits.All(s).Count);

            MenuNav.top.Focus(sheet.Tile("Snow day"));
            Mouse(EventType.MouseMove, sheet.Tile(own));
            NavScreen.Press(sheet.el.Q("outfit-delete"));
            NavScreen.Press(sheet.el.Q("outfit-delete"));
            Assert.AreEqual("Teal and tan", OwnOutfits.All(s).Single().Name, "the worn one is deleted, not the one tried");

            changes.Clear();
            Click(sheet.Tile("Forest"));
            Assert.AreEqual("Forest", WornNow);
            CollectionAssert.AreEqual(new[] { "save", "outfit" }, changes, "a click wears it");
        }

        [UnityTest]
        public IEnumerator EveryOtherWayOutPutsTheTriedOneBack()
        {
            GearScreen gear = null;
            yield return OpenTiles(x => gear = x);
            string before = s.json;
            MenuNav.top.Focus(gear.Outfits.Tile("Neon 90s"));
            NavScreen.Press(gear.Outfits.el.Q("outfits-done"));
            Assert.AreEqual(before, s.json, "Done without wearing it");
            gear.OpenSheet(SettingsRows.Outfit);
            MenuNav.top.Focus(gear.Outfits.Tile("Neon 90s"));
            gear.Release();
            Assert.False(gear.Outfits.IsOpen);
            Assert.AreEqual(before, s.json, "the room shut under it");
            Assert.AreEqual(4, previews);

            SettingsScreen screen = null;
            yield return OpenSettings(x => screen = x);
            screen.screen.Focus(screen.el.Q("row-" + SettingsRows.MyOutfits));
            yield return Tap(pad.buttonSouth);
            Assert.True(screen.Outfits.IsOpen);
            previews = 0;
            MenuNav.top.Focus(screen.Outfits.Tile("Neon 90s"));
            Assert.AreEqual(1, previews, "the rider on the snow wears it too");
            screen.Close();
            Assert.AreEqual(2, previews);
            Assert.AreEqual(before, s.json, "Settings shut under it");
            Assert.IsEmpty(changes);
        }

        [UnityTest]
        public IEnumerator ATypedNameIsKeptAndATriedOutfitIsNotSavedWithIt()
        {
            GearScreen gear = null;
            yield return OpenTiles(x => gear = x);
            yield return Tap(keys.leftArrowKey);
            gear.Outfits.KeepWorn();
            yield return null;
            Assert.AreEqual("outfit-name", MenuNav.top.focused.name, "a keyboard goes on to the name");
            string old = Own(OwnOutfits.All(s).Single().Name);
            ((TextField)MenuNav.top.focused).value = "Pow day";
            string saved = null;
            gear.onChange = what => { if (what == "save") saved = WornNow; };
            Mouse(EventType.MouseMove, gear.Outfits.Tile("Forest"));
            Assert.AreEqual("outfit-name", MenuNav.top.focused.name, "a nudge of the mouse does not end the typing");
            MenuNav.top.Focus(gear.Outfits.Tile("Forest"));
            Assert.AreEqual("Forest", WornNow);
            Assert.AreEqual(Own("Pow day"), saved, "the name saved before the tile goes on");
            Assert.IsNull(gear.Outfits.Tile(old));
            var tile = gear.Outfits.Tile(Own("Pow day"));
            Assert.AreEqual("Pow day", tile.Q<Label>(className: "lbl").text);
            MenuNav.top.Focus(gear.Outfits.Tile("Neon 90s"));
            Assert.AreEqual("Pow day", OwnOutfits.All(s).Single().Name, "from tile to tile the name is left alone");
            yield return Tap(keys.escapeKey);
            Assert.False(gear.Outfits.IsOpen);
            Assert.AreEqual(Own("Pow day"), WornNow);
            Assert.IsNull(MenuNav.typing);
        }

        [UnityTest]
        public IEnumerator AClickOnTheRoomPicksNothingUnderASheet()
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            int picked = 0;
            gear.pointed = _ => picked++;
            var turn = gear.el.Q(className: "turn");
            Click(turn);
            Assert.AreEqual(1, picked, "a click on the room picks from the wall");
            foreach (string id in new[] { SettingsRows.Outfit, "outfit.jacket" })
            {
                gear.OpenSheet(id);
                Click(turn);
                Assert.AreEqual(1, picked, id);
                gear.Outfits.Close();
                gear.Colours.Cancel();
            }
            Click(turn);
            Assert.AreEqual(2, picked, "and again once they are shut");
        }

        [UnityTest]
        public IEnumerator AColourRowShowsItsChoices()
        {
            GearScreen gear = null;
            yield return OpenGear(x => gear = x);
            gear.Go(GearStop.Outfit);
            yield return null;
            yield return null;
            var row = gear.el.Q("g-outfit.jacket");
            var swatches = row.Query<Button>(className: "sw").ToList();
            Button On() => swatches.Single(b => b.ClassListContains("on"));
            var colours = GearRows.Colours("outfit.jacket");
            CollectionAssert.AreEqual(colours.Select(c => c.hex), swatches.Where(NavScreen.Shown).Select(b => b.userData));
            Assert.AreEqual(Worn("jacket"), On().userData, "the one worn is marked");
            var page = row.worldBound;
            foreach (var b in row.Query<Button>().ToList().Where(NavScreen.Shown))
                Assert.LessOrEqual(b.worldBound.xMax, page.xMax, "all on the row");

            NavScreen.Press(swatches.First(b => (string)b.userData == colours[2].hex));
            Assert.AreEqual(colours[2].hex, Worn("jacket"));
            Assert.AreEqual(colours[2].hex, On().userData);
            CollectionAssert.AreEqual(new[] { "save", "outfit" }, changes);
            Assert.AreSame(row, gear.nav.focused, "and the keys go on from there");
            yield return Tap(pad.dpad.right);
            Assert.AreEqual(colours[3].hex, On().userData, "right is the next one drawn");

            NavScreen.Press(row.Q<Button>(className: "open"));
            Assert.True(gear.Colours.IsOpen, "the wheel is one press away");
            gear.Colours.Try("#123456");
            gear.Colours.Keep();
            Assert.AreEqual("", On().userData, "a colour of your own has the first place");
            Assert.True(NavScreen.Shown(On()));
            Assert.AreEqual((Color)new Color32(0x12, 0x34, 0x56, 0xff), On().Q(className: "ink").style.backgroundColor.value);
            changes.Clear();
            NavScreen.Press(On());
            Assert.IsEmpty(changes, "it is on already");
            MenuNav.Frame(0.016f); // a screen back on top takes directions once it has seen them let go
            yield return Tap(pad.dpad.right);
            Assert.AreEqual(colours[0].hex, On().userData);
        }
    }
}
