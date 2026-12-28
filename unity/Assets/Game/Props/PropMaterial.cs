using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// three's MeshStandardMaterial as URP Lit with the mountains' shade (World/Shaders/OutdoorLit.shader), cloned from
    /// Resources/PropLit.mat, PropLitEmission.mat or PropLitClip.mat. Those assets put the shader and its emission and cut-out
    /// variants in a player build, which strips the variants no built material uses. Colours are sRGB hex as in TS; roughness
    /// becomes smoothness 1 - r.
    /// </summary>
    static class PropMaterial
    {
        /// <summary>1 on a material indoors: its glow is whole whatever the light outside (OutdoorLit.shader)</summary>
        public static readonly int Indoors = Shader.PropertyToID("_ClearCoatMask");

        static Material _plain, _emission, _clip;

        public static Material Lit(string name, string color, float roughness, float metalness = 0, Texture map = null, string emissive = null, Texture emissiveMap = null, float emissiveIntensity = 1)
        {
            var source = emissive == null ? Base(ref _plain, "PropLit") : Base(ref _emission, "PropLitEmission");
            var m = new Material(source) { name = name };
            m.SetColor("_BaseColor", Canvas2D.Hex(color));
            if (map != null) m.SetTexture("_BaseMap", map);
            m.SetFloat("_Smoothness", 1 - roughness);
            m.SetFloat("_Metallic", metalness);
            if (emissive != null)
            {
                m.SetColor("_EmissionColor", (Color)Canvas2D.Hex(emissive) * emissiveIntensity);
                if (emissiveMap != null) m.SetTexture("_EmissionMap", emissiveMap);
            }
            return m;
        }

        /// <summary>
        /// printed fabric cut out where its picture is clear, with a little of the day coming through it so it reads against the
        /// sun; it goes down with the light there is
        /// </summary>
        public static Material Banner(string name, Texture map)
        {
            var m = new Material(Base(ref _clip, "PropLitClip")) { name = name };
            m.SetTexture("_BaseMap", map);
            m.SetTexture("_EmissionMap", map);
            m.SetColor("_EmissionColor", Canvas2D.Hex("#6a6a6a"));
            return m;
        }

        static Material Base(ref Material cached, string path) =>
            cached != null ? cached
            : cached = Resources.Load<Material>(path) ?? throw new MissingReferenceException($"Resources/{path}.mat is missing");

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
