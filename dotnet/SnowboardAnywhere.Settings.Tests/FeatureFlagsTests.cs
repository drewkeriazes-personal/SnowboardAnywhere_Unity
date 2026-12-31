using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// The Feature flags page (each flag one stored value, shown twice) and the default every row carries. What the new
    /// flags do to the ride is FlagRideTests' (dotnet/SnowboardAnywhere.Ride.Tests).
    /// </summary>
    public class FeatureFlagsTests
    {
        static SettingsEditor Editor() => new SettingsEditor(Game.UI.Settings.Defaults());
        static Row R(string id) => SettingsRows.ById(id);
        static Row[] Flags => SettingsRows.RowsOf(SettingsRows.Flags).ToArray();
        static GameOptions Options(params string[] words) => GameOptions.Parse(words);

        /// <summary>
        /// a value of the row's own that is not its default; a piece's is one of Original's, the body that wears them all
        /// </summary>
        static object Other(Row r, Game.UI.Settings s)
        {
            if (r.id.StartsWith("outfit.") && r.id != "outfit.model")
            {
                s = s.Copy();
                s.Outfit["model"] = "original";
            }
            object v = r.get(s);
            if (r.kind == RowKind.toggle) return !(v is bool b && b);
            if (r.kind == RowKind.slider) return (double)v != r.min ? r.min : r.max;
            if (r.kind == RowKind.color) return "#123456";
            return r.opts(s).First(o => SettingsRows.Str(o.v) != SettingsRows.Str(v) && SettingsRows.Str(o.v) != "").v;
        }

        [Test]
        public void ThePageListsTheFlagsUnderTheirOwnCategories()
        {
            Assert.AreEqual(new[]
            {
                "Gameplay: snowTriggers, spinBite, grindSlow, lineAssist, weightDelay, discipline, timeTrials, ghostAbilities, liftTips",
                "Controls: inputView, padTriggers, padGyro",
                "Camera: speedFov, camShake, speedLines, grindCam",
                "Conditions: valleyFog, treeSnow, dayClock",
                "Map and world: roadsOnSnow, otherRiders, yeti",
            }, SettingsRows.SectionsOf(SettingsRows.Flags).Select(s => $"{s.title}: {string.Join(", ", s.rows.Select(r => r.id))}").ToArray());
            Assert.AreEqual("Gameplay > Feel", SettingsRows.HomeOf(R("grindSlow")));
        }

        /// <summary>over every flag, so the next one is held to it too</summary>
        [Test]
        public void EveryFlagIsASwitchOrNamedChoicesThatLivesInItsOwnCategory()
        {
            var s = Game.UI.Settings.Defaults();
            foreach (var r in Flags)
            {
                Assert.AreEqual(1, SettingsRows.All.Count(x => x.id == r.id), $"{r.id}: one row, so one stored value");
                Assert.AreSame(R(r.id), r, r.id);
                string home = SettingsRows.CatOf(r);
                Assert.AreNotEqual(SettingsRows.Flags, home, r.id);
                Assert.False(SettingsRows.CatHidden(home), r.id);
                Assert.That(r.kind, Is.AnyOf(RowKind.toggle, RowKind.seg, RowKind.pick), r.id);
                if (r.kind != RowKind.toggle) Assert.GreaterOrEqual(SettingsRows.IndexOf(r.opts(s), r.get(s)), 0, $"{r.id}: its default is offered");
                Assert.True(SettingsEditor.Matches(SettingsEditor.SearchText(r, s), SettingsEditor.SearchWords("flag")), $"{r.id}: searching flag finds it");
            }
        }

        [Test]
        public void TheNewFlagsSaveAndStayOutOfTheDefaults()
        {
            var s = Game.UI.Settings.Defaults();
            var store = new MemorySaveStore();
            foreach (var id in new[] { "snowTriggers", "spinBite", "grindSlow", "yeti", "treeSnow" })
            {
                Assert.False(s.Has(id), $"{id}: an old save loads and saves back as it was");
                R(id).set(s, Other(R(id), s));
            }
            string set = s.json;
            s.Save(store);
            Assert.AreEqual(set, Game.UI.Settings.Load(store).json);
            foreach (var id in new[] { "snowTriggers", "spinBite", "grindSlow", "yeti", "treeSnow" })
            {
                s[id] = "a later build's word";
                Assert.AreEqual(R(id).opts(s)[0].v, R(id).get(s), $"{id} reads as the default");
                s[id] = 3.0;
                Assert.AreEqual(R(id).opts(s)[0].v, R(id).get(s), $"{id} of another type too");
            }
        }

        // ---------------------------------------------------------------- the defaults

        [Test]
        public void NothingIsChangedOnAFreshSaveAndEveryRowNamesItsDefault()
        {
            var e = Editor();
            foreach (var r in SettingsRows.All.Where(SettingsEditor.HasDefault))
            {
                Assert.False(e.IsChanged(r), r.id);
                Assert.That(e.DefaultLine(r), Does.Match("^Default: .+"), r.id);
            }
            Assert.AreEqual("Default: 68°", e.DefaultLine(R("fov")));
            Assert.AreEqual("Default: Off", e.DefaultLine(R("grindSlow")));
            Assert.AreEqual("Default: On", e.DefaultLine(R("lineAssist")));
            Assert.AreEqual("Default: Snow day", e.DefaultLine(R("outfit.preset")));
        }

        [Test]
        public void AChangedRowSaysSoAndIsPutBack()
        {
            foreach (var r in SettingsRows.All.Where(SettingsEditor.HasDefault))
            {
                var e = Editor();
                if (r.id != "outfit.model") e.Live.Outfit["model"] = "original"; // a piece v4 can't wear reads as its default
                e.Change(r, Other(r, e.Source(r)));
                Assert.True(e.IsChanged(r), r.id);
                Assert.That(e.DefaultLine(r), Does.StartWith("Changed, put back to "), r.id);
                Assert.AreEqual(r.held ? EditResult.Held : EditResult.Saved, e.PutBack(r), r.id);
                Assert.False(e.IsChanged(r), r.id);
            }
        }

        [Test]
        public void AHeldRowIsPutBackInTheDraft()
        {
            var e = Editor();
            e.Live["shadows"] = false; // applied earlier
            e.ResetDraft();
            Assert.True(e.IsChanged(R("shadows")));
            e.PutBack(R("shadows"));
            Assert.False(e.IsChanged(R("shadows")), "it reads as the draft it shows");
            Assert.False(e.Live.on("shadows"));
            CollectionAssert.AreEqual(new[] { "shadows" }, e.Pending(), "and waits for Apply");
        }

        [Test]
        public void ThePresetPutBackKeepsTheLens()
        {
            var e = Editor();
            e.Change(R("outfit.preset"), "Neon 90s");
            Assert.AreEqual("yellow", e.Live.str("goggleLens"));
            e.PutBack(R("outfit.preset"));
            Assert.AreEqual("yellow", e.Live.str("goggleLens"), "the lens is Camera's row");
            Assert.True(e.IsChanged(R("goggleLens")), "which shows its own change");
        }

        [Test]
        public void APiecesDefaultIsOneTheBodyPickedCanWear()
        {
            var was = Game.RiderBody.RiderPieces.ModelVariants;
            try
            {
                Game.RiderBody.RiderPieces.ModelVariants = _ => (false, false);
                var e = Editor();
                e.Change(R("outfit.model"), "v4");
                foreach (var r in new[] { "head", "hands", "top", "bottom" }.Select(k => R("outfit." + k)))
                {
                    Assert.False(e.IsChanged(r), $"{r.id}: only the body was picked");
                    Assert.GreaterOrEqual(SettingsRows.IndexOf(r.opts(e.Live), e.Default(r)), 0, r.id);
                }
            }
            finally { Game.RiderBody.RiderPieces.ModelVariants = was; }
        }

        [Test]
        public void AKeyIsPutBackAlone()
        {
            var e = Editor();
            foreach (var (action, _) in Game.UI.Settings.DEFAULT_KEYS) Assert.False(e.IsSlotChanged(action, false), action);
            foreach (var (action, _) in Game.UI.Settings.DEFAULT_PAD) Assert.False(e.IsSlotChanged(action, true), action);
            e.Live.KeyMap["jump"] = new List<string> { "KeyJ" };
            e.Live.KeyMap["left"] = new List<string>();
            e.Live.PadMap["jump"] = new List<int> { 5 };
            Assert.True(e.IsSlotChanged("jump", false) && e.IsSlotChanged("left", false) && e.IsSlotChanged("jump", true));
            Assert.AreEqual("keys", e.PutBackSlot("jump", false));
            Assert.AreEqual("padKeys", e.PutBackSlot("jump", true));
            CollectionAssert.AreEqual(new[] { "Space" }, e.Live.keys("jump"));
            CollectionAssert.AreEqual(new[] { 0 }, e.Live.padKeys("jump"));
            Assert.True(e.IsSlotChanged("left", false), "the others stay as picked");
            (e.Live.KeyMap["jump"]).Add("KeyK");
            CollectionAssert.AreEqual(new[] { "Space" }, e.DefaultKeys("jump"), "the default is a copy of its own");
        }

        [Test]
        public void AllToDefaultPutsBackTheFlagsAndNothingElse()
        {
            var e = Editor();
            foreach (var r in Flags) e.Change(r, Other(r, e.Live));
            e.Change(R("fov"), 90.0);
            Assert.AreEqual("All to default", SettingsEditor.ResetLabel(SettingsRows.Flags, false));
            var whats = e.Reset(SettingsRows.Flags);
            foreach (var r in Flags) Assert.False(e.IsChanged(r), r.id);
            CollectionAssert.AreEquivalent(Flags.Select(r => r.What).Distinct(), whats.Distinct());
            Assert.AreEqual(90.0, e.Live.num("fov"));
        }

        [Test]
        public void ResetAllLeavesNothingChanged()
        {
            var e = Editor();
            foreach (var r in SettingsRows.All.Where(SettingsEditor.HasDefault)) e.Change(r, Other(r, Game.UI.Settings.Defaults()));
            e.Reset("all");
            Assert.IsEmpty(SettingsRows.All.Where(e.IsChanged).Select(r => r.id).ToArray());
        }

        // ---------------------------------------------------------------- the command line

        [TestCase("grindSlow", "-grind slow=0.4", "grind")]
        [TestCase("grindSlow", "-grind cue=0", null)] // another knob
        [TestCase("grindSlow", "-grind slow=fast", null)] // ignored, so it wins nothing
        [TestCase("lineAssist", "-lineAssist on", "lineAssist")]
        [TestCase("lineAssist", "-lineAssist pull=0.5", "lineAssist")]
        [TestCase("lineAssist", "-lineAssist rate=0.5", null)]
        [TestCase("weightDelay", "-edge off", "edge")]
        [TestCase("weightDelay", "-edge ankle=0.2", "edge")] // knobs ride the delay whatever the switch says
        [TestCase("weightDelayTime", "-edge push=40", "edge")]
        [TestCase("weightDelayTime", "-edge ankle=0.2", null)]
        [TestCase("yeti", "-yetiodds 1", "yetiodds")]
        [TestCase("treeSnow", "-unload 0", "unload")]
        [TestCase("inputView", "-inputView", "inputView")]
        [TestCase("valleyFog", "-valleyfog", "valleyfog")]
        [TestCase("roadsOnSnow", "-roadsOnSnow", "roadsOnSnow")]
        public void ARowNamesTheOptionThatWins(string id, string line, string option)
        {
            var e = Editor();
            Assert.IsNull(R(id).over(Options()), "no option, nothing over it");
            Assert.AreEqual(option, R(id).over(Options(line.Split(' '))));
            e.Live["newSnow"] = "powder"; // so the tree snow row has no note of its own
            Assert.AreEqual(option == null ? null : $"-{option} on the command line wins over this.", e.Overridden(R(id), Options(line.Split(' '))));
        }

        [Test]
        public void TreeSnowSaysWhenThereIsNoneToFall()
        {
            var e = Editor();
            Assert.IsNull(e.Overridden(R("treeSnow"), Options()), "the default day has new snow");
            e.Live["newSnow"] = "none";
            foreach (var (weather, snows) in new[] { ("scattered", false), ("few", false), ("sunnysnow", true), ("flurries", true), ("storm", true) })
            {
                e.Live["clouds"] = weather;
                Assert.AreEqual(snows, e.Overridden(R("treeSnow"), Options()) == null, weather + ": none lying, so only what falls");
            }
        }
    }
}
