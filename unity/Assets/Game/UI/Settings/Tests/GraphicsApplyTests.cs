using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The command line's sun shadow overrides over Settings > Graphics (TS Session.ts applyGraphics): -shadowtype's
    /// filters, -shadowsize on URP's power-of-two sides, -csm and -nocsm over Cascaded shadows; Restore puts the URP
    /// asset back.
    /// </summary>
    public sealed class GraphicsApplyTests
    {
        [Test]
        public void ShadowTypes()
        {
            Assert.That(GraphicsApply.SunShadows(true, null), Is.EqualTo((LightShadows.Soft, SoftShadowQuality.UsePipelineSettings)), "soft, TS's default");
            Assert.That(GraphicsApply.SunShadows(true, ShadowFilter.Soft), Is.EqualTo((LightShadows.Soft, SoftShadowQuality.UsePipelineSettings)));
            Assert.That(GraphicsApply.SunShadows(true, ShadowFilter.Pcf), Is.EqualTo((LightShadows.Soft, SoftShadowQuality.Low)), "pcf: URP's 4 taps");
            Assert.That(GraphicsApply.SunShadows(true, ShadowFilter.Basic).Item1, Is.EqualTo(LightShadows.Hard), "basic: unfiltered");
            Assert.That(GraphicsApply.SunShadows(true, ShadowFilter.Off).Item1, Is.EqualTo(LightShadows.None), "off with Shadows on");
            Assert.That(GraphicsApply.SunShadows(false, ShadowFilter.Basic).Item1, Is.EqualTo(LightShadows.None), "Shadows off wins over a type");
        }

        [Test]
        public void ShadowSizes()
        {
            Assert.That((GraphicsApply.ShadowMapSize(null, "high"), GraphicsApply.ShadowMapSize(null, "medium")), Is.EqualTo((4096, 2048)), "Detail's");
            Assert.That((GraphicsApply.ShadowMapSize(null, "high", 2), GraphicsApply.ShadowMapSize(null, "medium", 2)), Is.EqualTo((8192, 4096)),
                "two maps side by side, each of Detail's size");
            Assert.That((GraphicsApply.ShadowMapSize(null, "high", 4), GraphicsApply.ShadowMapSize(1024, "high", 2)), Is.EqualTo((4096, 1024)),
                "four share Detail's; -shadowsize is the whole of it");
            Assert.That(GraphicsApply.ShadowMapSize(2048, "high"), Is.EqualTo(2048), "-shadowsize over Detail");
            Assert.That(GraphicsApply.ShadowMapSize(3000, "low"), Is.EqualTo(2048), "the nearest power of two");
            Assert.That((GraphicsApply.ShadowMapSize(1, "low"), GraphicsApply.ShadowMapSize(1e12, "low")), Is.EqualTo((256, 8192)), "URP's 256 to 8192");
        }

        [Test]
        public void ApplyTakesTheOverridesAndRestorePutsTheAssetBack()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) Assert.Ignore("no URP asset");
            var before = (urp.mainLightShadowmapResolution, urp.shadowCascadeCount);
            int frameRate = Application.targetFrameRate;
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            try
            {
                var s = Settings.Defaults();
                s["shadows"] = true;
                s["csmExperimental"] = true;
                GraphicsApply.Apply(s, sun, new ShadowOptions { Type = ShadowFilter.Pcf, Size = 1024 });
                Assert.That((sun.shadows, sun.GetComponent<UniversalAdditionalLightData>().softShadowQuality), Is.EqualTo((LightShadows.Soft, SoftShadowQuality.Low)));
                Assert.That((urp.mainLightShadowmapResolution, urp.shadowCascadeCount), Is.EqualTo((1024, 4)), "-shadowsize, and the setting's cascades");
                GraphicsApply.Apply(s, sun, new ShadowOptions { Csm = true, NoCsm = true, Type = ShadowFilter.Off });
                Assert.That((sun.shadows, urp.shadowCascadeCount), Is.EqualTo((LightShadows.None, 1)), "-shadowtype off; -nocsm wins over the setting and -csm");
                s["csmExperimental"] = false;
                GraphicsApply.Apply(s, sun, new ShadowOptions { Csm = true });
                Assert.That(urp.shadowCascadeCount, Is.EqualTo(4), "-csm over the setting");
                GraphicsApply.Apply(s, sun);
                Assert.That((urp.mainLightShadowmapResolution, urp.shadowCascadeCount), Is.EqualTo((4096, 2)), "Medium: a near map and a far one");
                s["quality"] = "low";
                GraphicsApply.Apply(s, sun);
                Assert.That((urp.mainLightShadowmapResolution, urp.shadowCascadeCount), Is.EqualTo((2048, 1)), "Low: one");
            }
            finally
            {
                GraphicsApply.Restore();
                Application.targetFrameRate = frameRate;
                Object.DestroyImmediate(sun.gameObject);
            }
            Assert.That((urp.mainLightShadowmapResolution, urp.shadowCascadeCount), Is.EqualTo(before), "Restore");
        }
    }
}
