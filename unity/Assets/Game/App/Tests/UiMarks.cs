using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// A flat green box in the pop-ups and a magenta one in the HUD, colours no mountain has, to tell whether a picture of
    /// the view has UI in it. <see cref="AssertOnScreen"/> first, so no check passes on an empty UI.
    /// </summary>
    sealed class UiMarks
    {
        /// <summary>how far a channel may be off (of 255): the camera's 11-bit colour and a JPEG</summary>
        const int Tolerance = 24;
        static readonly Color32 PopUp = new Color32(0, 255, 0, 255), OnHud = new Color32(255, 0, 255, 255);

        readonly SrgbPanel _ui;
        readonly VisualElement _popUp = Box(PopUp), _onHud = Box(OnHud);

        public UiMarks(App app)
        {
            _ui = app.GetComponent<SrgbPanel>();
            app.Hud.el.panel.visualTree.Q("release-toasts").Add(_popUp);
            app.Hud.el.Add(_onHud);
        }

        public void Remove()
        {
            _popUp.RemoveFromHierarchy();
            _onHud.RemoveFromHierarchy();
        }

        public static VisualElement Box(Color32 color)
        {
            var box = new VisualElement();
            box.style.position = Position.Absolute;
            (box.style.left, box.style.top, box.style.width, box.style.height) = (0, 0, 100, 100);
            box.style.backgroundColor = (Color)color;
            return box;
        }

        /// <summary>the UI the screen shows has both boxes</summary>
        public void AssertOnScreen(string when)
        {
            var px = Pixels(_ui.Target);
            Assert.Greater(Count(px, PopUp), 100, $"{when}: the pop-up is on the screen");
            Assert.Greater(Count(px, OnHud), 100, $"{when}: the HUD is on the screen");
        }

        /// <summary>the picture at this path has neither box</summary>
        public static void AssertNotIn(string path)
        {
            var tex = new Texture2D(2, 2);
            Assert.True(tex.LoadImage(File.ReadAllBytes(path)), path);
            var px = tex.GetPixels32();
            Object.Destroy(tex);
            Assert.AreEqual(0, Count(px, PopUp), "no pop-up in the picture");
            Assert.AreEqual(0, Count(px, OnHud), "no HUD in the picture");
        }

        public static int Count(Color32[] px, Color32 want) => px.Count(p =>
            Mathf.Abs(p.r - want.r) <= Tolerance && Mathf.Abs(p.g - want.g) <= Tolerance && Mathf.Abs(p.b - want.b) <= Tolerance);

        public static Color32[] Pixels(RenderTexture rt)
        {
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = was;
            var px = tex.GetPixels32();
            Object.Destroy(tex);
            return px;
        }
    }
}
