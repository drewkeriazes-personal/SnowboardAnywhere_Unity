using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The yeti drawn as a speck in front of the camera while a ride loads (YetiWarmUp): every mesh of him is drawn, and there
    /// is nothing of him to see. Play mode, on the GPU.
    /// </summary>
    public sealed class YetiWarmUpTests
    {
        const int Wide = 1280, High = 720;
        Monsters _monsters;
        Camera _cam;
        RenderTexture _target;
        Texture2D _read;

        [TearDown]
        public void Gone()
        {
            _monsters?.Destroy();
            if (_cam != null) Object.DestroyImmediate(_cam.gameObject);
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_read);
        }

        /// <summary>the pixels something is drawn on</summary>
        int Drawn()
        {
            _cam.Render();
            RenderTexture.active = _target;
            _read.ReadPixels(new Rect(0, 0, Wide, High), 0, 0);
            RenderTexture.active = null;
            return _read.GetPixels32().Count(p => p.g > 40 || p.r < 200 || p.b < 200);
        }

        static List<SkinnedMeshRenderer> Meshes() => Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.enabled && r.name.StartsWith("Yeti_LOD")).ToList();

        [UnityTest]
        public IEnumerator NothingOfHimShowsWhileHeWarmsUpAndHisHairIsBackAfter()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            var scene = SceneManager.CreateScene("yeti warm-up");
            SceneManager.SetActiveScene(scene);
            // alone in it: the sky of a ride another test left running is drawn into every camera
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene"))
                    yield return SceneManager.UnloadSceneAsync(other);
            }
            foreach (var other in Camera.allCameras) other.gameObject.SetActive(false);
            _cam = new GameObject("eye") { tag = "MainCamera" }.AddComponent<Camera>();
            _cam.fieldOfView = 60;
            _cam.nearClipPlane = 0.1f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Color.magenta;
            _cam.targetTexture = _target = new RenderTexture(Wide, High, 24);
            _read = new Texture2D(Wide, High, TextureFormat.RGBA32, false);
            Assert.AreEqual(0, Drawn(), "an empty view");

            _monsters = new Monsters();
            yield return null;
            int frames = 0, most = 0, meshes = 0;
            for (; Meshes().Count > 0; frames++)
            {
                Assert.Less(frames, 10, "the warm-up ends");
                most = Mathf.Max(most, Drawn());
                meshes = Mathf.Max(meshes, Meshes().Count);
                yield return null;
            }
            TestContext.WriteLine($"{frames} frames, {meshes} meshes, at most {most} pixels");
            Assert.That(frames, Is.GreaterThanOrEqualTo(3));
            Assert.AreEqual(9, meshes, "a body and both heads at three distances");
            Assert.That(most, Is.LessThanOrEqualTo(9), "a speck");

            _cam.transform.SetPositionAndRotation(new Vector3(0, 2, 8), Quaternion.Euler(0, 180, 0));
            _monsters.Update(new List<MonsterState> { new MonsterState { id = 0, z = 0, speed = 9, mode = MonsterMode.trail } },
                new PlaneGround(0), 1 / 60f);
            Assert.That(Drawn(), Is.GreaterThan(5000), "he is there");
            var block = new MaterialPropertyBlock();
            foreach (var r in Meshes())
            {
                r.GetPropertyBlock(block);
                Assert.Zero(block.GetFloat("_YetiSpeck"), $"{r.name}: his hair hangs and swings");
            }
        }
    }
}
