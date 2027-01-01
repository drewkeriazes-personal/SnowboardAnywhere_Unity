using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// The What's new page alone, on a virtual keyboard and pad: every card is one stop, Enter and A press its button, the tag
    /// goes once it is tried, the keys named follow the device, and Esc gives the menu under it back.
    /// </summary>
    public sealed class FunSheetTests : InputTestFixture
    {
        Gamepad _pad;
        Keyboard _keys;
        GameObject _go;
        VisualElement _root, _under;
        FunList _news;
        FunState _state;
        FunSheet _sheet;
        readonly List<string> _pressed = new List<string>();
        int _closed, _asked;

        public override void Setup()
        {
            base.Setup();
            _keys = InputSystem.AddDevice<Keyboard>();
            _pad = InputSystem.AddDevice<Gamepad>();
            _pad.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            _go = new GameObject("Fun stuff test");
            var doc = _go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            _root = doc.rootVisualElement;
            _root.style.width = 1280; _root.style.height = 720;
            Viewport.Track(_root);
            _under = new VisualElement();
            _root.Add(_under);

            yield return OpenOn(Shipped, "2026-11-30"); // he has had the page since before all of it came out
        }

        /// <summary>a page kept from 0.4.5, so a new release changes nothing here</summary>
        internal static FunList Shipped =>
            FunList.ReadFile(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "whats-new", "releases.json")));

        IEnumerator OpenOn(FunList news, string since)
        {
            if (_sheet?.IsOpen == true) _sheet.Close();
            _news = news;
            var settings = Settings.Defaults();
            var store = new MemorySaveStore();
            store.setItem(FunState.SinceKey, $"\"{since}\"");
            _state = new FunState(store, settings, news);
            var labels = new KeyLabels(settings, k => k);
            var world = new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true };
            _pressed.Clear();
            _closed = 0;
            _sheet = new FunSheet(news)
            {
                Cards = () => { _asked++; return _state.Cards(world, labels); },
                Pressed = e => { _pressed.Add(e.Id); _state.Try(e); _sheet.Fill(); }, FlagsPressed = () => _pressed.Add("flags"),
            };
            _sheet.Open(_under, "Vail", false, () => _closed++);
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            Object.Destroy(_go);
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

        VisualElement Card(string id) => _sheet.el.Q("fun-" + id);

        [UnityTest]
        public IEnumerator DownWalksEveryCardInOrderAndEachIsInView()
        {
            var walked = new List<string>();
            var want = _news.Releases.SelectMany(r => r.Cards.Concat(r.Small)).Where(e => e.Id != "night-lights")
                .Select(e => "fun-" + e.Id).ToList();
            for (int i = 0; i < want.Count; i++)
            {
                var f = _sheet.nav.focused;
                walked.Add(f.name);
                yield return null;
                var view = f.GetFirstAncestorOfType<ScrollView>().contentViewport.worldBound;
                Assert.GreaterOrEqual(f.worldBound.yMin, view.yMin - 1.5f, f.name);
                Assert.LessOrEqual(f.worldBound.yMax, view.yMax + 1.5f, f.name);
                yield return Tap(_keys.downArrowKey);
            }
            CollectionAssert.AreEqual(want, walked, "all of it is new to him, and Vail has no lamps");
        }

        bool IsShown(string name) => _sheet.el.Q(name) is VisualElement e && NavScreen.Shown(e);

        [UnityTest]
        public IEnumerator AnOlderReleaseIsOneRowThatOpensOnAPress()
        {
            yield return OpenOn(Shipped, "2026-12-31");
            Assert.True(IsShown("fun-FEAT-918") && IsShown("fun-rail-turns"), "the two newest stand open");
            Assert.False(IsShown("release-0.4.4") || IsShown("fun-superpipe"));
            var row = _sheet.el.Q("release-0.3.40");
            StringAssert.Contains("Superpipe", string.Join(" ", row.Query<Label>().ToList().Select(l => l.text)));
            _sheet.nav.Focus(row);
            StringAssert.Contains("Open", HintText);
            yield return Tap(_keys.enterKey);
            Assert.AreSame(Card("superpipe"), _sheet.nav.focused, "on to what it holds");
            Assert.False(IsShown("release-0.3.40"));
            Assert.AreEqual("Change resort", Card("superpipe").Q<Button>().text, "drawn as it stands");
            _sheet.Close();
            _sheet.Open(_under, "Vail", true, () => { });
            Assert.True(IsShown("fun-superpipe"), "back from Feature flags as he left it");
            _sheet.Close();
            _sheet.Open(_under, "Vail", false, () => { });
            Assert.False(IsShown("fun-superpipe"), "shut again the next time");
        }

        [UnityTest]
        public IEnumerator AReleaseWithSomethingNewStandsOpen()
        {
            yield return OpenOn(Shipped, "2026-12-28");
            Assert.True(IsShown("fun-pumping"));
            Assert.False(IsShown("fun-superpipe"), "out before he had the page");
            _state.Seen(new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true });
            _sheet.Fill();
            Assert.True(IsShown("fun-pumping"), "read, and still not shut under him");
        }

        [UnityTest]
        public IEnumerator APageWithNothingOutHasItsLinkAlone()
        {
            yield return OpenOn(FunList.Read(null), "2026-12-31");
            Assert.AreEqual("fun-flags", _sheet.nav.focused.name);
        }

        [UnityTest]
        public IEnumerator TheFocusStartsOnTheFirstThingThisResortHas()
        {
            const string lamps = "{\"id\":\"a\",\"title\":\"A\",\"line\":\"A.\",\"does\":\"lamps\"}";
            const string small = "{\"id\":\"b\",\"title\":\"B\",\"line\":\"B.\"}";
            const string page = "{\"releases\":[{\"version\":\"0.5.0\",\"day\":\"2027-01-02\",\"news\":[" + lamps + "," + small + "]}]}";
            yield return OpenOn(FunList.Read(page), "2026-12-31");
            Assert.AreEqual("fun-b", _sheet.nav.focused.name, "Vail has no lamps");
            Assert.AreEqual("Move Back", HintText, "a small change has nothing to press");
            yield return Tap(_keys.enterKey);
            Assert.IsEmpty(_pressed);
        }

        [UnityTest]
        public IEnumerator FeatureFlagsIsOnePressUpFromTheFirstCard()
        {
            yield return Tap(_keys.upArrowKey);
            Assert.AreEqual("fun-flags", _sheet.nav.focused.name);
            StringAssert.Contains("Open", HintText);
            yield return Tap(_keys.enterKey);
            CollectionAssert.AreEqual(new[] { "flags" }, _pressed);
        }

        [UnityTest]
        public IEnumerator EnterAndAPressTheCardOnceAndItsTagGoes()
        {
            const string id = "line-assist";
            _sheet.nav.Focus(Card(id));
            var tag = Card(id).Q(className: "tag");
            Assert.AreEqual(DisplayStyle.Flex, tag.style.display.value);
            yield return Tap(_keys.enterKey);
            CollectionAssert.AreEqual(new[] { id }, _pressed);
            Assert.AreEqual(DisplayStyle.None, tag.style.display.value);
            yield return Tap(_pad.buttonSouth);
            Assert.AreEqual(2, _pressed.Count);
        }

        string HintText => string.Join(" ", _sheet.el.Query<Label>(className: "hint-text").ToList().Select(l => l.text));

        [UnityTest]
        public IEnumerator TheHintSaysWhatTheButtonDoesAndTheGameIsReadOnceAFill()
        {
            _sheet.nav.Focus(Card("line-assist"));
            StringAssert.Contains("Turn off", HintText);
            _sheet.nav.Focus(Card("terrain-parks"));
            StringAssert.Contains("Take me there", HintText);
            _asked = 0;
            _sheet.Fill();
            Assert.AreEqual(1, _asked);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ACardWithNoButtonDoesNothing()
        {
            _sheet.nav.Focus(Card("mountain-sounds"));
            Assert.AreEqual(DisplayStyle.None, Card("mountain-sounds").Q<Button>().style.display.value);
            Assert.AreEqual("Move Back", HintText);
            yield return Tap(_keys.enterKey);
            Assert.IsEmpty(_pressed);
        }

        [UnityTest]
        public IEnumerator TheKeysNamedFollowTheDevice()
        {
            var line = Card("replays").Q<Label>(className: "keyline");
            yield return Tap(_keys.downArrowKey);
            Assert.AreEqual("K opens it while you ride", line.text);
            yield return Tap(_pad.dpad.down);
            Assert.AreNotEqual("K opens it while you ride", line.text);
        }

        [UnityTest]
        public IEnumerator EscGivesTheKeysBackAndItOpensAtTheTopAgain()
        {
            yield return Tap(_keys.downArrowKey);
            yield return Tap(_keys.escapeKey);
            Assert.False(_sheet.IsOpen);
            Assert.AreEqual(1, _closed);
            Assert.IsNull(MenuNav.top);
            _sheet.Open(_under, "Vail", false, () => { });
            Assert.AreSame(Card(_news.Cards[0].Id), _sheet.nav.focused);
            _sheet.nav.Focus(Card("helmet-cam"));
            _sheet.Close();
            _sheet.Open(_under, "Vail", true, () => { });
            Assert.AreSame(Card("helmet-cam"), _sheet.nav.focused, "back from Feature flags");
        }
    }
}
