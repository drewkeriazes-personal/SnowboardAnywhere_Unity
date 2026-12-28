using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// what a new player gets that a save from before it does not, or moves to once: the rider and the HUD (the day is
    /// NewDayTests)
    /// </summary>
    public class NewPlayerTests
    {
        static Game.UI.Settings FromJson(string json)
        {
            var store = new MemorySaveStore();
            store.setItem("settings", json);
            return Game.UI.Settings.Load(store);
        }

        static object Model(Game.UI.Settings s) => s.obj("outfit")["model"];

        /// <summary>
        /// a save from before v4 was the default moves to it once, since it can't say whether Original was picked; a later pick
        /// stays
        /// </summary>
        [Test]
        public void ASavedOriginalMovesToV4Once()
        {
            var s = FromJson("{\"v\":1,\"outfit\":{\"model\":\"original\",\"head\":\"hood\"}}");
            Assert.AreEqual(("v4", "hood"), (Model(s), s.obj("outfit")["head"]), "moved, the rest of the outfit kept");
            Assert.AreEqual("v4", Model(FromJson(s.json)), "and at the next start");
            PickedOriginalStays(s);
        }

        /// <summary>
        /// every way to a first profile notes that it is on v4, or its first pick of Original would be undone at the next start
        /// </summary>
        [TestCase("nothing", null)]
        [TestCase("settings", "not json")]
        [TestCase("settings", "{\"v\":1}")]
        [TestCase("gfx", "low")]
        [TestCase("audio", "{\"sfx\":0.2}")]
        [TestCase("audio", "not json")]
        public void OriginalPickedOnAFreshProfileStays(string key, string value)
        {
            var store = new MemorySaveStore();
            if (value != null) store.setItem(key, value);
            var s = Game.UI.Settings.Load(store);
            Assert.AreEqual("v4", SettingsRows.ById("outfit.model").get(s));
            PickedOriginalStays(s);
        }

        static void PickedOriginalStays(Game.UI.Settings s)
        {
            SettingsRows.ById("outfit.model").set(s, "original");
            for (int start = 0; start < 2; start++) s = FromJson(s.json);
            Assert.AreEqual("original", Model(s), "picked after the move");
            Assert.AreEqual(RiderModel.Original, RiderLook.FromOutfit(s.obj("outfit")).Model);
        }

        /// <summary>
        /// Map and world > HUD: Quiet for a new player and for a save from before the setting, which never chose; Full for a
        /// player who picked it, and for TS's defaults (tests, stills, the perf runs)
        /// </summary>
        [Test]
        public void TheHudIsQuietUntilFullIsPicked()
        {
            var row = SettingsRows.ById("hud");
            Assert.AreEqual(new[] { "quiet", "full" }, row.opts(Game.UI.Settings.Defaults()).Select(o => (string)o.v).ToArray());
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual(("quiet", true), (row.get(s), s.QuietHud));
            Assert.AreEqual(("full", false), (row.get(Game.UI.Settings.TsDefaults()), Game.UI.Settings.TsDefaults().QuietHud));
            var old = FromJson("{\"v\":1,\"fov\":70}");
            Assert.AreEqual(("quiet", true), (row.get(old), old.QuietHud), "an old save");
            row.set(old, "full");
            Assert.IsFalse(FromJson(old.json).QuietHud, "where Full is picked");
            var older = new MemorySaveStore();
            older.setItem("gfx", "low");
            Assert.IsTrue(Game.UI.Settings.Load(older).QuietHud, "a save from before the settings were one object");
            row.set(s, "full");
            Assert.IsFalse(FromJson(s.json).QuietHud, "a pick is kept");
            s["hud"] = "loud";
            Assert.AreEqual("full", row.get(s), "a word this build does not know");
        }
    }
}
