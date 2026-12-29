using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// <see cref="SrgbPanel"/> on the GPU: a panel over a camera cleared to sRGB 200, read back from the camera's sRGB
    /// target. Each expected value is the browser's sRGB blend; the linear blend UI Toolkit does on its own is far off.
    /// </summary>
    public sealed class SrgbPanelTests
    {
        const int W = 400, H = 200;
        const float Tolerance = 3; // 8-bit UI texture, 11-bit float camera colour

        GameObject _camGo, _host;
        Camera _cam;
        RenderTexture _screen;
        PanelSettings _settings;
        SrgbPanel _srgb;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _screen = ScreenTexture(W, H);
            _camGo = new GameObject("SrgbPanelTests camera");
            _cam = _camGo.AddComponent<Camera>();
            _cam.targetTexture = _screen;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color32(200, 200, 200, 255);
            _cam.cullingMask = 0;
            _cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            _host = new GameObject("SrgbPanelTests UI");
            var doc = _host.AddComponent<UIDocument>();
            _settings = ScriptableObject.CreateInstance<PanelSettings>();
            _settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _srgb = SrgbPanel.Attach(_host, _settings, _cam);
            doc.panelSettings = _settings;
            var root = doc.rootVisualElement;
            // TS --panel-strong over the scene
            root.Add(Box(0, 0, 100, 100, new Color32(10, 16, 30, 219)));
            // the same over the opaque yellow RIDE button
            var ride = Box(100, 0, 100, 100, new Color32(255, 209, 102, 255));
            ride.Add(Box(0, 0, 100, 100, new Color32(10, 16, 30, 219)));
            root.Add(ride);
            // white at half alpha over opaque black: premultiplied, so 50 % grey
            var black = Box(200, 0, 100, 100, Color.black);
            black.Add(Box(0, 0, 100, 100, new Color(1, 1, 1, 0.5f)));
            root.Add(black);
            // a 1 px white column at x = 351, to see that the UI keeps the screen's pixels
            root.Add(Box(351, 0, 1, 100, Color.white));
            for (int i = 0; i < 5; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_host);
            Object.Destroy(_settings);
            Object.Destroy(_camGo);
            _screen.Release();
            Object.Destroy(_screen);
        }

        static RenderTexture ScreenTexture(int w, int h) =>
            new RenderTexture(new RenderTextureDescriptor(w, h, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.D24_UNorm_S8_UInt));

        static VisualElement Box(float x, float y, float w, float h, Color c)
        {
            var e = new VisualElement();
            e.style.position = Position.Absolute;
            (e.style.left, e.style.top, e.style.width, e.style.height) = (x, y, w, h);
            e.style.backgroundColor = c;
            return e;
        }

        /// <summary>the camera target's sRGB bytes at panel px (x, y), y down from the top</summary>
        Color32 At(int x, int y) => At(x, y, _screen);

        static Color32 At(int x, int y, RenderTexture from)
        {
            var was = RenderTexture.active;
            RenderTexture.active = from;
            var t = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            t.Apply();
            RenderTexture.active = was;
            var c = t.GetPixel(x, from.height - 1 - y);
            Object.Destroy(t);
            return c;
        }

        static void Near(Color32 got, float r, float g, float b, string what)
        {
            Assert.That(got.r, Is.EqualTo(r).Within(Tolerance), $"{what} r ({got})");
            Assert.That(got.g, Is.EqualTo(g).Within(Tolerance), $"{what} g ({got})");
            Assert.That(got.b, Is.EqualTo(b).Within(Tolerance), $"{what} b ({got})");
        }

        // sRGB blend of a over b at alpha
        static float Over(float a, float b, float alpha) => a * alpha + b * (1 - alpha);

        // TS --panel-strong (rgba 10, 16, 30, 0.86) over sRGB 200
        static void PanelOverScene(Color32 got, string what) =>
            Near(got, Over(10, 200, Alpha), Over(16, 200, Alpha), Over(30, 200, Alpha), what);

        const float Alpha = 219 / 255f;

        [UnityTest]
        public IEnumerator FillsBlendInSrgbOverTheSceneAndOverUi()
        {
            yield return null;
            PanelOverScene(At(50, 50), "--panel-strong over the scene");
            Near(At(150, 50), Over(10, 255, Alpha), Over(16, 209, Alpha), Over(30, 102, Alpha), "--panel-strong over RIDE");
            Near(At(250, 50), 128, 128, 128, "white at 0.5 over black");
            Near(At(50, 150), 200, 200, 200, "the scene where there is no UI");
        }

        [UnityTest]
        public IEnumerator APictureOfTheViewHasNoUi()
        {
            var picture = ScreenTexture(W, H);
            _cam.targetTexture = picture;
            _cam.Render();
            _cam.targetTexture = _screen;
            Near(At(50, 50, picture), 200, 200, 200, "the picture where the panel is");
            Near(At(150, 50, picture), 200, 200, 200, "the picture where RIDE is");
            picture.Release();
            Object.Destroy(picture);
            yield return null;
            yield return null;
            PanelOverScene(At(50, 50), "the screen after it");
        }

        [UnityTest]
        public IEnumerator TheUiKeepsFullResolutionAtAnyRenderScale()
        {
            var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            float was = urp.renderScale;
            try
            {
                foreach (float scale in new[] { 0.5f, 2f })
                {
                    urp.renderScale = scale;
                    for (int i = 0; i < 3; i++) yield return null;
                    Near(At(351, 50), 255, 255, 255, $"the column at {scale}");
                    Near(At(350, 50), 200, 200, 200, $"left of the column at {scale}");
                    Near(At(352, 50), 200, 200, 200, $"right of the column at {scale}");
                    PanelOverScene(At(50, 50), $"the panel at {scale}");
                }
            }
            finally { urp.renderScale = was; }
        }

        [UnityTest]
        public IEnumerator TheTextureFollowsTheSizeAndKeepsItThroughAZeroSize()
        {
            Assert.That((_srgb.Target.width, _srgb.Target.height), Is.EqualTo((W, H)), "the camera's size");
            // the window resizes: the camera's size changes, and Update refits before the panel lays out
            var small = ScreenTexture(320, 160);
            _cam.targetTexture = small;
            yield return null;
            yield return null;
            Assert.That((_srgb.Target.width, _srgb.Target.height), Is.EqualTo((320, 160)));
            Assert.That(_settings.targetTexture, Is.SameAs(_srgb.Target));
            var layout = _host.GetComponent<UIDocument>().rootVisualElement.panel.visualTree.layout;
            Assert.That((layout.width, layout.height), Is.EqualTo((320f, 160f)), "the panel lays out to its texture");
            yield return null;
            PanelOverScene(At(50, 50, small), "the UI on the camera's new screen");
            var t = _srgb.Target;
            _srgb.Fit(0, 0);
            Assert.That(_srgb.Target, Is.SameAs(t), "a minimised window keeps the texture");
            _cam.targetTexture = _screen;
            small.Release();
            Object.Destroy(small);
        }

        [UnityTest]
        public IEnumerator DestroyedItLeavesNoTextureOrPass()
        {
            var t = _srgb.Target;
            Object.Destroy(_srgb);
            yield return null;
            Assert.That(t == null, "the texture is destroyed");
            Assert.That(_settings.targetTexture, Is.Null, "the panel is back on the screen");
            _cam.Render(); // no pass left hooked on a dead component
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }
    }
}
