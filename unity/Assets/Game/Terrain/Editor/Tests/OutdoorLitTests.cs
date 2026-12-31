using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The shared materials of the props, the SLOW banners and other people as they are drawn (OutdoorLit.shader): URP Lit in the
    /// open, URP Lit without the sun behind a ridge, and a glow that follows the light. One quad on made-up ground, a ridge
    /// running north over a plain with the sun low in the east, read back unclamped.
    /// </summary>
    public sealed class OutdoorLitTests
    {
        const int Width = 160, Height = 128, Px = 32;
        const double Res = 32, MinX = -1000, MinY = -3000, North = -950;
        /// <summary>pack east (m): on the far side of the ridge from the sun, and on the near side</summary>
        const double Shaded = 920, Open = 3480;
        /// <summary>a clear day's light and a moonlit night's, as SkyLight gives them (URP units)</summary>
        const float DaySun = 1.4f, DaySky = 0.22f, MoonSun = 0.11f, MoonSky = 0.03f;
        const float Glow = 0.5f;
        static readonly double[] Low = { Math.Cos(6 * Math.PI / 180), 0, Math.Sin(6 * Math.PI / 180) };
        static readonly string[] Shared = { "PropLit", "PropLitEmission", "PropLitClip", "RiderLit", "RiderGhost" };
        static readonly string[] Glowing = { "PropLitEmission", "PropLitClip" };

        readonly List<Object> _made = new List<Object>();
        MountainShade _shade;
        Camera _camera;
        Light _sun;
        Light[] _others;
        Mesh _quad;
        RenderTexture _target;
        AmbientMode _mode;
        SphericalHarmonicsL2 _probe;

        T Made<T>(T o) where T : Object { _made.Add(o); return o; }

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (batchmode -nographics?)");
            _others = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(l => l.enabled).ToArray();
            foreach (var light in _others) light.enabled = false; // the new scene a test run starts in has a sun of its own
            (_mode, _probe) = (RenderSettings.ambientMode, RenderSettings.ambientProbe);
            var z = new float[Width * Height];
            for (int i = 0; i < z.Length; i++) z[i] = (float)Math.Max(0, 400 - 0.7 * Math.Abs(i % Width - 90) * Res);
            _shade = new MountainShade(new HorizonMap(() => new HorizonGrid(MinX, MinY, Res, Width, Height, z), work => work()));
            for (int i = 0; i < 2; i++) _shade.Frame(Low, 1, 10); // the first asks for the map, the second takes it
            Assert.Less(_shade.Sun(Shaded, North).Value, 0.001, "the ridge is between it and the sun");
            Assert.Greater(_shade.Sun(Open, North).Value, 0.999, "nothing is");

            _sun = Made(new GameObject("sun", typeof(Light))).GetComponent<Light>();
            _sun.type = LightType.Directional;
            _sun.transform.rotation = Quaternion.LookRotation(-WorldFrame.Dir(Low));
            _camera = Made(new GameObject("eye", typeof(Camera))).GetComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.allowHDR = true;
            _target = Made(new RenderTexture(Px, Px, 24, RenderTextureFormat.ARGBFloat));
            _camera.targetTexture = _target;
            // a sheet two metres across facing east, the way the light comes
            _quad = Made(new Mesh
            {
                vertices = new[] { new Vector3(0, -1, -1), new Vector3(0, -1, 1), new Vector3(0, 1, 1), new Vector3(0, 1, -1) },
                normals = new[] { Vector3.right, Vector3.right, Vector3.right, Vector3.right },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                triangles = new[] { 0, 2, 1, 0, 3, 2 },
            });
            Light(DaySun, DaySky);
        }

        [TearDown]
        public void TearDown()
        {
            _shade?.Dispose();
            if (_camera != null) _camera.targetTexture = null;
            foreach (var o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
            foreach (var light in _others ?? Array.Empty<Light>()) if (light != null) light.enabled = true;
            (RenderSettings.ambientMode, RenderSettings.ambientProbe) = (_mode, _probe);
        }

        void Light(float sun, float sky)
        {
            _sun.color = Color.white;
            _sun.intensity = sun;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(new Color(sky, sky, sky));
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = probe;
        }

        /// <summary>a copy of a shared material as the game makes them, its glow <see cref="Glow"/> where it has one</summary>
        Material Copy(string name, float glow = Glow)
        {
            var m = Made(new Material(Resources.Load<Material>(name)));
            m.SetColor("_BaseColor", new Color(0.7f, 0.5f, 0.2f));
            m.SetColor("_EmissionColor", new Color(glow, glow, glow));
            return m;
        }

        Material Stock(Material of)
        {
            var m = Made(new Material(of));
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.shaderKeywords = of.shaderKeywords;
            Draw(m, Open); // the first draw after its variant compiles can have a stray glow
            return m;
        }

        /// <summary>what the camera sees of a sheet of it standing at <paramref name="east"/></summary>
        Color Draw(Material m, double east)
        {
            var go = new GameObject("sheet", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshFilter>().sharedMesh = _quad;
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
                go.transform.position = At(east);
                return Look(east);
            }
            finally { Object.DestroyImmediate(go); }
        }

        static Vector3 At(double east) => WorldFrame.ToUnity(east, North, 10);

        Color Look(double east)
        {
            _camera.transform.position = At(east) + Vector3.right * 1.2f;
            _camera.transform.rotation = Quaternion.LookRotation(Vector3.left);
            _camera.Render();
            var was = RenderTexture.active;
            RenderTexture.active = _target;
            var tex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(Px / 2, Px / 2, 1, 1), 0, 0);
            RenderTexture.active = was;
            var c = tex.GetPixel(0, 0);
            Object.DestroyImmediate(tex);
            return c;
        }

        static void Same(Color want, Color got, string what)
        {
            for (int i = 0; i < 3; i++) Assert.AreEqual(want[i], got[i], 0.004f, $"{what}: wanted {want}, drew {got}");
        }

        [Test]
        public void InTheOpenItIsUrpLit([ValueSource(nameof(Shared))] string name)
        {
            var ours = Copy(name);
            var want = Draw(Stock(ours), Open);
            Assert.Greater(want.r, 0.3f, "the sheet is in the picture and lit");
            Same(want, Draw(ours, Open), "in the sun");
        }

        [Test]
        public void WithNoMountainShadeItIsUrpLitAnywhere([ValueSource(nameof(Shared))] string name)
        {
            _shade.On = false; // Settings > Shadows off, Low; overcast and the time before the first map give the same 0
            _shade.Frame(Low, 1, 0);
            var ours = Copy(name);
            Same(Draw(Stock(ours), Shaded), Draw(ours, Shaded), "the ridge takes nothing");
        }

        [Test]
        public void BehindTheRidgeItIsUrpLitWithoutTheSun([ValueSource(nameof(Shared))] string name)
        {
            var ours = Copy(name, 0);
            var got = Draw(ours, Shaded);
            Assert.Less(got.r, Draw(ours, Open).r / 3, "far darker than in the open");
            Light(0, DaySky);
            var want = Draw(Stock(ours), Shaded);
            Assert.Greater(want.r, 0.05f, "the sky still lights it");
            Same(want, got, "in the shade");
        }

        /// <summary>the glow's own part of the picture: with it, less without</summary>
        float GlowOf(string name, double east, bool indoors = false)
        {
            Material lit = Copy(name), dark = Copy(name, 0);
            if (indoors) foreach (var m in new[] { lit, dark }) m.SetFloat("_ClearCoatMask", 1);
            return Draw(lit, east).g - Draw(dark, east).g;
        }

        [Test]
        public void AGlowFollowsTheLightThereIs([ValueSource(nameof(Glowing))] string name)
        {
            float whole = GlowOf(name, Open);
            Assert.Greater(whole, 0.1f, "it glows");
            float shade = GlowOf(name, Shaded);
            Assert.That(shade / whole, Is.InRange(0.05f, 0.15f), "in the shade by day");
            Light(0.14f, 0.36f);
            Assert.That(GlowOf(name, Open) / whole, Is.InRange(0.4f, 0.6f), "in a storm");
            Light(MoonSun, MoonSky);
            Assert.That(GlowOf(name, Open) / whole, Is.InRange(0.02f, 0.08f), "under the moon");
            Assert.Less(GlowOf(name, Shaded) / whole, 0.02f, "behind a ridge at night");
        }

        /// <summary>a zero normal reads some of the probe's square terms, which would dim a glow by where the sun stands</summary>
        [Test]
        public void AGlowIsTheSameWhicheverSideOfTheSkyIsBright([ValueSource(nameof(Glowing))] string name)
        {
            Light(0.14f, 0.36f);
            float even = GlowOf(name, Open);
            foreach (float side in new[] { 0.1f, -0.1f })
            {
                Light(0.14f, 0.36f);
                var probe = RenderSettings.ambientProbe;
                for (int c = 0; c < 3; c++) (probe[c, 6], probe[c, 8]) = (-side, side);
                RenderSettings.ambientProbe = probe;
                Assert.AreEqual(even, GlowOf(name, Open), 0.004f, $"{side}");
            }
        }

        [Test]
        public void IndoorsAGlowIsWholeInAnyLight([ValueSource(nameof(Glowing))] string name)
        {
            float whole = GlowOf(name, Open);
            Light(0, 0.03f);
            Assert.AreEqual(whole, GlowOf(name, Shaded, indoors: true), 0.004f);
        }

        [Test]
        public void EachOfTheCrowdsCopiesTakesTheShadeWhereItStands()
        {
            var ours = Copy("RiderLit");
            ours.enableInstancing = true;
            Color open = Draw(ours, Open), shaded = Draw(ours, Shaded);
            Same(open, Copies(ours, Open), "the copy in the sun");
            Same(shaded, Copies(ours, Shaded), "the copy behind the ridge");
        }

        /// <summary>the crowd's colours: each copy reads its own row of the map, and one that is given none the first</summary>
        [Test]
        public void EachCopyHasItsOwnColours()
        {
            var map = Made(new Texture2D(1, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point });
            map.SetPixels(new[] { Color.red, Color.green });
            map.Apply();
            var flat = Made(new Mesh { vertices = _quad.vertices, normals = _quad.normals, triangles = _quad.triangles });
            flat.uv = new[] { new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.25f) };
            _quad = flat;
            var m = Copy("RiderLit");
            m.enableInstancing = true;
            m.SetTexture("_BaseMap", map);
            var rows = new MaterialPropertyBlock();
            rows.SetFloatArray("_PaletteRow", new[] { 0.5f, 0 });
            Color open = Copies(m, Open, rows), shaded = Copies(m, Shaded, rows), plain = Copies(m, Open);
            Assert.Greater(open.g, 2 * open.r, "the first copy is the second row's green");
            Assert.Greater(shaded.r, 2 * shaded.g, "the second the first row's red");
            Assert.Greater(plain.r, 2 * plain.g, "none given: the first row");
        }

        /// <summary>both places drawn by one instanced draw, looking at the one at <paramref name="east"/></summary>
        Color Copies(Material m, double east, MaterialPropertyBlock each = null)
        {
            var frames = new[] { Matrix4x4.Translate(At(Open)), Matrix4x4.Translate(At(Shaded)) };
            Graphics.RenderMeshInstanced(new RenderParams(m) { camera = _camera, matProps = each }, _quad, 0, frames);
            return Look(east);
        }

        [Test]
        public void ABannersHolesAreOpen()
        {
            var hole = Made(new Texture2D(1, 1, TextureFormat.RGBA32, false));
            hole.SetPixel(0, 0, new Color(1, 1, 0, 0));
            hole.Apply();
            var m = Copy("PropLitClip");
            m.SetTexture("_BaseMap", hole);
            Same(Color.black, Draw(m, Open), "seen through");
        }
    }
}
