using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The forest's tree shade map (<see cref="TreeShade"/>): fed every streamed cell, redrawn round the camera, and the
    /// terrain's handover to it from the real shadow map (_TerrainShadeNear, TS RideFrame's setTreeShadeGate).
    /// </summary>
    public sealed partial class TreeRenderer
    {
        static readonly int ShadeNearId = Shader.PropertyToID("_TerrainShadeNear");

        [Tooltip("px per side of the tree shade map's layers, read at Init (TS 2048, 1024 on -lowgfx); 0: none, the 4 m map alone")]
        public int shadeSize = 2048;

        /// <summary>the drawn trees' shadows past the shadow map; null when <see cref="shadeSize"/> is 0 or its shader is missing</summary>
        public TreeShade Shade { get; private set; }

        /// <summary>no shade map, no sun to draw it from (<see cref="TickShade"/> skips it), or every layer drawn</summary>
        bool ShadeSettled => Shade == null || RenderSettings.sun == null || Shade.Layers.Idle;

        void InitShade()
        {
            TreeShade.Off();
            if (shadeSize <= 0) return;
            var shader = Resources.Load<Shader>("TreeShade");
            if (shader == null) { Debug.LogError("[trees] Resources/TreeShade.shader is missing: no tree shade map"); return; }
            Shade = new TreeShade(shadeSize, shader);
        }

        void ReleaseShade()
        {
            Shade?.Dispose();
            Shade = null;
        }

        /// <summary>m from the camera the trees cast into the main light's shadow map to (the shadow distance and a crown's
        /// reach past it); at most 0 when they cast none</summary>
        float CasterReach(UniversalRenderPipelineAsset urp) =>
            castShadows && urp != null && urp.supportsMainLightShadows ? urp.shadowDistance + TreeShadeLayers.CasterMargin : -1;

        /// <summary>per tick, after the bands: where the terrain takes the shade map over, and the map's redraw</summary>
        void TickShade(double camX, double camY)
        {
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var sun = RenderSettings.sun;
            bool real = sun != null && sun.shadows != LightShadows.None;
            float b1 = edges[1];
            var (from, full) = TreeShadeLayers.Gate(real ? CasterReach(urp) : -1, b1, TreeBands.FadeWidth(b1) / 2,
                urp != null ? urp.cascadeBorder : 0);
            Shader.SetGlobalVector(ShadeNearId, new Vector4(from, full));
            if (Shade == null || sun == null) return;
            var toSun = -sun.transform.forward;
            Shade.Update(camX, camY, new Vector3(toSun.x, toSun.z, toSun.y)); // pack frame: x east, y north, z up
        }
    }
}
