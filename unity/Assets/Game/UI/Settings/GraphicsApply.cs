using SnowboardAnywhere.Game.Options;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the command line's sun shadow overrides over Settings > Graphics (TS Session.ts applyGraphics)</summary>
    public struct ShadowOptions
    {
        /// <summary>-csm, -nocsm: force the cascades on or off (off wins)</summary>
        public bool Csm, NoCsm;
        /// <summary>-shadowtype (null: soft, TS's PCFSoftShadowMap)</summary>
        public ShadowFilter? Type;
        /// <summary>-shadowsize: the shadow map's side in texels (null: Detail's)</summary>
        public double? Size;
    }

    /// <summary>
    /// FEAT-455 (U-72): Settings > Graphics on URP. TS's quality fields where Unity has the system: Shadows turns the
    /// sun's shadows on or off, Detail sets the shadow map (High 4096, else 2048, TS FEAT-237), Cascaded shadows is four
    /// cascades against one (TS: off is a single shadow camera around the rider), Resolution is URP's render scale, and the
    /// Frame cap is Application.targetFrameRate (0 draws as fast as the display goes). Trees, Forest and Snow dents are
    /// saved for U-45 and U-49. The URP asset is a project asset, so the Editor would keep these on it after play mode:
    /// `Restore` puts its values back when the app ends.
    /// </summary>
    public static class GraphicsApply
    {
        static UniversalRenderPipelineAsset urp;
        static (float scale, int shadowRes, int cascades)? original;

        public static void Apply(Settings s, Light sun, ShadowOptions o = default)
        {
            if (sun != null)
            {
                var (shadows, quality) = SunShadows(s.on("shadows"), o.Type);
                sun.shadows = shadows;
                if (!sun.TryGetComponent(out UniversalAdditionalLightData light)) light = sun.gameObject.AddComponent<UniversalAdditionalLightData>();
                light.softShadowQuality = quality;
            }
            Application.targetFrameRate = s.num("targetFps") > 0 ? (int)s.num("targetFps") : -1;
            urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            original ??= (urp.renderScale, urp.mainLightShadowmapResolution, urp.shadowCascadeCount);
            urp.renderScale = Mathf.Clamp((float)s.num("pixelRatio"), 0.1f, 2);
            urp.mainLightShadowmapResolution = ShadowMapSize(o.Size, s.str("quality"));
            urp.shadowCascadeCount = (s.on("csmExperimental") || o.Csm) && !o.NoCsm ? 4 : 1;
        }

        /// <summary>the camera drawn by the pipeline's renderer with this ambient occlusion (null: left as it is)</summary>
        public static void SetAo(Camera cam, AmbientOcclusion? ao)
        {
            if (ao != null) cam.GetUniversalAdditionalCameraData().SetRenderer((int)ao);
        }

        /// <summary>
        /// TS FEAT-237's filters on URP: off (or Shadows off) none; basic URP's hard shadows (TS BasicShadowMap, unfiltered);
        /// pcf soft at Low, URP's 4 PCF taps (TS PCFShadowMap); soft, the default, soft at the pipeline's quality
        /// </summary>
        public static (LightShadows, SoftShadowQuality) SunShadows(bool shadowsOn, ShadowFilter? type)
        {
            if (!shadowsOn || type == ShadowFilter.Off) return (LightShadows.None, SoftShadowQuality.UsePipelineSettings);
            if (type == ShadowFilter.Basic) return (LightShadows.Hard, SoftShadowQuality.UsePipelineSettings);
            return (LightShadows.Soft, type == ShadowFilter.Pcf ? SoftShadowQuality.Low : SoftShadowQuality.UsePipelineSettings);
        }

        /// <summary>
        /// -shadowsize over Detail's side (High 4096, else 2048): URP takes a power of two from 256 to 8192 (its
        /// ShadowResolution), so the nearest one
        /// </summary>
        public static int ShadowMapSize(double? size, string quality)
        {
            if (size == null) return quality == "high" ? 4096 : 2048;
            return Mathf.Clamp(Mathf.ClosestPowerOfTwo((int)System.Math.Min(size.Value, 1 << 20)), 256, 8192);
        }

        public static void Restore()
        {
            if (urp == null || original == null) return;
            urp.renderScale = original.Value.scale;
            urp.mainLightShadowmapResolution = original.Value.shadowRes;
            urp.shadowCascadeCount = original.Value.cascades;
            original = null;
        }
    }
}
