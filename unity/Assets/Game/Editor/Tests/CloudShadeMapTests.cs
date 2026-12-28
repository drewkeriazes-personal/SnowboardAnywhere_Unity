using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The clouds' shade as the snow's shaders read it (TerrainHorizon.hlsl's MountainSnow, in a compute shader) after a
    /// camera has drawn, with no mountain shade: the same as the spray's answer (SkyRig.CloudSun), and none where there is
    /// to be none. On the GPU.
    /// </summary>
    public sealed class CloudShadeMapTests
    {
        const int Points = 4096;
        static readonly Vector3 Eye = new Vector3(1200, 3400, -700);

        SkyRig _sky;
        Camera _cam;
        RenderTexture _target;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            Shader.SetGlobalVector("_MountainLight", Vector4.zero);
            Shader.SetGlobalTexture("_MountainHorizon", Texture2D.blackTexture);
            _sky = SkyRig.Create(new PackMeta { LonLat = new[] { -106.35, 39.6 }, ZMin = 2475, ZMax = 3500 }, hour: 9.5);
            _sky.SetWeather(Cover.Broken, false);
            _cam = new GameObject("Camera").AddComponent<Camera>();
            _cam.transform.position = Eye;
            _cam.targetTexture = _target = new RenderTexture(64, 36, 24);
        }

        [TearDown]
        public void TearDown()
        {
            if (_target == null) return;
            _cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(_target); // before the new scene, which destroys it too
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        /// <summary>the direct light's share the shaders give at points up to <paramref name="reach"/> m from the camera</summary>
        static float[] Drawn(float reach, out Vector3[] at)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/HorizonCheck.compute");
            var rnd = new System.Random(712);
            float Spread() => (float)(rnd.NextDouble() * 2 - 1) * reach;
            at = Enumerable.Range(0, Points)
                .Select(_ => new Vector3(Eye.x + Spread(), 2500 + 1300 * (float)rnd.NextDouble(), Eye.z + Spread())).ToArray();
            var got = new Vector2[Points];
            using ComputeBuffer a = new ComputeBuffer(Points, 16), o = new ComputeBuffer(Points, 8);
            a.SetData(at.Select(p => (Vector4)p).ToArray());
            int k = cs.FindKernel("Sun");
            cs.SetBuffer(k, "At", a);
            cs.SetBuffer(k, "Out", o);
            cs.Dispatch(k, Points / 64, 1, 1);
            o.GetData(got);
            Assert.That(got.All(v => v.x == v.y), "a cloud takes the scattered light with the direct");
            return got.Select(v => v.x).ToArray();
        }

        void TheMapIsTheSpraysAnswer(string when)
        {
            _cam.Render();
            var got = Drawn(9000, out var at);
            int off = 0, dark = 0, open = 0;
            for (int i = 0; i < Points; i++)
            {
                var (x, y, z) = WorldFrame.ToPack(at[i]);
                double want = _sky.CloudSun(x, y, z);
                if (Math.Abs(want - got[i]) > 0.06) off++;
                if (want < 0.5) dark++;
                if (want > 0.99) open++;
            }
            Assert.That(off, Is.LessThan(Points / 50), $"{when}: the same shade"); // the map blends over 50 m at an edge
            Assert.That(dark, Is.GreaterThan(Points / 20), $"{when}: some ground in the shade");
            Assert.That(open, Is.GreaterThan(Points / 5), $"{when}: some in the sun");
        }

        [Test]
        public void TheSnowsShadeIsTheSpraysAndFollowsTheClouds()
        {
            TheMapIsTheSpraysAnswer("at once");
            foreach (double on in new[] { 2.0, 4.9, 5.1, 7 })
            {
                _sky.CloudTime = on;
                TheMapIsTheSpraysAnswer($"{on} s on");
            }
            _sky.CloudTime = 0;
            TheMapIsTheSpraysAnswer("the wind set back");
            _cam.transform.position += new Vector3(3000, 0, -2000);
            TheMapIsTheSpraysAnswer("the camera moved");
            _cam.transform.position = Eye;
            _sky.CloudTime = 900;
            TheMapIsTheSpraysAnswer("a quarter of an hour on");
            _sky.Clock.SetTime(false, 13);
            _sky.ApplyClock();
            TheMapIsTheSpraysAnswer("at 13:00");
        }

        [Test]
        public void ItIsDrawnAgainOnlyOnceItIsOld()
        {
            using var pass = new CloudShadePass(new Material(Resources.Load<Shader>("CloudShade")));
            double[] sun = { 0.6, 0, 0.8 };
            Vector3 eye = Eye;
            bool Drawn(double time, double cover = 0.31, double strength = 0.75) => pass.Aim(eye, sun, time, cover, strength);
            Assert.That(Drawn(100), "the first");
            Assert.That(Drawn(100), Is.False, "a second camera, the same frame");
            Assert.That(Drawn(104.9), Is.False, "under 5 s of wind");
            Assert.That(Drawn(105.1), "over 5 s");
            Assert.That(Drawn(105), "the wind set back");
            eye.x += 120;
            Assert.That(Drawn(105), Is.False, "120 m on");
            eye.x += 180;
            Assert.That(Drawn(105), "300 m on");
            Assert.That(Drawn(105, cover: 0.42), "more cloud");
            Assert.That(Drawn(105, 0.42, 0.6), "a weaker shade");
            sun = new[] { 0.61, 0, 0.7924 };
            Assert.That(Drawn(105, 0.42, 0.6), "the sun moved");
        }

        [Test]
        public void PastTheMapItIsAllSun()
        {
            _cam.Render();
            var got = Drawn(60000, out var at);
            for (int i = 0; i < Points; i++)
                if (Mathf.Max(Mathf.Abs(at[i].x - Eye.x), Mathf.Abs(at[i].z - Eye.z)) > 20000) Assert.AreEqual(1f, got[i], $"{at[i]}");
        }

        void NoShade(string why)
        {
            _cam.Render();
            Assert.That(Drawn(9000, out _), Has.All.EqualTo(1f), why);
        }

        [Test]
        public void NoneInTheOtherWeathersOverTheMapOrSwitchedOff()
        {
            TheMapIsTheSpraysAnswer("broken cloud");
            foreach (var c in new[] { Cover.Off, Cover.Overcast, Cover.Storm })
            {
                _sky.SetWeather(c, false);
                NoShade($"{c}");
            }
            _sky.SetWeather(Cover.Broken, false);
            _sky.Overview = true;
            NoShade("the mountain view");
            _sky.Overview = false;
            _sky.CloudShadows = false;
            NoShade("-nocloudshade");
            _sky.CloudShadows = true;
            TheMapIsTheSpraysAnswer("and back");
        }

        [Test]
        public void NoneForACameraIndoorsOrOnceTheSkyIsGone()
        {
            _cam.Render();
            _cam.cullingMask = ~(1 << _sky.gameObject.layer);
            NoShade("indoors, the ride's sky still there");
            _cam.cullingMask = ~0;
            TheMapIsTheSpraysAnswer("outside again");
            UnityEngine.Object.DestroyImmediate(_sky.gameObject);
            Assert.That(Drawn(9000, out _), Has.All.EqualTo(1f), "the sky gone");
        }
    }
}
