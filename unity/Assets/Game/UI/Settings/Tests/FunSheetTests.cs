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
    /// The Fun stuff page alone, on a virtual keyboard and pad: every card is one stop, Enter and A press its button, the tag
    /// goes once it is tried, the keys named follow the device, and Esc gives the menu under it back.
    /// </summary>
    public sealed class FunSheetTests : InputTestFixture
    {
        Gamepad _pad;
        Keyboard _keys;
        GameObject _go;
        VisualElement _root, _under;
        FunState _state;
        FunSheet _sheet;
        readonly List<string> _pressed = new List<string>();
        int _closed;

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

            var settings = Settings.Defaults();
            _state = new FunState(new MemorySaveStore(), settings);
            var labels = new KeyLabels(settings, k => k);
            var world = new FunWorld { Resort = "Vail", Riding = true, Parks = true, Courses = true };
            _pressed.Clear();
            _closed = 0;
            _sheet = new FunSheet
            {
                Card = e => _state.Card(e, world), KeyLine = e => FunState.KeyLine(e, labels),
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
            for (int i = 0; i <= FunList.All.Count; i++)
            {
                var f = _sheet.nav.focused;
                walked.Add(f.name);
                yield return null;
                var view = f.GetFirstAncestorOfType<ScrollView>().contentViewport.worldBound;
                Assert.GreaterOrEqual(f.worldBound.yMin, view.yMin - 1.5f, f.name);
                Assert.LessOrEqual(f.worldBound.yMax, view.yMax + 1.5f, f.name);
                yield return Tap(_keys.downArrowKey);
            }
            CollectionAssert.AreEqual(FunList.All.Select(e => "fun-" + e.Id).Append("fun-flags"), walked);
            yield return Tap(_keys.enterKey);
            CollectionAssert.AreEqual(new[] { "flags" }, _pressed);
        }

        [UnityTest]
        public IEnumerator EnterAndAPressTheCardOnceAndItsTagGoes()
        {
            var tag = Card("challenge-ghosts").Q(className: "tag");
            Assert.AreEqual(DisplayStyle.Flex, tag.style.display.value);
            yield return Tap(_keys.enterKey);
            CollectionAssert.AreEqual(new[] { "challenge-ghosts" }, _pressed);
            Assert.AreEqual(DisplayStyle.None, tag.style.display.value);
            yield return Tap(_pad.buttonSouth);
            Assert.AreEqual(2, _pressed.Count);
        }

        [UnityTest]
        public IEnumerator ACardWithNoButtonDoesNothing()
        {
            _sheet.nav.Focus(Card("mountain-sounds"));
            Assert.AreEqual(DisplayStyle.None, Card("mountain-sounds").Q<Button>().style.display.value);
            yield return Tap(_keys.enterKey);
            Assert.IsEmpty(_pressed);
        }

        [UnityTest]
        public IEnumerator TheKeysNamedFollowTheDevice()
        {
            var line = Card("helmet-cam").Q<Label>(className: "keyline");
            yield return Tap(_keys.downArrowKey);
            Assert.AreEqual("C changes the camera", line.text);
            yield return Tap(_pad.dpad.down);
            Assert.AreNotEqual("C changes the camera", line.text);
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
            Assert.AreSame(Card(FunList.All[0].Id), _sheet.nav.focused);
            _sheet.nav.Focus(Card("skis"));
            _sheet.Close();
            _sheet.Open(_under, "Vail", true, () => { });
            Assert.AreSame(Card("skis"), _sheet.nav.focused, "back from Feature flags");
        }
    }
}
