using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The sun's glare in the goggles as drawn: each view with it and without it, under the ride's sky. The sun stands over
    /// the middle of the picture, so its ghosts fall on the lower half. On the GPU.
    /// </summary>
    public sealed class GoggleGlareTests
    {
        const int W = 640, H = 360;
        /// <summary>degrees the view is under the sun, and half the picture's height</summary>
        const float Under = 18, Half = 30;

        SkyRig _sky;
        Camera _cam;
        GoggleLens _lens;
        RenderTexture _target;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            _sky = SkyRig.Create(new PackMeta { LonLat = new[] { -106.35, 39.6 }, ZMin = 2475, ZMax = 3500 }, hour: 14.5);
            _sky.SetWeather(Cover.Off, false);
            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.fieldOfView = 2 * Half;
            _cam.transform.position = new Vector3(1200, 3400, -700);
            _lens = _cam.gameObject.AddComponent<GoggleLens>();
            Target(4);
            LookUnder(_sky.SunDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (_target == null) return;
            Object.DestroyImmediate(_target);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        void Target(int samples)
        {
            if (_target != null) Object.DestroyImmediate(_target);
            _target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = samples };
        }

        void LookUnder(Vector3 sun) => _cam.transform.rotation = Quaternion.LookRotation(sun) * Quaternion.Euler(Under, 0, 0);

        Color32[] Shot(bool glare)
        {
            _lens.Glare = glare;
            var tex = StillCapture.Render(_cam, _target);
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>the light the glare adds, summed in 8-bit steps over the columns <paramref name="from"/> to <paramref name="to"/></summary>
        long Added(int from = 0, int to = W)
        {
            Color32[] on = Shot(true), off = Shot(false);
            long sum = 0;
            for (int y = 0; y < H; y++)
                for (int x = from; x < to; x++)
                {
                    Color32 a = on[y * W + x], b = off[y * W + x];
                    sum += Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                }
            return sum;
        }

        /// <summary>a wall square to the view, <paramref name="size"/> half-heights wide and high, 40 m off</summary>
        GameObject Wall(float x, float y, float size)
        {
            const float far = 40;
            float half = far * Mathf.Tan(Half * Mathf.Deg2Rad);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var t = _cam.transform;
            wall.transform.SetPositionAndRotation(t.position + t.forward * far + (t.right * x + t.up * y) * half, t.rotation);
            wall.transform.localScale = new Vector3(size * half, size * half, 1);
            return wall;
        }

        static float SunY => Mathf.Tan(Under * Mathf.Deg2Rad) / Mathf.Tan(Half * Mathf.Deg2Rad);

        [TestCase(1)]
        [TestCase(4)]
        public void AWallInFrontOfTheSunStopsItAndHalfOfOneHalvesIt(int samples)
        {
            Target(samples);
            long open = Added(0, W / 2 - 20);
            Assert.That(open, Is.GreaterThan(20000), "the sun in the open glares");
            var wall = Wall(0.2f, SunY, 0.4f); // its left edge is on the sun's middle
            Assert.That(Added(0, W / 2 - 20) / (double)open, Is.InRange(0.25, 0.75), "half the sun behind a wall");
            Object.DestroyImmediate(wall);
            wall = Wall(0, SunY, 0.4f);
            Assert.That(Added(), Is.Zero, "all of it");
            Object.DestroyImmediate(wall);
            Assert.That(Added(0, W / 2 - 20), Is.EqualTo(open), "and back in the open");
        }

        /// <summary>the sun is a white core in a glow, on sky however deep its blue</summary>
        [TestCase(1)]
        [TestCase(4)]
        public void TheSkyRoundTheSunTakesTheWholeGlow(int samples)
        {
            Target(samples);
            Color32[] on = Shot(true), off = Shot(false);
            int Lift(float away) // half-heights to the sun's right
            {
                int i = (int)((SunY + 1) * H / 2) * W + (int)(W / 2 + away * H / 2);
                return on[i].g - off[i].g;
            }
            TestContext.WriteLine($"lifted {Lift(0.04f)} by the sun, {Lift(0.1f)} at half, {Lift(0.4f)} further out");
            Assert.That(Lift(0.04f), Is.GreaterThan(100), "the core");
            Assert.That(Lift(0.1f), Is.InRange(40, 130), "the glow");
            Assert.That(Lift(0.4f), Is.LessThan(25), "it stays near the sun");
        }

        [Test]
        public void NoneWithTheSunOutOfThePicture()
        {
            foreach (float turn in new[] { 80, 180, 280 })
            {
                _cam.transform.rotation = Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.LookRotation(_sky.SunDir);
                Assert.That(Added(), Is.Zero, $"turned {turn} degrees off it");
            }
        }

        [Test]
        public void ACloudOverTheSunStopsIt()
        {
            _sky.SetWeather(Cover.Broken, false);
            var (x, y, z) = WorldFrame.ToPack(_cam.transform.position);
            double When(Func<double, bool> seen) => Enumerable.Range(0, 400).Select(i => i * 25.0)
                .First(t => { _sky.CloudTime = t; return seen(_sky.SunSeen(x, y, z)); });
            _sky.CloudTime = When(s => s > 0.999);
            Assert.That(Added(), Is.GreaterThan(20000), "a gap");
            _sky.CloudTime = When(s => s < 0.0005);
            Assert.That(Added(), Is.LessThan(500), "a thick cloud");
        }

        [Test]
        public void NoneWithNoSunInTheSky()
        {
            foreach (var cover in new[] { Cover.Overcast, Cover.Storm })
            {
                _sky.SetWeather(cover, false);
                Assert.That(Added(), Is.Zero, $"{cover}");
            }
            _sky.SetWeather(Cover.Off, false);
            _sky.Clock.SetTime(false, 23);
            _sky.ApplyClock();
            LookUnder(_sky.SunDir);
            Assert.That(Added(), Is.Zero, "the sun down");
            LookUnder(-_sky.Sun.transform.forward);
            Assert.That(Added(), Is.Zero, "the moon");
        }

        [Test]
        public void NoneForACameraIndoorsOrOnceTheSkyIsGone()
        {
            Assert.That(Added(), Is.GreaterThan(20000), "outside");
            _cam.cullingMask = ~(1 << _sky.gameObject.layer);
            Assert.That(Added(), Is.Zero, "indoors, the ride's sky still there");
            _cam.cullingMask = ~0;
            Assert.That(Added(), Is.GreaterThan(20000), "outside again");
            Object.DestroyImmediate(_sky.gameObject);
            Assert.That(Added(), Is.Zero, "the sky gone");
        }

        [Test]
        public void NoneWithNoTintedLensOverTheEye()
        {
            foreach (string lens in new[] { "clear", "off" })
            {
                _lens.Setting = lens;
                Assert.That(Added(), Is.Zero, lens);
            }
            _lens.Setting = "rose";
            _lens.ThroughGoggles = false;
            Assert.That(Added(), Is.Zero, "the helmet cam");
        }

        /// <summary>bumps in snow, in shade and in the sun, on a wall that fills the picture up to just under the sun</summary>
        [TestCase(0.12f, 0.2f)]
        [TestCase(0.5f, 0.62f)]
        public void TheSnowUnderItKeepsItsShape(float dark, float light)
        {
            const int cells = 32, texels = 4;
            var checker = new Texture2D(cells * texels, cells * texels, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            checker.SetPixels(Enumerable.Range(0, checker.width * checker.height).Select(i =>
                (i % checker.width / texels + i / checker.width / texels) % 2 == 0 ? Color.white * dark : Color.white * light).ToArray());
            checker.Apply(false);
            const float size = 3;
            var wall = Wall(0, SunY - 0.06f - size / 2, size);
            var unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            unlit.SetTexture("_BaseMap", checker);
            wall.GetComponent<Renderer>().sharedMaterial = unlit;
            Color32[] on = Shot(true), off = Shot(false);

            float cell = size / cells * H / 2; // pixels
            int top = Mathf.FloorToInt((SunY - 0.06f + 1) * H / 2);
            double worst = 1, sum = 0;
            int n = 0, lifted = 0;
            for (float y = top - cell / 2; y > cell / 2; y -= cell)
                for (float x = W / 2 + cell / 2; x + cell < W / 2 + size / 2 * H / 2; x += cell)
                {
                    int a = (int)y * W + (int)x, b = (int)y * W + (int)(x + cell);
                    double kept = Contrast(on[a], on[b]) / Contrast(off[a], off[b]);
                    if (on[a].r - off[a].r > 2) lifted++;
                    worst = Math.Min(worst, kept);
                    sum += kept;
                    n++;
                }
            Object.DestroyImmediate(unlit);
            Object.DestroyImmediate(checker);
            TestContext.WriteLine($"{n} pairs of cells, {lifted} under the glare: contrast kept, worst {worst:F2}, mean {sum / n:F3}");
            Assert.That(lifted, Is.Positive, "the glare does fall on it");
            Assert.That(worst, Is.GreaterThan(0.6), "even right under the sun");
            Assert.That(sum / n, Is.GreaterThan(0.95), "and nearly all of it over the slope");
        }

        static double Contrast(Color32 a, Color32 b)
        {
            double x = ((Color)a).linear.g, y = ((Color)b).linear.g;
            return Math.Abs(x - y) / (x + y);
        }
    }
}
