using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: three's MeshStandardMaterial as URP Lit, cloned from the pipeline's default material (so the Lit shader is
    /// in every build). Colours are sRGB hex as in TS; roughness becomes smoothness 1 - r.
    /// </summary>
    static class PropMaterial
    {
        public static Material Lit(string name, string color, float roughness, float metalness = 0, Texture map = null, string emissive = null, Texture emissiveMap = null, float emissiveIntensity = 1)
        {
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = name };
            m.SetColor("_BaseColor", Canvas2D.Hex(color));
            if (map != null) m.SetTexture("_BaseMap", map);
            m.SetFloat("_Smoothness", 1 - roughness);
            m.SetFloat("_Metallic", metalness);
            if (emissive != null)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", (Color)Canvas2D.Hex(emissive) * emissiveIntensity);
                if (emissiveMap != null) m.SetTexture("_EmissionMap", emissiveMap);
            }
            return m;
        }

        /// <summary>Destroy in play mode, DestroyImmediate in edit mode (tests, StillCapture)</summary>
        public static void Destroy(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        /// <summary>a child holding a mesh with its materials, shadows on unless told</summary>
        public static GameObject Part(Transform parent, string name, Mesh mesh, bool castShadows, params Material[] mats)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }
    }
}
