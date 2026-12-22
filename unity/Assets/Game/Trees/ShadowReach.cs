using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// Shadow caster culling: a caster can darken a pixel the camera sees only if its bounds, swept along the sun's direction
    /// and widened by the soft-shadow filter's reach, touch the view frustum. When the bounds lie wholly outside one frustum
    /// plane and the sun never carries them back toward it, the whole shadow volume lies outside too. Conservative: a caster
    /// that could reach is always kept. TreeCull.compute runs the same test per instance (ShadowReaches).
    /// The sweep is not cut at the shadow distance: the terrain reads the shadow map with no distance fade
    /// (MainLightRealtimeShadow(shadowCoord)), so a receiver past it can still show a shadow.
    /// </summary>
    public static class ShadowReach
    {
        /// <summary>
        /// shadow texels a receiver's filter reads round its own: URP's High soft shadows are a 7x7 tent (3.5 texels) and
        /// each hardware compare sample reads a texel more
        /// </summary>
        public const float FilterTexels = 5;

        /// <summary>no test: every caster in the shadow distance is kept</summary>
        public static readonly Vector4 KeepAll = new Vector4(0, 0, 0, -1);

        /// <summary>
        /// the sun's travel direction (xyz) and the filter's reach in m (w) for the culls; w &lt; 0 keeps every caster (no
        /// <see cref="RenderSettings.sun"/>, or one that casts no shadows)
        /// </summary>
        public static Vector4 Of(Light sun, Camera cam, UniversalRenderPipelineAsset urp)
        {
            if (sun == null || sun.shadows == LightShadows.None || urp == null) return KeepAll;
            // the way the light travels (from the sun to the ground), not the way to the sun
            var dir = sun.transform.forward;
            return new Vector4(dir.x, dir.y, dir.z,
                FilterReach(urp.shadowDistance, cam.fieldOfView, cam.aspect, urp.mainLightShadowmapResolution, urp.shadowCascadeCount));
        }

        /// <summary>
        /// m the filter reaches at the coarsest cascade: its culling sphere is at most as wide as the distance to the
        /// frustum's corner at the shadow distance, over its tile, the map's side for one cascade and half of it for more
        /// (URP ShadowUtils.GetMaxTileResolutionInAtlas)
        /// </summary>
        public static float FilterReach(float shadowDistance, float fovDeg, float aspect, int resolution, int cascades)
        {
            float t = Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad);
            float corner = shadowDistance * Mathf.Sqrt(1 + t * t * (1 + aspect * aspect));
            int tile = cascades > 1 ? resolution / 2 : resolution;
            return FilterTexels * 2 * corner / Mathf.Max(tile, 1);
        }

        /// <summary>whether <paramref name="box"/>'s shadow can reach inside <paramref name="planes"/> (inward normals)</summary>
        public static bool Reaches(Plane[] planes, Bounds box, Vector4 reach)
        {
            if (reach.w < 0) return true;
            var dir = (Vector3)reach;
            foreach (var p in planes)
            {
                var n = p.normal;
                // the box's corner deepest into the plane's inside
                float nearest = p.GetDistanceToPoint(box.center)
                    + Mathf.Abs(n.x) * box.extents.x + Mathf.Abs(n.y) * box.extents.y + Mathf.Abs(n.z) * box.extents.z;
                if (nearest < -reach.w && Vector3.Dot(n, dir) <= 0) return false;
            }
            return true;
        }
    }
}
