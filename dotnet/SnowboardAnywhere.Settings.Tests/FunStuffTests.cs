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
        Pad _pad;

        [SetUp]
        public void Fresh()
        {
            _store = new MemorySaveStore();
            _settings = Game.UI.Settings.Defaults();
            _pad = new Pad();
            HadThePageSince("2026-11-30");
        }

        /// <summary>a player whose first launch with the page was after that day's release: all of the list came out since</summary>
        void HadThePageSince(string day)
        {
            _store.setItem("funSince", $"\"{day}\"");
            _fun = new FunState(_store, _settings);
        }

        static FunEntry E(string id) => FunList.All.Single(e => e.Id == id);
        /// <summary>every card but New sounds, the superpipe and the lamps</summary>
        static int CanTryAtVail => FunList.All.Count - 3;
        /// <summary>the newest release's cards that Vail can do, and those not out yet</summary>
        static int NewestAtVail => FunList.All.Count(e => (e.Day == null || e.Day == FunList.All.Max(x => x.Day)) && e.Id != "night-lights");
        static FunWorld Vail => new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true };

        (string status, string button, FunPress press) Card(string id, FunWorld w)
        {
            var c = Of(id, w);
            return (c.Status, c.Button, c.Press);
        }

        FunCard Of(string id, FunWorld w) => _fun.Cards(w, new KeyLabels(_settings, k => k, _pad))[FunList.All.ToList().IndexOf(E(id))];
        bool IsNew(string id) => Of(id, Vail).New;
        string Key(string id) => Of(id, Vail).Key;

        sealed class Pad : IPadGlyphs
        {
            public bool InUse { get; set; }
            public string Glyph(int button) => $"B{button}";
        }

        // ---------------------------------------------------------------- the list

        [Test]
        public void TheListIsNewestFirstWithOneIdEachAndRowsThatExist()
        {
            Assert.That(FunList.All.Select(e => e.Day ?? System.DateTime.MaxValue), Is.Ordered.Descending, "what is not out yet leads");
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
                    var c = Of(e.Id, w);
                    Assert.AreEqual(c.Press == FunPress.None, c.Button == "", e.Id);
                    Assert.False(c.Status == "" && c.Button == "", e.Id);
                    Assert.AreEqual(c.Press, _fun.Press(e, w), $"{e.Id}: the app does what the button says");
                }
        }

        // ---------------------------------------------------------------- places

        [Test]
        public void AResortWithoutOneSaysSoAndOffersAnother()
        {
            Assert.AreEqual(("At Vail", "Take me there", FunPress.Go), Card("terrain-parks", Vail));
            Assert.AreEqual(("No pipe at Vail. Breckenridge has one.", "Change resort", FunPress.OtherResort), Card("superpipe", Vail));
            Assert.AreEqual(("No lit runs at Vail", "", FunPress.None), Card("night-lights", Vail));
            var other = new FunWorld { Resort = "Big Sky", Pipe = true, Lamps = true };
            Assert.AreEqual(("No park at Big Sky. Breckenridge has one.", "Change resort", FunPress.OtherResort),
                Card("terrain-parks", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("superpipe", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("night-lights", other));
            Assert.AreEqual(("No courses at Big Sky", "Change resort", FunPress.OtherResort),
                Card("time-trials", other), "none checked, none named");
            var old = new FunWorld { Resort = "Breckenridge" };
            Assert.AreEqual("No pipe at Breckenridge", Of("superpipe", old).Status, "a pack from before its pipe");
        }

        [Test]
        public void LeavingAPausedRideAsksForASecondPress()
        {
            var w = Vail;
            w.Sure = "superpipe";
            Assert.AreEqual("Press again to leave", Of("superpipe", w).Button);
            Assert.AreEqual("Change resort", Of("more-resorts", w).Button, "only the one pressed");
            w.Sure = "more-resorts";
            Assert.AreEqual(("You are at Vail", "Press again to leave", FunPress.Go), Card("more-resorts", w));
        }

        [Test]
        public void NowhereToGoUntilTheResortHasLoadedButSwitchesWork()
        {
            var w = Vail;
            (w.Riding, w.Loading) = (false, true);
            foreach (string id in new[] { "terrain-parks", "outrun", "gear-room", "map-drop" })
                Assert.AreEqual(FunPress.None, Of(id, w).Press, id);
            Assert.AreEqual(FunPress.Switch, Of("skis", w).Press);
            Assert.AreEqual(FunPress.Go, Of("more-resorts", w).Press, "the picker needs no resort");
        }

        [Test]
        public void TheReplayNeedsARideAndSaysWhyItCannotOpen()
        {
            var w = Vail;
            Assert.AreEqual(("", "Watch", FunPress.Go), Card("replays", w));
            w.ReplayBlocked = "not on a lift";
            Assert.AreEqual(("not on a lift", "", FunPress.None), Card("replays", w));
            (w.Riding, w.ReplayBlocked) = (false, null);
            Assert.AreEqual(FunPress.None, Of("replays", w).Press, "the main menu");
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
                string on = e.Then == FunDoes.Nothing ? "Turn on" : "Turn on and race";
                Assert.AreEqual(("Off", on, FunPress.Switch), Card(e.Id, Vail), e.Id);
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
        public void ChallengeNeedsACourseToGoToButTurnsOffAnywhere()
        {
            var w = new FunWorld { Resort = "Big Sky" };
            Assert.AreEqual(("No courses at Big Sky", "Change resort", FunPress.OtherResort), Card("challenge-ghosts", w));
            w.Loading = true;
            Assert.AreEqual(FunPress.None, Of("challenge-ghosts", w).Press, "nowhere to go yet");
            _fun.Flip(E("challenge-ghosts"));
            Assert.AreEqual(("On", "Turn off", FunPress.Switch), Card("challenge-ghosts", w));
        }

        [Test]
        public void SwingAloneIsOnToo()
        {
            Assert.AreEqual(("On", "Turn off", FunPress.Switch), Card("snow-triggers", Vail));
            _settings["snowTriggers"] = "swing";
            Assert.AreEqual("On", Of("snow-triggers", Vail).Status);
            _fun.Flip(E("snow-triggers"));
            Assert.AreEqual("classic", _settings["snowTriggers"]);
            Assert.AreEqual("Off", Of("snow-triggers", Vail).Status);
            _fun.Flip(E("snow-triggers"));
            Assert.AreEqual("dig", _settings["snowTriggers"]);
        }

        [TestCase("snow-triggers", "Realistic only"), TestCase("line-assist", "Arcade always has it")]
        public void ArcadeRidesItsOwnWaySoTheCardOnlySaysSo(string id, string why)
        {
            Assert.True(IsNew(id));
            Assert.True(Tips().Any(t => t.StartsWith(E(id).Title)));
            _settings["jumpMode"] = "arcade";
            var c = Of(id, Vail);
            StringAssert.Contains(why, c.Status);
            Assert.AreEqual((false, "", "", FunPress.None), (c.New, c.Button, c.Key, c.Press));
            Assert.False(Tips().Any(t => t.StartsWith(E(id).Title)));
            _fun.Seen(Vail);
            _settings["jumpMode"] = "real";
            Assert.True(IsNew(id), "back in Realistic he still has it to see");
        }

        [Test]
        public void WhatIsOnFromTheStartIsNewOnlyUntilThePageIsRead()
        {
            _fun.CountSwitchedOn();
            Assert.True(IsNew("snow-triggers") && IsNew("line-assist"), "he never chose them");
            _fun.Seen(Vail);
            Assert.False(IsNew("snow-triggers") || IsNew("line-assist"));
            Assert.True(IsNew("skis"), "this one he can still try");
        }

        // ---------------------------------------------------------------- the tags

        [Test]
        public void AFirstRunCountsFromTheNewestRelease()
        {
            _store.items.Clear();
            _fun = new FunState(_store, _settings);
            var newest = FunList.All.Max(e => e.Day).Value;
            Assert.AreEqual($"\"{newest:yyyy-MM-dd}\"", _store.getItem("funSince"), "kept from the first launch");
            Assert.AreEqual(NewestAtVail, _fun.NewCount(Vail), "what came out before is the baseline");
            Assert.True(IsNew("challenge-ghosts") && !IsNew("outrun"));
            Assert.True(Tips().Any(t => t.StartsWith("Outrun")), "a tip still names it");
        }

        [Test]
        public void OnlyWhatCameOutSinceIsNew()
        {
            HadThePageSince("2026-12-23");
            Assert.True(IsNew("terrain-parks"), "out that day");
            Assert.False(IsNew("other-riders"), "out before");
            Assert.True(IsNew("challenge-ghosts"));
            Assert.False(IsNew("night-lights"), "newer, but Vail has none");
            var w = Vail;
            w.Lamps = true;
            Assert.True(Of("night-lights", w).New);
        }

        [TestCase("\"last week\""), TestCase("5"), TestCase("not json")]
        public void ADayThatDoesNotReadStartsAgainFromTheNewest(string saved)
        {
            _store.setItem("funSince", saved);
            Assert.AreEqual(NewestAtVail, _fun.NewCount(Vail));
        }

        [Test]
        public void TheCountIsTheTagsAndWaitsForNoRide()
        {
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(Vail));
            var menu = Vail;
            menu.Riding = false;
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(menu), "a replay needs a ride first, and is news before it");
            Assert.False(IsNew("mountain-sounds"));
            Assert.AreEqual(CanTryAtVail, FunList.All.Count(e => IsNew(e.Id)));
        }

        [Test]
        public void TriedStaysTriedThroughAResetAndAnotherBuild()
        {
            _store.setItem("funTried", "[\"from-a-newer-build\"]");
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(Vail));
            _fun.Try(E("skis"));
            _fun.Try(E("skis"));
            Assert.AreEqual("[\"from-a-newer-build\",\"skis\"]", _store.getItem("funTried"));
            _fun = new FunState(_store, Game.UI.Settings.Defaults());
            Assert.False(IsNew("skis"));
            Assert.AreEqual(CanTryAtVail - 1, _fun.NewCount(Vail));
        }

        [TestCase("not json"), TestCase("{\"skis\":1}"), TestCase("[1,null]")]
        public void ASaveThatIsNoListOfNamesReadsAsNothingTried(string saved)
        {
            _store.setItem("funTried", saved);
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(Vail));
        }

        [Test]
        public void DoneOrSwitchedOnElsewhereIsTried()
        {
            _fun.Did(FunDoes.Outrun);
            Assert.False(IsNew("outrun"));
            _settings["discipline"] = "ski";
            _fun.CountSwitchedOn();
            _settings["discipline"] = "board";
            Assert.False(IsNew("skis"), "switched on in Settings");
            Assert.True(IsNew("helmet-cam"));
            Assert.AreEqual(CanTryAtVail - 2, _fun.NewCount(Vail));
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
            Assert.AreEqual("K opens it while you ride", Key("replays"));
            Assert.AreEqual("1 and 3 on snow", Key("snow-triggers"));
            Assert.AreEqual("", Key("superpipe"), "no key of its own");
            _pad.InUse = true;
            Assert.AreEqual("B8 opens it while you ride", Key("replays"));
            _pad.InUse = false;
            _settings.obj("keys")["replay"] = new List<object>();
            Assert.AreEqual("", Key("replays"), "unbound");
        }

        [Test]
        public void ASwitchNamesItsKeyOnlyWhileOnAndAPadNeverSeesTheKeyboards()
        {
            Assert.AreEqual(("", ""), (Key("challenge-ghosts"), Key("helmet-cam")), "both off");
            _fun.Flip(E("challenge-ghosts"));
            _fun.Flip(E("helmet-cam"));
            Assert.AreEqual(("T goes to the nearest course", "C changes the camera"), (Key("challenge-ghosts"), Key("helmet-cam")));
            _pad.InUse = true;
            Assert.AreEqual(("", "B12 changes the camera"), (Key("challenge-ghosts"), Key("helmet-cam")), "no button goes to a course");
        }

        // ---------------------------------------------------------------- the lift tip

        List<string> Tips() => Enumerable.Range(0, 40).Select(i => _fun.Tip(Vail, i)).Distinct().ToList();

        [Test]
        public void TipsGoRoundTheUntriedThingsThisResortHas()
        {
            var w = Vail;
            w.ReplayBlocked = "not on a lift";
            var tips = Enumerable.Range(0, 40).Select(i => _fun.Tip(w, i)).Distinct().ToList();
            Assert.AreEqual(CanTryAtVail, tips.Count);
            StringAssert.StartsWith("Line assist: your rider holds", tips[0]);
            StringAssert.StartsWith("Challenge ghosts: set a time", tips[1], "another launch starts further on");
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
