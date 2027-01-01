using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>
    /// The boundary rope as drawn, near and far (Resources/BoundaryRope.shader, AfterHazePass.cs): a straight rope east to west
    /// over flat snow under the ride's sky, looked at from the south. Each picture is read back as linear light with the rope and
    /// without it, so what it takes from the snow's blue is how strongly it shows. On the GPU.
    /// </summary>
    public sealed class FarRopeTests
    {
        const int W = 960, H = 1080;
        const float Fov = 68;
        const double Snow = 3000, RopeUp = 1.05, Across = 0.06;

        SkyRig _sky;
        Camera _cam;
        BoundaryRope _rope;
        GameObject _snow;
        RenderTexture _target;
        Texture2D _read;

        sealed class Flat : IPropGround
        {
            public double Height(double x, double y) => Snow;
            public bool OnMap(double x, double y) => true;
            public double FinestRes(double x, double y) => 1;
            public bool HasMask => false;
            public bool MaskHas(double x, double y) => false;
            public double[] MaskSample(double x, double y, double[] o) => o;
        }

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            _sky = SkyRig.Create(new PackMeta { LonLat = new[] { -106.35, 39.6 }, ZMin = 2475, ZMax = 3500 }, hour: 12);
            _sky.SetWeather(Cover.Off, false);
            _sky.Glare = false; // it spreads the snow's light round the rope
            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.fieldOfView = Fov;
            _cam.farClipPlane = 5000;
            _snow = Panel(Color.white, 6000, 6000, new Vector3(0, 0, 0), Quaternion.Euler(90, 0, 0));
            SnowAt(Snow);

            // a post every 12 m from x -360 to 360, closed by a corner far to the north with no rope to it
            var ring = new List<double>();
            for (int x = -360; x <= 360; x += 12) ring.AddRange(new double[] { x, 0 });
            ring.AddRange(new double[] { 0, 3000 });
            var boundary = new Boundary(new[] { ring.ToArray() }, "pack");
            boundary.open[0][boundary.open[0].Length - 1] = boundary.open[0][boundary.open[0].Length - 2] = 1;
            _rope = new BoundaryRope(boundary, new Flat());
            _rope.Update(0, 0, 0);
            Assert.AreEqual(60 * 4, _rope.pieces.Count, "the straight rope");
            Child("posts").SetActive(false);
            Target(4);
        }

        [TearDown]
        public void TearDown()
        {
            if (_target == null) return;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_read);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        GameObject Child(string name) => _rope.root.transform.Find("boundary " + name).gameObject;

        void SnowAt(double z) => _snow.transform.position = WorldFrame.ToUnity(0, 0, z);

        void Target(int samples)
        {
            if (_target != null) Object.DestroyImmediate(_target);
            if (_read == null) _read = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true);
            _target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGBFloat) { antiAliasing = samples };
        }

        static GameObject Panel(Color color, float wide, float high, Vector3 at, Quaternion turned)
        {
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.transform.SetPositionAndRotation(at, turned);
            panel.transform.localScale = new Vector3(wide, high, 1);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0);
            panel.GetComponent<MeshRenderer>().sharedMaterial = m;
            return panel;
        }

        /// <summary>the eye `away` m south of the rope and `up` m over its ground, moved by parts of a pixel at the rope</summary>
        void Look(double away, double up, double pixelsUp = 0, double pixelsEast = 0)
        {
            Vector3 eye = WorldFrame.ToUnity(0, -away, Snow + up), rope = WorldFrame.ToUnity(0, 0, Snow + RopeUp - 0.1);
            float metre = (float)(Vector3.Distance(eye, rope) / PixelsAt(1));
            _cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(rope - eye));
            _cam.transform.position += _cam.transform.up * (float)pixelsUp * metre + _cam.transform.right * (float)pixelsEast * metre;
        }

        /// <summary>how many pixels a metre is at this distance</summary>
        static double PixelsAt(double away) => H / 2.0 / Math.Tan(Fov / 2 * Math.PI / 180) / away;

        /// <summary>the picture, drawn twice: a scene's first frame can have its glows wrong (StillCapture.Still)</summary>
        Color[] Shot()
        {
            CameraPicture.Render(_cam, _target);
            CameraPicture.Render(_cam, _target);
            var was = RenderTexture.active;
            RenderTexture.active = _target;
            _read.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            RenderTexture.active = was;
            return _read.GetPixels();
        }

        /// <summary>
        /// for each column, how many pixels' worth of what is behind the rope it hides: its width in pixels where it is whole
        /// </summary>
        double[] Hidden(int from = 0, int to = W)
        {
            Color[] with = Shot();
            _rope.root.SetActive(false);
            Color[] without = Shot();
            _rope.root.SetActive(true);
            var hidden = new double[to - from];
            for (int x = from; x < to; x++)
                for (int y = 0; y < H; y++)
                {
                    int i = y * W + x;
                    hidden[x - from] += (without[i].b - with[i].b) / Math.Max(without[H / 2 * W + x].b, 1e-3);
                }
            TestContext.WriteLine($"hidden {hidden.Min():F3} to {hidden.Max():F3}, mean {hidden.Average():F3}");
            return hidden;
        }

        static void Whole(double[] hidden, double wide, string what)
        {
            double mean = hidden.Average();
            Assert.That(mean, Is.InRange(0.7 * wide, 1.05 * wide), $"{what}: as strong as it is wide ({wide:F3} pixels)");
            Assert.That(hidden.Min(), Is.GreaterThan(0.8 * mean), $"{what}: no gap");
            Assert.That(hidden.Max(), Is.LessThan(1.2 * mean), $"{what}: no bead");
        }

        [Test]
        public void FarOffItIsOneLine([Values(1, 4)] int samples, [Values(80, 200, 400)] int away)
        {
            Target(samples);
            Look(away, away * 0.2);
            Whole(Hidden(), Across * PixelsAt(away * Math.Sqrt(1.04)), $"{away} m");
        }

        [Test]
        public void ItHoldsStillAsTheCameraMoves([Values(1, 4)] int samples)
        {
            Target(samples);
            var moved = new List<double[]>();
            for (int i = 0; i < 8; i++)
            {
                Look(200, 40, i / 8.0);
                moved.Add(Hidden());
            }
            double worst = Enumerable.Range(0, W).Max(x => moved.Max(m => m[x]) / Math.Max(moved.Min(m => m[x]), 1e-6));
            Assert.That(worst, Is.LessThan(1.15), "how much a column's rope comes and goes over a pixel of movement");
        }

        [Test]
        public void ItFadesAsItsRealWidthDoes()
        {
            Look(200, 40);
            double near = Hidden().Average();
            Look(400, 80);
            Assert.That(Hidden().Average() / near, Is.InRange(0.42, 0.55), "half as wide");
        }

        /// <summary>the eye beside the rope, which runs from 25 m off to 150 m: the tube gives way to the line where it is two pixels wide</summary>
        [Test]
        public void TheTubeBecomesTheLineWithNoGap()
        {
            _cam.transform.SetPositionAndRotation(WorldFrame.ToUnity(0, -20, Snow + 8), WorldFrame.View(65, -8));
            double[] hidden = Hidden(20, W / 2 + 200);
            for (int x = 6; x < hidden.Length - 6; x++)
            {
                double beside = hidden.Skip(x - 6).Take(13).OrderBy(h => h).ElementAt(6);
                Assert.That(hidden[x], Is.InRange(0.7 * beside, 1.4 * beside), $"column {x + 20}");
            }
        }

        [Test]
        public void NearItIsTheRopeItWas([Values(1, 4)] int samples)
        {
            Target(samples);
            Child("posts").SetActive(true);
            Look(18, 5);
            Color[] ours = Shot();
            AsBefore("rope", "PropLitEmission");
            AsBefore("posts", "PropLit");
            Color[] before = Shot();
            double worst = 0;
            for (int i = 0; i < ours.Length; i++)
                worst = Math.Max(worst, Math.Max(Math.Abs(ours[i].r - before[i].r), Math.Abs(ours[i].b - before[i].b)));
            Assert.That(ours.Count(c => c.r > 2 * c.b), Is.GreaterThan(500), "the rope and its posts are in the picture");
            Assert.That(worst, Is.LessThan(1e-3), "every pixel as the props' own material draws it");
        }

        /// <summary>the material the rope had before it had a far look: the props' own (PropMaterial.Lit)</summary>
        void AsBefore(string part, string source)
        {
            var r = Child(part).GetComponent<MeshRenderer>();
            var plain = new Material(Resources.Load<Material>(source));
            foreach (string id in new[] { "_BaseColor", "_EmissionColor" }) plain.SetColor(id, r.sharedMaterial.GetColor(id));
            foreach (string id in new[] { "_Smoothness", "_Metallic" }) plain.SetFloat(id, r.sharedMaterial.GetFloat(id));
            r.sharedMaterial = plain;
        }

        [Test]
        public void ItShowsAgainstTheSky()
        {
            Look(200, 0.3); // the horizon is at the eye's height, under the rope
            Whole(Hidden(), Across * PixelsAt(200), "with the sky behind it");
        }

        [Test]
        public void WhatStandsInFrontHidesIt()
        {
            Look(200, 40);
            var t = _cam.transform;
            Panel(Color.grey, 200, 400, t.position + t.forward * 100 - t.right * 100, t.rotation); // the left half
            Assert.That(Hidden(0, W / 2 - 4).Max(), Is.LessThan(1e-3), "behind the panel");
            Assert.That(Hidden(W / 2 + 4).Min(), Is.GreaterThan(0.1), "beside it");
        }

        /// <summary>0.2 m over the snow at the middle of a span and seen at 4 degrees, where a pixel is half a metre</summary>
        [Test]
        public void LowOverTheSnowItIsWhole([Values(1, 4)] int samples)
        {
            Target(samples);
            SnowAt(Snow + RopeUp - 0.22 - 0.2);
            for (int i = 0; i < 4; i++)
            {
                Look(400, 28, i / 4.0);
                Whole(Hidden(), Across * PixelsAt(401), $"moved {i} quarters of a pixel");
            }
        }

        /// <summary>the storm takes as much from the rope as from a black panel standing where it does</summary>
        [Test]
        public void AStormTakesIt()
        {
            double Panels(Color[] with, Color[] without) => without[H / 2 * W + W / 2].b - with[H / 2 * W + W / 2].b;
            (double rope, double panel) Shown()
            {
                double snow = Shot()[(H / 2 + 20) * W + W / 2].b, rope = Hidden().Average() * snow;
                Color[] without = Shot();
                var black = Panel(Color.black, 60, 60, WorldFrame.ToUnity(0, 0, Snow + RopeUp), _cam.transform.rotation);
                Color[] with = Shot();
                Object.DestroyImmediate(black);
                return (rope, Panels(with, without));
            }
            Look(300, 60);
            var clear = Shown();
            _sky.SetWeather(Cover.Storm, false);
            var storm = Shown();
            double panel = storm.panel / clear.panel, line = storm.rope / clear.rope;
            TestContext.WriteLine($"left in the storm: panel {panel:F3}, rope {line:F3}");
            Assert.That(panel, Is.LessThan(0.8), "the storm hides what is 300 m off");
            Assert.That(line, Is.EqualTo(panel).Within(0.15));
        }

        [Test]
        public void ItsPostsHoldStillToo()
        {
            Child("rope").SetActive(false);
            Child("posts").SetActive(true);
            int half = (int)(18 * PixelsAt(204)); // the middle three
            var strong = new List<double>();
            for (int i = 0; i < 8; i++)
            {
                Look(200, 40, pixelsEast: i / 8.0);
                strong.Add(Hidden(W / 2 - half, W / 2 + half).Sum());
            }
            Assert.That(strong.Min(), Is.GreaterThan(1), "they are there");
            Assert.That(strong.Max() / strong.Min(), Is.LessThan(1.06), string.Join(" ", strong));
        }

        /// <summary>a camera that does not see the sky's layer has no haze and no pass after it, as the ones indoors</summary>
        [Test]
        public void WithNoSkyItIsTheTube()
        {
            Look(200, 40);
            Shot(); // a camera with the sky, just before
            const int Indoors = 5;
            Child("rope").layer = Indoors;
            _cam.cullingMask = 1 << Indoors;
            _cam.backgroundColor = Color.white;
            Assert.That(Shot().Count(c => c.b < 0.98f), Is.GreaterThan(W / 4), "the rope over the plain white");
        }

        [Test]
        public void LookingAlongItNothingBreaks()
        {
            var (a, b) = _rope.pieces[8];
            Vector3 from = WorldFrame.ToUnity(a.x, a.y, a.z), to = WorldFrame.ToUnity(b.x, b.y, b.z), along = (to - from).normalized;
            foreach (float back in new[] { 1f, 60f, 200f })
            {
                _cam.transform.SetPositionAndRotation(from - along * back, Quaternion.LookRotation(along));
                Assert.That(Shot().All(c => c.r >= 0 && c.g >= 0 && c.b >= 0 && c.maxColorComponent < 100), $"{back} m behind it");
            }
        }

        [Test]
        public void EveryRefillCarriesItsAxis()
        {
            for (int fill = 0; fill < 2; fill++)
            {
                foreach (var (part, radius) in new[] { ("rope", 0.03f), ("posts", 0.035f) })
                {
                    var mesh = Child(part).GetComponent<MeshFilter>().sharedMesh;
                    Vector3 axis = part == "rope" ? Vector3.right : Vector3.up;
                    Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length, $"{part}, fill {fill}");
                    Assert.That(mesh.tangents.All(t => Vector3.Dot(t, axis) > 0.99f), $"{part} runs along {axis}");
                    Assert.That(mesh.uv.All(u => Mathf.Approximately(u.x, radius)), $"{part} is {radius} m round");
                }
                _rope.Update(2, 100, 0);
            }
        }
    }
}
