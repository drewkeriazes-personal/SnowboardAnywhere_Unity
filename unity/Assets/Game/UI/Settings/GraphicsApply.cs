using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.UI
{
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

        public static void Apply(Settings s, Light sun)
        {
            if (sun != null) sun.shadows = s.on("shadows") ? LightShadows.Soft : LightShadows.None;
            Application.targetFrameRate = s.num("targetFps") > 0 ? (int)s.num("targetFps") : -1;
            urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            original ??= (urp.renderScale, urp.mainLightShadowmapResolution, urp.shadowCascadeCount);
            urp.renderScale = Mathf.Clamp((float)s.num("pixelRatio"), 0.1f, 2);
            urp.mainLightShadowmapResolution = s.str("quality") == "high" ? 4096 : 2048;
            urp.shadowCascadeCount = s.on("csmExperimental") ? 4 : 1;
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
