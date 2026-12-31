using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Pack;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>The weather drawn reaches the snow's shaders as flat light, whichever way the sky was told of it.</summary>
    public sealed class FlatLightTests
    {
        [SetUp] public void EmptyScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);

        /// <summary>the shader tests after this one draw a clear day</summary>
        [TearDown]
        public void ClearDay()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            Shader.SetGlobalFloat("_TerrainFlat", 0);
            Shader.SetGlobalFloat("_SunDiffuse", 0);
        }

        static float Flat => Shader.GetGlobalFloat("_TerrainFlat");

        static SkyRig Sky() => SkyRig.Create(new PackMeta { LonLat = new[] { -106.07, 39.48 }, ZMin = 2800, ZMax = 3900 }, hour: 13);

        [Test]
        public void EachWeatherSetsIt()
        {
            var sky = Sky();
            foreach (Cover c in Enum.GetValues(typeof(Cover)))
            {
                sky.Clock.SetTime(false, 13);
                sky.SetWeather(Cover.Storm, false);
                Assert.That(Flat, Is.EqualTo(1f), "a storm");
                sky.SetWeather(c, false);
                float want = c == Cover.Storm ? 1f : c == Cover.Overcast || c == Cover.Flurries ? 0.85f : 0f;
                Assert.That(Flat, Is.EqualTo(want), $"{c} after a storm");
                sky.Clock.SetTime(false, 9);
                sky.Follow();
                Assert.That(Flat, Is.EqualTo(want), $"{c} once the sun has moved");
            }
        }

        [Test]
        public void ADecksBrightSideReachesTheShadowsAndTheSnowsShape()
        {
            var sky = Sky();
            void Sees(Cover c, float shadow)
            {
                sky.SetWeather(c, false);
                Assert.That(sky.Sun.shadowStrength, Is.EqualTo(shadow).Within(1e-5), $"{c}: cast");
                Assert.That(Shader.GetGlobalFloat("_SunDiffuse"), Is.EqualTo(1 - shadow).Within(1e-5), $"{c}: the snow's shaders");
            }
            foreach (var deck in new[] { Cover.Overcast, Cover.Flurries }) Sees(deck, (float)SkyLight.BrightSide);
            Sees(Cover.Storm, 0);
            Sees(Cover.SunnySnow, 1);
            sky.SetWeather(Cover.Overcast, false);
            float sided = sky.Sun.intensity;
            sky.BrightSide = 0;
            Assert.That(sky.Sun.intensity, Is.LessThan(0.5f * sided), "-brightSide 0, live");
            Sees(Cover.Overcast, 0);
            sky.BrightSide = null;
            Sees(Cover.Overcast, (float)SkyLight.BrightSide);
        }

        [Test]
        public void TheMountainViewsStormIsOvercast()
        {
            var sky = Sky();
            sky.SetWeather(Cover.Storm, false);
            sky.Overview = true;
            Assert.That(Flat, Is.EqualTo(0.85f), "over the mountain");
            sky.Overview = false;
            Assert.That(Flat, Is.EqualTo(1f), "back on the snow");
        }

        [Test]
        public void ANewPacksSkyStartsAtItsOwnWeather()
        {
            var old = Sky();
            old.SetWeather(Cover.Storm, false);
            Sky();
            Assert.That(Flat, Is.EqualTo(0f), "the new sky's scattered cloud");
            UnityEngine.Object.DestroyImmediate(old.gameObject);
            Assert.That(Flat, Is.EqualTo(0f), "the old sky gone");
        }
    }
}
