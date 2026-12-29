using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The settings screen's rules (SettingsEditor, DoublePress): the held draft, the resets, search, category order.</summary>
    public class SettingsEditorTests
    {
        static SettingsEditor Editor() => new SettingsEditor(Game.UI.Settings.Defaults());
        static Row R(string id) => SettingsRows.ById(id);

        [Test]
        public void HeldRowWaitsInTheDraft()
        {
            var e = Editor();
            Assert.AreEqual(EditResult.Held, e.Change(R("shadows"), false));
            Assert.True(e.Live.on("shadows"), "the live settings keep the applied value");
            Assert.False(e.Draft.on("shadows"));
            Assert.AreSame(e.Draft, e.Source(R("shadows")));
            Assert.AreSame(e.Live, e.Source(R("fov")));
            Assert.True(e.IsPending(R("shadows")));
            Assert.False(e.IsPending(R("fov")), "a live row is never pending");
        }

        [Test]
        public void LiveRowIsSavedAndExternalRowIsNot()
        {
            var e = Editor();
            Assert.AreEqual(EditResult.Saved, e.Change(R("fov"), 80.0));
            Assert.AreEqual(80.0, e.Live.num("fov"));
            var external = SettingsRows.All.First(r => r.external);
            Assert.AreEqual(EditResult.Outside, e.Change(external, "x"));
            Assert.AreEqual(EditResult.None, e.Change(new Row { id = "none" }, 1.0), "a row with no setter changes nothing");
        }

        [Test]
        public void PendingCountsHeldFieldsOnly()
        {
            var e = Editor();
            e.Change(R("fov"), 90.0);
            Assert.IsEmpty(e.Pending());
            e.Change(R("gfx"), "high"); // the preset moves quality, trees, forest and the rest in the draft
            CollectionAssert.IsSubsetOf(e.Pending(), SettingsRows.HELD_FIELDS);
            CollectionAssert.Contains(e.Pending(), "quality");
        }

        [Test]
        public void ApplyPutsTheDraftLiveAndClearsIt()
        {
            var e = Editor();
            Assert.False(e.ApplyDraft(), "nothing waiting");
            e.Change(R("shadows"), false);
            e.Change(R("treeDensity"), 0.9);
            Assert.True(e.ApplyDraft());
            Assert.False(e.Live.on("shadows"));
            Assert.AreEqual(0.9, e.Live.num("treeDensity"));
            e.ResetDraft();
            Assert.IsEmpty(e.Pending());
        }

        [Test]
        public void DiscardDropsTheDraft()
        {
            var e = Editor();
            e.Change(R("shadows"), false);
            e.ResetDraft();
            Assert.IsEmpty(e.Pending());
            Assert.True(e.Live.on("shadows"));
            Assert.True(e.Draft.on("shadows"));
        }

        [Test]
        public void ResetAllResetsHeldFieldsInTheDraft()
        {
            var e = Editor();
            e.Live["shadows"] = false; // applied earlier
            e.ResetDraft();
            e.Live["fov"] = 90.0;
            CollectionAssert.AreEqual(new[] { "reset", "clouds" }, e.Reset("all"));
            Assert.AreEqual(68.0, e.Live.num("fov"), "a live field is back at once");
            Assert.False(e.Live.on("shadows"), "a held field keeps its applied value");
            Assert.True(e.Draft.on("shadows"), "and waits in the draft");
            CollectionAssert.AreEqual(new[] { "shadows" }, e.Pending());
        }

        /// <summary>the rows whose value is kept out of Defaults(), so copying the defaults over the live settings misses them</summary>
        [Test]
        public void ResetAllResetsTheValuesKeptOutOfTheDefaults()
        {
            var e = Editor();
            var picks = new (string id, object v)[]
            {
                ("ghostStyle", "fire"), ("ghostAbilities", true), ("otherRiders", true), ("riderDensity", "busy"), ("dayClock", 60.0),
                ("outfit.model", "original"), ("outfit.head", "beanie"),
            };
            foreach (var (id, v) in picks) R(id).set(e.Live, v);
            e.Live["keysNote"] = true;
            e.Reset("all");
            var d = Game.UI.Settings.Defaults();
            Assert.Multiple(() =>
            {
                foreach (var (id, _) in picks) Assert.AreEqual(R(id).get(d), R(id).get(e.Live), id);
                Assert.False(e.Live.on("keysNote"), "the keys are the defaults, so their note is done");
            });
        }

        [Test]
        public void ResetGraphicsWaitsForApply()
        {
            var e = Editor();
            e.Live["shadows"] = false;
            e.ResetDraft();
            var whats = e.Reset("graphics");
            Assert.False(e.Live.on("shadows"));
            Assert.True(e.Draft.on("shadows"));
            CollectionAssert.DoesNotContain(whats, "shadows", "a held row passes nothing on");
        }

        [Test]
        public void ResetCategoryKeepsTheLens()
        {
            var e = Editor();
            e.Live["goggleLens"] = "blue";
            e.Live.obj("outfit")["jacket"] = "#000000";
            var whats = e.Reset("rider");
            Assert.AreEqual("blue", e.Live.str("goggleLens"), "the outfit preset carries a lens, but the lens is Camera's");
            Assert.AreEqual("#eef1f4", e.Live.obj("outfit")["jacket"]);
            CollectionAssert.Contains(whats, "outfit");
            e.Reset("camera");
            Assert.AreEqual("rose", e.Live.str("goggleLens"), "Camera's own reset does reset it");
        }

        [Test]
        public void ResetControlsResetsKeysAndPadKeys()
        {
            var e = Editor();
            e.Live["keys"] = new System.Collections.Generic.Dictionary<string, object>();
            e.Live["padKeys"] = new System.Collections.Generic.Dictionary<string, object>();
            e.Live["keysNote"] = true;
            var whats = e.Reset("controls");
            var d = Game.UI.Settings.Defaults();
            Assert.AreEqual(JsonOut.value(d["keys"]), JsonOut.value(e.Live["keys"]));
            Assert.AreEqual(JsonOut.value(d["padKeys"]), JsonOut.value(e.Live["padKeys"]));
            Assert.AreEqual(false, e.Live["keysNote"]);
            Assert.That(whats, Does.Contain("keys").And.Contain("padKeys"));
        }

        [Test]
        public void ResetKeysAndPadKeysAlone()
        {
            var e = Editor();
            e.Live["keys"] = new System.Collections.Generic.Dictionary<string, object>();
            e.Live["padKeys"] = new System.Collections.Generic.Dictionary<string, object>();
            Assert.AreEqual("keys", e.ResetKeys());
            CollectionAssert.AreEqual(new[] { "KeyA", "ArrowLeft" }, e.Live.keys("left"));
            Assert.False(e.Live.on("keysNote"));
            Assert.AreEqual("padKeys", e.ResetPadKeys());
            CollectionAssert.AreEqual(new[] { 0 }, e.Live.padKeys("jump"));
        }

        [Test]
        public void ResetWordsAndApplyStatus()
        {
            Assert.False(SettingsEditor.CanReset("credits"));
            Assert.False(SettingsEditor.CanReset("launcher"));
            Assert.True(SettingsEditor.CanReset("camera"));
            Assert.AreEqual("Reset map and world", SettingsEditor.ResetLabel("world", false));
            Assert.AreEqual("Press again to reset", SettingsEditor.ResetLabel("world", true));
            Assert.AreEqual("Nothing to apply", SettingsEditor.ApplyStatus(0));
            Assert.AreEqual("1 change waiting", SettingsEditor.ApplyStatus(1));
            Assert.AreEqual("3 changes waiting", SettingsEditor.ApplyStatus(3));
        }

        [Test]
        public void NextCategorySkipsHiddenAndWraps()
        {
            Assert.AreEqual("flags", SettingsEditor.NextCategory("access", 1), "Launcher is hidden");
            Assert.AreEqual("access", SettingsEditor.NextCategory("flags", -1));
            Assert.AreEqual("credits", SettingsEditor.NextCategory("flags", 1));
            Assert.AreEqual("gameplay", SettingsEditor.NextCategory("credits", 1));
            Assert.AreEqual("credits", SettingsEditor.NextCategory("gameplay", -1));
        }

        [Test]
        public void SearchMatchesEveryWord()
        {
            var s = Game.UI.Settings.Defaults();
            var words = SettingsEditor.SearchWords("  Field   OF ");
            CollectionAssert.AreEqual(new[] { "field", "of" }, words);
            Assert.True(SettingsEditor.Matches(SettingsEditor.SearchText(R("fov"), s), words));
            Assert.False(SettingsEditor.Matches(SettingsEditor.SearchText(R("fov"), s), SettingsEditor.SearchWords("field snowstorm")));
            Assert.True(SettingsEditor.Matches("anything", SettingsEditor.SearchWords("   ")), "no words match everything");
        }

        [Test]
        public void ARailActionIsPutBackToUnitysOwnDefault()
        {
            var e = Editor();
            Assert.False(e.IsSlotChanged("acrossLeft", false));
            e.Live.obj("keys")["acrossLeft"] = new List<object> { "KeyV" };
            e.Live.obj("padKeys")["acrossRight"] = new List<object>();
            Assert.True(e.IsSlotChanged("acrossLeft", false) && e.IsSlotChanged("acrossRight", true));
            Assert.AreEqual("keys", e.PutBackSlot("acrossLeft", false));
            Assert.AreEqual("padKeys", e.PutBackSlot("acrossRight", true));
            Assert.AreEqual("Digit1", e.Live.keys("acrossLeft").Single());
            Assert.AreEqual(Game.UI.Settings.PAD.RT, e.Live.padKeys("acrossRight").Single());
            Assert.False(e.Live.json.Contains("across"), "at its default it is not saved");
        }

        [Test]
        public void DoublePressArmsThenFiresWithinThreeSeconds()
        {
            var p = new DoublePress();
            Assert.False(p.Press("camera", 10f));
            Assert.AreEqual("camera", p.Armed);
            Assert.True(p.Press("camera", 12.9f));
            Assert.IsNull(p.Armed, "firing disarms");
            Assert.False(p.Press("camera", 13f));
            Assert.False(p.Press("all", 13.5f), "another target re-arms");
            Assert.AreEqual("all", p.Armed);
            Assert.False(p.Press("all", 16.5f), "3 s later it arms again");
            Assert.False(p.Expire(19.4f));
            Assert.True(p.Expire(19.5f), "the arm runs out at 3 s");
            Assert.IsNull(p.Armed);
            Assert.False(p.Expire(30f), "nothing to expire");
            p.Press("rider", 40f);
            p.Clear();
            Assert.False(p.Press("rider", 40.5f), "a cleared arm starts over");
        }
    }
}
