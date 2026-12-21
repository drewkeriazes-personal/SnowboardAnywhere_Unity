using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The lift picker's keys (TS liftboardcheck 4) on a virtual keyboard through MenuNav: open with two lifts, the nearest
    /// is focused; Down then E boards the second; Esc closes it without boarding. The rules round it (a pick boards that
    /// lift, the frame of a pick or close is muted) are dotnet's LiftPickTests.
    /// </summary>
    public sealed class LiftPickerNavTests : InputTestFixture
    {
        Keyboard kb;
        GameObject go;
        VisualElement root;

        public override void Setup()
        {
            base.Setup();
            kb = InputSystem.AddDevice<Keyboard>();
            kb.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            // alone in a fresh scene, as PickerNavTests: a game left running by another test would drive the menus too
            var scene = SceneManager.CreateScene("Lift picker test " + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene"))
                    yield return SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Lift picker test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 720;
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            Object.Destroy(go);
            yield return null;
        }

        /// <summary>one press and release of a key (a [UnityTest]'s input lands on the next frame), the menus run on each</summary>
        IEnumerator Tap(ButtonControl k)
        {
            Press(k);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(k);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        static readonly LiftChoice[] Two =
        {
            new LiftChoice { Name = "Synth Express", Kind = "chairlift", Dist = "8 m" },
            new LiftChoice { Name = "Second Chair", Kind = "chairlift", Dist = "21 m" },
        };

        /// <summary>the picker open over the two lifts, laid out (Down moves by the rows' boxes), nothing held</summary>
        IEnumerator Open(LiftPicker picker)
        {
            picker.Show(Two, "E");
            yield return null;
            yield return null;
            MenuNav.Frame(0.016f);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator DownThenEBoardsTheSecondLift()
        {
            var picker = new LiftPicker();
            root.Add(picker.Root);
            int picked = -1, closed = 0;
            picker.OnPick = i => picked = i;
            picker.OnClose = () => closed++;
            yield return Open(picker);
            Assert.AreSame(picker.Root.Query<Button>().First(), MenuNav.top?.focused, "the nearest lift is focused");

            yield return Tap(kb.downArrowKey);
            Assert.AreSame(picker.Root.Query<Button>().AtIndex(1), MenuNav.top?.focused, "Down moves to the second lift");
            yield return Tap(kb.eKey);
            Assert.AreEqual(1, picked, "E boards the focused, second lift");
            Assert.False(picker.IsOpen, "and the picker closes");
            Assert.AreEqual(0, closed, "a pick is not a close");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator EscClosesWithoutBoarding()
        {
            var picker = new LiftPicker();
            root.Add(picker.Root);
            int picked = -1, closed = 0;
            picker.OnPick = i => picked = i;
            picker.OnClose = () => closed++;
            yield return Open(picker);

            yield return Tap(kb.escapeKey);
            Assert.False(picker.IsOpen, "Esc closes the picker");
            Assert.AreEqual(1, closed);
            Assert.AreEqual(-1, picked, "and boards nothing");
            Assert.IsNull(MenuNav.top, "the picker gave the keys back");
        }
    }
}
