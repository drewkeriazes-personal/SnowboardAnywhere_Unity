using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// The Fun stuff page's rules: what each card says at each kind of resort and in each state of the game, what its button
    /// does, which tags are up, what a save keeps of them, and which one a lift ride names.
    /// </summary>
    public class FunStuffTests
    {
        MemorySaveStore _store;
        Game.UI.Settings _settings;
        FunState _fun;

        [SetUp]
        public void Fresh()
        {
            _store = new MemorySaveStore();
            _settings = Game.UI.Settings.Defaults();
            _fun = new FunState(_store, _settings);
        }

        static FunEntry E(string id) => FunList.All.Single(e => e.Id == id);
        static int CanTry => FunList.All.Count(e => e.Does != FunDoes.Nothing);
        static FunWorld Vail => new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true };

        (string status, string button, FunPress press) Card(string id, FunWorld w)
        {
            var c = _fun.Card(E(id), w);
            return (c.Status, c.Button, c.Press);
        }

        sealed class Pad : IPadGlyphs
        {
            public bool InUse { get; set; }
            public string Glyph(int button) => $"B{button}";
        }

        // ---------------------------------------------------------------- the list

        [Test]
        public void TheListIsNewestFirstWithOneIdEachAndRowsThatExist()
        {
            Assert.That(FunList.All.Select(e => e.Day), Is.Ordered.Descending);
            CollectionAssert.AllItemsAreUnique(FunList.All.Select(e => e.Id));
            foreach (var e in FunList.All.Where(e => e.Does == FunDoes.Switch))
            {
                var row = SettingsRows.ById(e.Row);
                Assert.NotNull(row, e.Id);
                if (row.opts == null) continue;
                Assert.GreaterOrEqual(SettingsRows.IndexOf(row.opts(_settings), e.On), 0, $"{e.Id}: on is offered");
                Assert.GreaterOrEqual(SettingsRows.IndexOf(row.opts(_settings), e.Off), 0, $"{e.Id}: off is offered");
            }
        }

        [Test]
        public void EveryCardHasWordsWhereverThePageOpens()
        {
            foreach (var w in new[] { Vail, new FunWorld { Resort = "Synth" }, new FunWorld { Resort = "Vail", Loading = true } })
                foreach (var e in FunList.All)
                {
                    var c = _fun.Card(e, w);
                    Assert.AreEqual(c.Press == FunPress.None, c.Button == "", e.Id);
                    Assert.False(c.Status == "" && c.Button == "", e.Id);
                }
        }

        // ---------------------------------------------------------------- places

        [Test]
        public void AResortWithoutOneSaysSoAndOffersAnother()
        {
            Assert.AreEqual(("At Vail", "Take me there", FunPress.Go), Card("terrain-parks", Vail));
            Assert.AreEqual(("No pipe at Vail", "Change resort", FunPress.OtherResort), Card("superpipe", Vail));
            Assert.AreEqual(("No lit runs at Vail", "", FunPress.None), Card("night-lights", Vail));
            var other = new FunWorld { Resort = "Big Sky", Pipe = true, Lamps = true };
            Assert.AreEqual(("No park at Big Sky", "Change resort", FunPress.OtherResort), Card("terrain-parks", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("superpipe", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("night-lights", other));
            Assert.AreEqual(("No courses at Big Sky", "Change resort", FunPress.OtherResort), Card("time-trials", other));
        }

        [Test]
        public void NowhereToGoUntilTheResortHasLoadedButSwitchesWork()
        {
            var w = Vail;
            (w.Riding, w.Loading) = (false, true);
            foreach (string id in new[] { "terrain-parks", "outrun", "gear-room", "map-drop" })
                Assert.AreEqual(FunPress.None, _fun.Card(E(id), w).Press, id);
            Assert.AreEqual(FunPress.Switch, _fun.Card(E("skis"), w).Press);
            Assert.AreEqual(FunPress.Go, _fun.Card(E("more-resorts"), w).Press, "the picker needs no resort");
        }

        [Test]
        public void TheReplayNeedsARideAndSaysWhyItCannotOpen()
        {
            var w = Vail;
            Assert.AreEqual(("", "Watch", FunPress.Go), Card("replays", w));
            w.ReplayBlocked = "not on a lift";
            Assert.AreEqual(("not on a lift", "", FunPress.None), Card("replays", w));
            (w.Riding, w.ReplayBlocked) = (false, null);
            Assert.AreEqual(FunPress.None, _fun.Card(E("replays"), w).Press, "the main menu");
        }

        [Test]
        public void ARunningOutrunSaysSo()
        {
            var w = Vail;
            w.OutrunRunning = true;
            Assert.AreEqual(("Running now", "Start again", FunPress.Go), Card("outrun", w));
        }

        // ---------------------------------------------------------------- switches

        [Test]
        public void EverySwitchTurnsOnAndOffAgain()
        {
            foreach (var e in FunList.All.Where(e => e.Does == FunDoes.Switch && !e.OnAtFirst))
            {
                Assert.AreEqual(("Off", "Turn on", FunPress.Switch), Card(e.Id, Vail), e.Id);
                CollectionAssert.IsNotEmpty(_fun.Flip(e), e.Id);
                Assert.AreEqual(("On", "Turn off", FunPress.Switch), Card(e.Id, Vail), e.Id);
                _fun.Flip(e);
                Assert.False(_fun.IsOn(e), e.Id);
            }
        }

        [Test]
        public void ChallengeGhostsNeedsTheGatesAndLeavesThemOut()
        {
            var e = E("challenge-ghosts");
            _settings["ghostAbilities"] = true;
            Assert.False(_fun.IsOn(e), "no gates, no ghost to race");
            CollectionAssert.AreEqual(new[] { "timeTrials" }, _fun.Flip(e), "only what was off is applied");
            Assert.True(_fun.IsOn(e));
            CollectionAssert.AreEqual(new[] { "ghostAbilities" }, _fun.Flip(e));
            Assert.True(_settings.on("timeTrials"), "the gates stay as they are");
        }

        [Test]
        public void WhatIsOnFromTheStartOnlyWantsItsTagPutAway()
        {
            Assert.AreEqual(("On", "Got it", FunPress.Seen), Card("snow-triggers", Vail));
            _fun.CountSwitchedOn();
            Assert.True(_fun.IsNew(E("snow-triggers")), "he never chose it");
            _fun.Try(E("snow-triggers"));
            Assert.AreEqual(("On", "Turn off", FunPress.Switch), Card("snow-triggers", Vail));
            _settings["jumpMode"] = "arcade";
            StringAssert.Contains("Realistic only", _fun.Card(E("snow-triggers"), Vail).Status);
        }

        // ---------------------------------------------------------------- the tags

        [Test]
        public void AFirstRunHasEverythingNewButWhatCannotBeTried()
        {
            Assert.AreEqual(CanTry, _fun.NewCount);
            Assert.False(_fun.IsNew(E("mountain-sounds")));
            _fun.Try(E("mountain-sounds"));
            Assert.IsEmpty(_store.items);
        }

        [Test]
        public void TriedStaysTriedThroughAResetAndAnotherBuild()
        {
            _store.setItem("funTried", "[\"from-a-newer-build\"]");
            Assert.AreEqual(CanTry, _fun.NewCount);
            _fun.Try(E("skis"));
            _fun.Try(E("skis"));
            Assert.AreEqual("[\"from-a-newer-build\",\"skis\"]", _store.getItem("funTried"));
            var again = new FunState(_store, Game.UI.Settings.Defaults());
            Assert.False(again.IsNew(E("skis")));
            Assert.AreEqual(CanTry - 1, again.NewCount);
        }

        [TestCase("not json"), TestCase("{\"skis\":1}"), TestCase("[1,null]")]
        public void ASaveThatIsNoListOfNamesReadsAsNothingTried(string saved)
        {
            _store.setItem("funTried", saved);
            Assert.AreEqual(CanTry, _fun.NewCount);
        }

        [Test]
        public void DoneOrSwitchedOnElsewhereIsTried()
        {
            _fun.Did(FunDoes.Outrun);
            Assert.False(_fun.IsNew(E("outrun")));
            _fun.Did(FunDoes.Switch);
            _settings["discipline"] = "ski";
            _fun.CountSwitchedOn();
            _settings["discipline"] = "board";
            Assert.False(_fun.IsNew(E("skis")), "switched on in Settings");
            Assert.True(_fun.IsNew(E("helmet-cam")));
            Assert.AreEqual(CanTry - 2, _fun.NewCount);
        }

        [Test]
        public void TheTagsAreInTheSavesFile()
        {
            _fun.Try(E("outrun"));
            string dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                var files = new FileSaveStore(Path.Combine(dir, "saves"));
                files.setItem("funTried", _store.getItem("funTried"));
                SavesIO.Export(files, Path.Combine(dir, "out"));
                StringAssert.Contains("\"funTried\":[\"outrun\"]", File.ReadAllText(Directory.GetFiles(Path.Combine(dir, "out")).Single()));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void TheCountIsSilentAtNone() => Assert.AreEqual(("3 new", ""), (FunState.CountText(3), FunState.CountText(0)));

        // ---------------------------------------------------------------- the keys named

        [Test]
        public void ACardNamesTheKeyBoundNowAndNoneThatIsNot()
        {
            var pad = new Pad();
            var keys = new KeyLabels(_settings, k => k, pad);
            Assert.AreEqual("C changes the camera", FunState.KeyLine(E("helmet-cam"), keys));
            Assert.AreEqual("1 and 3 on snow", FunState.KeyLine(E("snow-triggers"), keys));
            Assert.AreEqual("", FunState.KeyLine(E("superpipe"), keys), "no key of its own");
            pad.InUse = true;
            Assert.AreEqual("B12 changes the camera", FunState.KeyLine(E("helmet-cam"), keys));
            pad.InUse = false;
            _settings.obj("keys")["camera"] = new List<object>();
            Assert.AreEqual("", FunState.KeyLine(E("helmet-cam"), keys), "unbound");
        }

        // ---------------------------------------------------------------- the lift tip

        [Test]
        public void TipsGoRoundTheUntriedThingsThisResortHas()
        {
            var w = Vail;
            w.ReplayBlocked = "not on a lift";
            var tips = Enumerable.Range(0, 40).Select(i => _fun.Tip(w, i)).Distinct().ToList();
            StringAssert.StartsWith("Challenge ghosts: race a ghost that fights back.", tips[0]);
            StringAssert.EndsWith("Pause > Fun stuff", tips[0]);
            Assert.True(tips.Any(t => t.StartsWith("Replays")), "he can watch once he is off the lift");
            Assert.False(tips.Any(t => t.StartsWith("Superpipe") || t.StartsWith("Night lights") || t.StartsWith("New sounds")),
                "not here, or nothing to try");
            foreach (var e in FunList.All.Where(e => e.Id != "superpipe" && e.Id != "night-lights")) _fun.Try(e);
            Assert.IsNull(_fun.Tip(w, 0), "nothing left here");
        }

        [Test]
        public void TheSwitchStopsTheTips()
        {
            var row = SettingsRows.ById("liftTips");
            Assert.AreEqual(true, row.get(_settings), "on until switched off");
            Assert.False(_settings.json.Contains("liftTips"));
            row.set(_settings, false);
            Assert.IsNull(_fun.Tip(Vail, 0));
            _settings.Save(_store);
            Assert.False(Game.UI.Settings.Load(_store).LiftTips);
        }
    }
}
