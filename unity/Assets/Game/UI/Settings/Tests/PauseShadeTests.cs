using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The pause menu's backdrop on the GPU, as TS theme.css #pause draws it: rgba(6, 10, 20) at 0.9 on the left, 0.78 at
    /// 440 px, 0.2 at 62 % of the width and clear from 78 %, read back over the snow of TS's own pause still
    /// (docs/compare/unity/vail/settings/ts-pause.jpg). Then the main menu's two shades, which share its helper.
    /// </summary>
    public sealed class PauseShadeTests
    {
        const float Tolerance = 3; // 8-bit UI texture, 11-bit float camera colour
        /// <summary>a row of the panel above the column's text, so only the backdrop is on it</summary>
        const int Row = 4;
        static readonly Color32 Snow = new Color32(186, 189, 198, 255), Ink = new Color32(6, 10, 20, 255);

        GameObject _camGo, _host;
        Camera _cam;
        RenderTexture _screen;
        PanelSettings _panel;
        VisualElement _root;
        PauseMenu _pause;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _camGo = new GameObject("PauseShadeTests camera");
            _cam = _camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Snow;
            _cam.cullingMask = 0;
            _cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            NewScreen(1280, 800);

            _host = new GameObject("PauseShadeTests UI");
            var doc = _host.AddComponent<UIDocument>();
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            SrgbPanel.Attach(_host, _panel, _cam);
            doc.panelSettings = _panel;
            _root = doc.rootVisualElement;
            Viewport.Track(_root);
            _pause = new PauseMenu(Settings.Defaults(), _ => { }, () => Time.realtimeSinceStartup);
            _root.Add(_pause.el);
            _pause.Show(Info());
            yield return Drawn();
        }

        [TearDown]
        public void TearDown()
        {
            _pause.Hide();
            _pause.Dispose();
            Object.Destroy(_host);
            Object.Destroy(_panel);
            Object.Destroy(_camGo);
            _screen.Release();
            Object.Destroy(_screen);
        }

        static PauseInfo Info() => new PauseInfo { resort = "Vail", place = "Riva Ridge" };

        void NewScreen(int w, int h)
        {
            var old = _screen;
            _screen = new RenderTexture(new RenderTextureDescriptor(w, h, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.D24_UNorm_S8_UInt));
            _cam.targetTexture = _screen;
            if (old == null) return;
            old.Release();
            Object.Destroy(old);
        }

        static IEnumerator Drawn()
        {
            for (int i = 0; i < 6; i++) yield return null;
        }

        IEnumerator Resize(int w, int h, float scale)
        {
            NewScreen(w, h);
            _panel.scale = scale;
            yield return Drawn();
        }

        /// <summary>the screen's sRGB bytes along the panel's <see cref="Row"/>, left to right</summary>
        Color32[] Pixels()
        {
            var was = RenderTexture.active;
            RenderTexture.active = _screen;
            var t = new Texture2D(_screen.width, _screen.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, _screen.width, _screen.height), 0, 0);
            t.Apply();
            RenderTexture.active = was;
            int y = _screen.height - 1 - Mathf.RoundToInt(Row * _panel.scale);
            var row = Enumerable.Range(0, _screen.width).Select(x => (Color32)t.GetPixel(x, y)).ToArray();
            Object.Destroy(t);
            return row;
        }

        /// <summary>TS's gradient at <paramref name="x"/> panel px of a panel <paramref name="width"/> wide</summary>
        static float TsAlpha(float x, float width)
        {
            var stops = new (float at, float a)[] { (0, 0.9f), (440, 0.78f), (0.62f * width, 0.2f), (0.78f * width, 0) };
            for (int k = 1; k < stops.Length; k++)
                if (x <= stops[k].at) return Mathf.Lerp(stops[k - 1].a, stops[k].a, Mathf.InverseLerp(stops[k - 1].at, stops[k].at, x));
            return 0;
        }

        static float Off(Color32 got, float r, float g, float b) =>
            Mathf.Max(Mathf.Abs(got.r - r), Mathf.Abs(got.g - g), Mathf.Abs(got.b - b));

        /// <summary>every pixel of the row is the snow under the ink at <paramref name="alpha"/> of its panel px</summary>
        void RowIs(Func<float, float> alpha, string what)
        {
            var row = Pixels();
            for (int x = 0; x < row.Length; x++)
            {
                float a = alpha((x + 0.5f) / _panel.scale);
                float r = Mathf.Lerp(Snow.r, Ink.r, a), g = Mathf.Lerp(Snow.g, Ink.g, a), b = Mathf.Lerp(Snow.b, Ink.b, a);
                Assert.That(Off(row[x], r, g, b), Is.LessThanOrEqualTo(Tolerance), $"{what}: x {x} is {row[x]}, not {r:0}, {g:0}, {b:0}");
            }
        }

        void RowIsTs(string what)
        {
            float width = _screen.width / _panel.scale;
            RowIs(x => TsAlpha(x, width), what);
        }

        [UnityTest]
        public IEnumerator PausedOverTsSnowItReadsAsTsStill()
        {
            yield return null;
            var row = Pixels();
            // ts-pause.jpg at 1280x800, y 720
            foreach (var (x, r, g, b) in new[] { (150, 32, 34, 46), (600, 94, 97, 106), (1000, 186, 189, 198) })
                Assert.That(Off(row[x], r, g, b), Is.LessThanOrEqualTo(Tolerance), $"x {x} is {row[x]}, TS's still {r}, {g}, {b}");
        }

        [UnityTest]
        public IEnumerator ItHoldsAtEveryScaleAndWindowAndAsTheWindowChanges()
        {
            var ramps = Ramps();
            RowIsTs("1280x800");
            foreach (var (w, h, scale) in new[]
            {
                (1920, 1080, 1f), (1920, 1080, 1.5f), (1280, 720, 0.8f), (1280, 720, 1.5f), (3440, 1440, 1f),
                (1275, 800, 1f), // 62 % is half a pixel
            })
            {
                yield return Resize(w, h, scale);
                RowIsTs($"{w}x{h} at {scale}");
            }
            yield return Resize(800, 600, 1);
            RowIs(_ => 0.82f, "narrow is one flat wash, as TS's");
            yield return Resize(1280, 800, 1);
            RowIsTs("wide again");
            CollectionAssert.AreEqual(ramps, Ramps(), "a resize makes no texture");
        }

        [UnityTest]
        public IEnumerator ItStaysUnderAPageOverTheMenu()
        {
            _pause.Behind(true); // Settings or What's new is open over it
            yield return Drawn();
            RowIsTs("the column hidden");
            Assert.AreSame(_pause.el, _root.panel.Pick(new Vector2(700, 400)), "the backdrop takes the click, not a ramp");
        }

        Texture2D[] Ramps() => _pause.el.Query(className: "shade").ToList().Select(e => e.resolvedStyle.backgroundImage.texture).ToArray();

        static int Made() => Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name.StartsWith("shade-"));

        [UnityTest]
        public IEnumerator PausingAgainMakesNoTextureAndDisposeFreesThem()
        {
            var ramps = Ramps();
            Assert.AreEqual(3, ramps.Length);
            int made = Made();
            for (int i = 0; i < 5; i++)
            {
                _pause.Hide();
                yield return null;
                _pause.Show(Info());
                yield return null;
            }
            Assert.AreEqual(made, Made(), "five more pauses");
            _pause.Dispose();
            yield return null;
            Assert.True(ramps.All(t => t == null), "the menu frees its ramps");
        }

        [Test]
        public void TheMainMenusShadesKeepTsStops()
        {
            var menu = new MainMenu(new MenuInfo
            {
                place = "Test", region = "", facts = "", resortName = "R", resortMeta = "", start = "", built = 1,
            });
            Texture2D Tex(string cls) => menu.el.Q(className: cls).style.backgroundImage.value.texture;
            var (left, bottom) = (Tex("shade-left"), Tex("shade-bottom"));
            // TS #menu .shade: from the left .72, .3 at 42 %, clear at 68 %; from the bottom .88, .35 at 28 %, clear at 50 %
            foreach (var (at, want) in new[] { (0f, 0.72f), (0.21f, 0.51f), (0.42f, 0.3f), (0.55f, 0.15f), (0.7f, 0f), (1f, 0f) })
                Assert.AreEqual(want, left.GetPixelBilinear(at, 0.5f).a, 0.01f, $"left at {at}");
            foreach (var (at, want) in new[] { (0f, 0.88f), (0.14f, 0.615f), (0.28f, 0.35f), (0.39f, 0.175f), (0.52f, 0f), (1f, 0f) })
                Assert.AreEqual(want, bottom.GetPixelBilinear(0.5f, at).a, 0.01f, $"bottom at {at}");
            menu.Dispose();
        }
    }
}
