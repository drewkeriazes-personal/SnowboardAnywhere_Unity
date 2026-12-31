using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// The What's new page's rules: what each card says at each kind of resort and in each state of the game, what its button
    /// does, which tags are up, what a save keeps of them, and which one a lift ride names. On a page kept from 0.4.5
    /// (fixtures/whats-new), so a new release changes nothing here; the news files themselves are NewsFileTests'.
    /// </summary>
    public class FunStuffTests
    {
        static readonly FunList News = FunList.ReadFile(NewsFileTests.Find("fixtures", "whats-new", "releases.json"));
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
            _fun = new FunState(_store, _settings, News);
        }

        static FunEntry E(string id) => News.Cards.Single(e => e.Id == id);
        /// <summary>every card but the superpipe and the lamps</summary>
        static int CanTryAtVail => News.Cards.Count - 2;
        /// <summary>the cards Vail can do from the build's own release and the one before it</summary>
        static int NewestAtVail => News.Releases.Take(2).Sum(r => r.Cards.Count(e => e.Id != "night-lights"));
        static FunWorld Vail => new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true };

        static FunWorld Breck => new FunWorld { Resort = "Breckenridge", Riding = true, Parks = true, Pipe = true, Courses = true };

        (string status, string button, FunPress press) Card(string id, FunWorld w)
        {
            var c = Of(id, w);
            return (c.Status, c.Button, c.Press);
        }

        FunCard Of(string id, FunWorld w) => _fun.Cards(w, new KeyLabels(_settings, k => k, _pad))[News.Cards.ToList().IndexOf(E(id))];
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
            Assert.That(News.Cards.Select(e => e.Release.Day ?? System.DateTime.MaxValue), Is.Ordered.Descending, "what is not out yet leads");
            CollectionAssert.AllItemsAreUnique(News.Cards.Select(e => e.Id));
            CollectionAssert.AreEqual(new[] { "FEAT-918" }, News.Releases[0].Cards.Select(e => e.Id));
            Assert.AreEqual(10, News.Releases[0].Small.Count, "and the small changes apart");
        }

        [TestCase(null), TestCase(""), TestCase("{\"releases\": [{\"version\""), TestCase("[]"), TestCase("{\"releases\": null}"),
         TestCase("{\"releases\": [{\"news\": []}]}")]
        public void APageWithNothingOnItIsEmptyAndNothingBreaks(string json)
        {
            _store.items.Clear();
            var none = new FunState(_store, _settings, FunList.Read(json));
            Assert.AreEqual((0, "", (string)null), (none.NewCount(Vail), none.Headline(Vail), none.Tip(Vail, 3)));
            none.Seen(Vail);
            Assert.IsNull(_store.getItem("funSince"), "asked again once something is out");
        }

        static string Release(string version, string day, string id) =>
            $"{{\"version\":{(version == null ? "null" : $"\"{version}\"")},\"day\":{(day == null ? "null" : $"\"{day}\"")},"
            + $"\"news\":[{{\"id\":\"{id}\",\"title\":\"{id}\",\"line\":\"It is.\",\"does\":\"nothing\"}}]}}";

        FunState FirstRun(params string[] releases)
        {
            _store.items.Clear();
            return new FunState(_store, _settings, FunList.Read($"{{\"releases\":[{string.Join(",", releases)}]}}"));
        }

        [Test]
        public void TheFirstReleaseOrNoneYetIsAllNew()
        {
            Assert.AreEqual(1, FirstRun(Release("0.4.5", "2026-12-31", "a")).NewCount(Vail));
            Assert.AreEqual("\"0.4.5\"", _store.getItem("funSince"));
            Assert.AreEqual(1, FirstRun(Release(null, null, "a")).NewCount(Vail));
            Assert.IsNull(_store.getItem("funSince"), "no release to keep yet");
        }

        [Test]
        public void AFirstRunIsNewSinceTheReleaseBeforeEvenWithAnotherOnItsDay()
        {
            var releases = new[]
            {
                Release("0.10.0", "2027-01-02", "a"), Release("0.9.0", "2026-12-31", "b"), Release("0.8.0", "2026-12-31", "c"),
            };
            var fun = FirstRun(releases);
            Assert.AreEqual(2, fun.NewCount(Vail), "0.8.0 was out before, on the same day");
            var page = $"{{\"releases\":[{string.Join(",", releases.Prepend(Release("0.11.0", "2027-01-02", "d")))}]}}";
            Assert.AreEqual(3, new FunState(_store, _settings, FunList.Read(page)).NewCount(Vail), "the next build adds its own");
            _store.setItem("funSince", "\"2026-12-31\"");
            Assert.AreEqual(3, new FunState(_store, _settings, FunList.Read($"{{\"releases\":[{string.Join(",", releases)}]}}")).NewCount(Vail),
                "a day an earlier build saved still counts by day");
        }

        [Test]
        public void EveryCardHasWordsWhereverThePageOpens()
        {
            foreach (var w in new[] { Vail, new FunWorld { Resort = "Synth" }, new FunWorld { Resort = "Vail", Loading = true } })
                foreach (var e in News.Cards)
                {
                    var c = Of(e.Id, w);
                    Assert.AreEqual(c.Press == FunPress.None, c.Button == "", e.Id);
                    if (e.Does != FunDoes.Nothing) Assert.False(c.Status == "" && c.Button == "", e.Id);
                    Assert.AreEqual(c.Press, _fun.Press(e, w), $"{e.Id}: the app does what the button says");
                }
        }

        // ---------------------------------------------------------------- places

        [Test]
        public void AResortWithoutOneSaysSoAndOffersAnother()
        {
            Assert.AreEqual(("At Vail", "Take me there", FunPress.Go), Card("terrain-parks", Vail));
            Assert.AreEqual(("No pipe at Vail. Breckenridge has one.", "Change resort", FunPress.OtherResort), Card("superpipe", Vail));
            var other = new FunWorld { Resort = "Big Sky", Pipe = true, Lamps = true };
            Assert.AreEqual(("No park at Big Sky. Breckenridge has one.", "Change resort", FunPress.OtherResort),
                Card("terrain-parks", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("superpipe", other));
            Assert.AreEqual(("At Big Sky", "Take me there", FunPress.Go), Card("night-lights", other));
            var old = new FunWorld { Resort = "Breckenridge" };
            Assert.AreEqual("No pipe at Breckenridge", Of("superpipe", old).Status, "a pack from before its pipe");
        }

        [Test]
        public void LeavingAPausedRideAsksForASecondPress()
        {
            var w = Vail;
            w.Sure = "superpipe";
            Assert.AreEqual("Press again to leave", Of("superpipe", w).Button);
            w.Parks = false;
            Assert.AreEqual("Change resort", Of("terrain-parks", w).Button, "only the one pressed");
        }

        [Test]
        public void NowhereToGoUntilTheResortHasLoadedButSwitchesWork()
        {
            var w = Vail;
            (w.Riding, w.Loading) = (false, true);
            foreach (string id in new[] { "terrain-parks", "challenge-ghosts", "gear-room" })
                Assert.AreEqual(FunPress.None, Of(id, w).Press, id);
            Assert.AreEqual(FunPress.Switch, Of("park-riders", w).Press);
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

        // ---------------------------------------------------------------- switches

        [Test]
        public void EverySwitchTurnsOnAndOffAgain()
        {
            foreach (var e in News.Cards.Where(e => e.Does == FunDoes.Switch && !e.OnAtFirst))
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

        [TestCase("snow-triggers", "Realistic only"), TestCase("line-assist", "Arcade always has it"),
         TestCase("landings", "Realistic only"), TestCase("pumping", "Realistic only"), TestCase("butters", "Realistic only"),
         TestCase("rail-turns", "Realistic only"), TestCase("snow-spins", "Realistic only")]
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

        [TestCase("butters"), TestCase("snow-spins")]
        public void AMoveMadeWithTheSwingSaysSoInClassic(string id)
        {
            _settings["snowTriggers"] = "classic";
            Assert.AreEqual(("Needs Swing or Swing + dig", "", FunPress.None), Card(id, Vail));
            Assert.AreEqual((false, ""), (IsNew(id), Key(id)));
            _settings["snowTriggers"] = "swing";
            Assert.AreEqual("", Of(id, Vail).Status);
            Assert.True(IsNew(id) && Key(id) != "");
        }

        [Test]
        public void ThePageReadLeavesNothingNewButWhatCameAfter()
        {
            _fun.CountSwitchedOn();
            Assert.True(IsNew("snow-triggers") && IsNew("line-assist"), "he never chose them");
            _fun.Seen(Vail);
            Assert.AreEqual(0, _fun.NewCount(Vail));
            _fun = new FunState(_store, _settings, News);
            Assert.AreEqual(0, _fun.NewCount(Vail), "on the next launch too");
            var lit = Vail;
            lit.Lamps = true;
            Assert.True(Of("night-lights", lit).New, "Vail's page did not show it");
            Assert.False(IsNew("snow-triggers") || IsNew("line-assist") || IsNew("mountain-sounds"));
            Assert.False(IsNew("park-riders"), "read, so no longer news");
            Assert.True(Tips().Any(t => t.StartsWith("Riders in the park")), "and still something to try");
            Assert.False(Tips().Any(t => t.StartsWith("Line assist")));
        }

        // ---------------------------------------------------------------- the tags

        [Test]
        public void AFirstRunCountsFromTheReleaseBeforeThisOne()
        {
            _store.items.Clear();
            _fun = new FunState(_store, _settings, News);
            Assert.AreEqual("\"0.4.4\"", _store.getItem("funSince"), "kept from the first launch");
            Assert.AreEqual(NewestAtVail, _fun.NewCount(Vail), "what came out before is the baseline");
            Assert.True(IsNew("rail-turns") && !IsNew("challenge-ghosts"));
            Assert.True(Tips().Any(t => t.StartsWith("Replays")), "a tip still names it");
        }

        [Test]
        public void OnlyWhatCameOutSinceIsNew()
        {
            HadThePageSince("2026-12-23");
            Assert.True(IsNew("terrain-parks"), "out that day");
            Assert.False(IsNew("replays"), "out before");
            Assert.True(IsNew("challenge-ghosts"));
            Assert.False(IsNew("night-lights"), "newer, but Vail has none");
            var w = Vail;
            w.Lamps = true;
            Assert.True(Of("night-lights", w).New);
        }

        [TestCase("\"last week\""), TestCase("5"), TestCase("not json")]
        public void ADayThatDoesNotReadStartsAgain(string saved)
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
            Assert.True(IsNew("mountain-sounds"), "nothing to press, and still news");
            Assert.AreEqual(CanTryAtVail, News.Cards.Count(e => IsNew(e.Id)));
        }

        [Test]
        public void TriedStaysTriedThroughAResetAndAnotherBuild()
        {
            _store.setItem("funTried", "[\"from-a-newer-build\"]");
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(Vail));
            _fun.Try(E("helmet-cam"));
            _fun.Try(E("helmet-cam"));
            Assert.AreEqual("[\"from-a-newer-build\",\"helmet-cam\"]", _store.getItem("funTried"));
            _fun = new FunState(_store, Game.UI.Settings.Defaults(), News);
            Assert.False(IsNew("helmet-cam"));
            Assert.AreEqual(CanTryAtVail - 1, _fun.NewCount(Vail));
        }

        [TestCase("not json"), TestCase("{\"helmet-cam\":1}"), TestCase("[1,null]")]
        public void ASaveThatIsNoListOfNamesReadsAsNothingTried(string saved)
        {
            _store.setItem("funTried", saved);
            Assert.AreEqual(CanTryAtVail, _fun.NewCount(Vail));
        }

        [Test]
        public void DoneOrSwitchedOnElsewhereIsTried()
        {
            _fun.Did(FunDoes.Gear);
            Assert.False(IsNew("gear-room"));
            _settings["camera"] = "helmet";
            _fun.CountSwitchedOn();
            _settings["camera"] = "chase";
            Assert.False(IsNew("helmet-cam"), "switched on in Settings");
            Assert.True(IsNew("park-riders"));
            Assert.AreEqual(CanTryAtVail - 3, _fun.NewCount(Vail), "two of the cards are the gear room's");
        }

        [Test]
        public void TheTagsAreInTheSavesFile()
        {
            _fun.Try(E("replays"));
            string dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                var files = new FileSaveStore(Path.Combine(dir, "saves"));
                files.setItem("funTried", _store.getItem("funTried"));
                SavesIO.Export(files, Path.Combine(dir, "out"));
                StringAssert.Contains("\"funTried\":[\"replays\"]", File.ReadAllText(Directory.GetFiles(Path.Combine(dir, "out")).Single()));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void TheCountIsSilentAtNone() => Assert.AreEqual(("3 new", ""), (FunState.CountText(3), FunState.CountText(0)));

        // ---------------------------------------------------------------- what the page and the menu's link list

        [Test]
        public void LampsAreListedOnlyWhereThereAreSome()
        {
            Assert.False(Of("night-lights", Vail).Shown);
            var w = Vail;
            w.Lamps = true;
            Assert.True(Of("night-lights", w).Shown);
            Assert.True(Of("superpipe", Vail).Shown, "Breckenridge has one to go to");
        }

        [Test]
        public void AReleaseIsHeadedByItsVersionAndDay()
        {
            Assert.AreEqual("0.4.5  ·  DEC 31", News.Releases[0].Heading);
            Assert.AreEqual("COMING IN THE NEXT VERSION", FunList.Read($"{{\"releases\":[{Release(null, null, "a")}]}}").Releases[0].Heading);
        }

        [Test]
        public void TheMenusLinkNamesTheNewestUntriedAndNeverGoesBlank()
        {
            Assert.AreEqual("Try outfits on  ·  Turn on rails  ·  Spin on the snow", _fun.Headline(Vail));
            _fun.Try(E("challenge-ghosts"));
            Assert.AreEqual("Try outfits on  ·  Turn on rails  ·  Spin on the snow", _fun.Headline(Vail));
            foreach (var e in News.Cards) _fun.Try(e);
            Assert.AreEqual("Try outfits on  ·  Turn on rails  ·  Spin on the snow", _fun.Headline(Vail), "all tried: the page's first");
            _store.items.Clear();
            _fun.Seen(Vail);
            Assert.AreEqual("Try outfits on  ·  Riders in the park  ·  Challenge ghosts", _fun.Headline(Breck), "all read: what is left to try");
        }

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
            _settings.KeyMap["replay"] = new List<string>();
            Assert.AreEqual("", Key("replays"), "unbound");
        }

        [TestCase("rail-turns", "1 or 3 on a rail"), TestCase("snow-spins", "X with 1 or 3"), TestCase("snow-triggers", "1 and 3 on snow"),
         TestCase("butters", "Q or Z, then 1 or 3")]
        public void AMoveWithTheTriggersNamesTheirKeys(string id, string line) => Assert.AreEqual(line, Key(id));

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
            StringAssert.StartsWith(News.Cards[0].Title + ": ", tips[0]);
            StringAssert.StartsWith(News.Cards[1].Title + ": ", tips[1], "another launch starts further on");
            Assert.True(tips.Any(t => t.StartsWith("Line assist: now on by default")), "the sentence runs on in lower case");
            StringAssert.EndsWith("Pause > What's new", tips[0]);
            Assert.True(tips.Any(t => t.StartsWith("Replays")), "he can watch once he is off the lift");
            Assert.False(tips.Any(t => t.StartsWith("Superpipe") || t.StartsWith("Night lights")),
                "not here");
            foreach (var e in News.Cards.Where(e => e.Id != "superpipe" && e.Id != "night-lights")) _fun.Try(e);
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
