using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Lens;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// First person's curved picture as drawn: a target near the edge lands where the HUD's marker goes, under every lens and
    /// with none, and with no curve the picture is the camera's own. On the GPU.
    /// </summary>
    public sealed class CurvedLensTests
    {
        const float Far = 50;
        Camera _cam;
        GoggleLens _lens;
        RenderTexture _target;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Color.black;
            _cam.fieldOfView = (float)FirstPersonLens.Default.Vertical(0);
            _lens = _cam.gameObject.AddComponent<GoggleLens>();
            _lens.ThroughGoggles = true;
            _lens.Glare = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (_target == null) return;
            Object.DestroyImmediate(_target);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        void Target(int wide, int high)
        {
            _target = new RenderTexture(wide, high, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _cam.aspect = (float)wide / high;
        }

        Color32[] Shot()
        {
            var tex = StillCapture.Render(_cam, _target);
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>a white ball at a place in the camera's own picture (-1 to 1)</summary>
        Transform Ball(float x, float y)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var look = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            look.SetColor("_BaseColor", Color.white);
            ball.GetComponent<MeshRenderer>().sharedMaterial = look;
            ball.transform.position = _cam.ViewportToWorldPoint(new Vector3((x + 1) / 2, (y + 1) / 2, Far));
            return ball.transform;
        }

        /// <summary>the middle of what is lit, in the picture 0 to 1</summary>
        static Vector2 Middle(Color32[] px, int wide, int high)
        {
            var lit = Enumerable.Range(0, px.Length).Where(i => px[i].r + px[i].g + px[i].b > 150).ToList();
            Assert.That(lit.Count, Is.GreaterThan(4), "the ball is in the picture");
            return new Vector2((float)lit.Average(i => (i % wide + 0.5) / wide), (float)lit.Average(i => (i / wide + 0.5) / high));
        }

        [Test]
        public void AMarkerLandsOnItsDrawnTarget([ValueSource(typeof(Lenses), nameof(Lenses.Settings))] string worn,
            [Values(1280, 1680)] int wide)
        {
            const int high = 720;
            Target(wide, high);
            _lens.Curve = (float)FirstPersonLens.Default.Curve;
            _lens.Setting = worn;
            foreach (var (x, y) in new[] { (0f, 0f), (0.5f, 0.3f), (-0.85f, 0.1f), (0.8f, -0.8f), (0.1f, 0.85f) })
            {
                var ball = Ball(x, y);
                var at = LensView.Viewport(_cam, ball.position, out float zoom);
                var drawn = Middle(Shot(), wide, high);
                float off = new Vector2((drawn.x - at.x) * wide, (drawn.y - at.y) * high).magnitude;
                TestContext.WriteLine($"{worn} {wide}: ({x}, {y}) shows at {drawn.x:F3}, {drawn.y:F3}, {zoom:F2} times; "
                    + $"the marker {off:F1} px off");
                Assert.That(off, Is.LessThan(3), $"{worn} at ({x}, {y}): px between the marker and the ball");
                if (x == 0.5f)
                    Assert.That(Mathf.Abs(at.x - (x + 1) / 2) * wide, Is.GreaterThan(10), "which the flat picture's place would miss");
                Object.DestroyImmediate(ball.gameObject);
            }
        }

        [Test]
        public void NoCurveAndNoLensIsTheCamerasOwnPicture()
        {
            Target(1280, 720);
            Ball(0.6f, 0.6f);
            _lens.Setting = "off";
            _lens.enabled = false;
            var own = Shot();
            _lens.enabled = true;
            CollectionAssert.AreEqual(own, Shot(), "no curve");
            _lens.Curve = 0.4f;
            CollectionAssert.AreNotEqual(own, Shot(), "the curve moves it");
            _lens.ThroughGoggles = false;
            CollectionAssert.AreEqual(own, Shot(), "a view that is not through the goggles has none");
        }

        /// <summary>the curve enlarges the middle 1.26 times: stripes four pixels apart keep their contrast through it</summary>
        [Test]
        public void TheEnlargedMiddleStaysSharp([Values("off", "rose")] string worn)
        {
            const int wide = 1280, high = 720, most = 200;
            Target(wide, high);
            var stripes = new Texture2D(wide, 1, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            stripes.SetPixels(Enumerable.Range(0, wide).Select(x => Color.white * (0.3f + 0.2f * Mathf.Sin(x * Mathf.PI / 2))).ToArray());
            stripes.Apply();
            var look = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            look.SetTexture("_BaseMap", stripes);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.GetComponent<MeshRenderer>().sharedMaterial = look;
            wall.transform.position = Vector3.forward * Far;
            float tall = 2 * Far * Mathf.Tan(_cam.fieldOfView * Mathf.Deg2Rad / 2);
            wall.transform.localScale = new Vector3(tall * _cam.aspect, tall, 1);
            _lens.Setting = worn;
            float Contrast()
            {
                var row = Shot().Skip(high / 2 * wide + (wide - most) / 2).Take(most).Select(c => Mathf.GammaToLinearSpace(c.g / 255f)).ToArray();
                float mean = row.Average();
                return Mathf.Sqrt(row.Average(v => (v - mean) * (v - mean))) / mean;
            }
            float flat = Contrast();
            _lens.Curve = (float)FirstPersonLens.Default.Curve;
            float kept = Contrast() / flat;
            TestContext.WriteLine($"{worn}: the middle keeps {kept:P0} of the stripes' contrast (one bilinear tap 82 to 84%)");
            Assert.That(kept, Is.GreaterThan(0.89f), "of the contrast of stripes four pixels apart");
            Object.DestroyImmediate(stripes);
        }

        [Test]
        public void APointBehindTheCameraIsLeftAsItIs()
        {
            Target(1280, 720);
            _lens.Curve = 0.4f;
            foreach (var at in new[] { new Vector3(3, 1, -10), new Vector3(-3, 1, -10) })
            {
                Assert.That(LensView.Viewport(_cam, at, out float zoom), Is.EqualTo(_cam.WorldToViewportPoint(at)));
                Assert.That(zoom, Is.EqualTo(1));
            }
        }
    }
}
