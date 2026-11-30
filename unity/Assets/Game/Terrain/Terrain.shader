// FEAT-430 (U-41): the production terrain's plain look, U-11's spike shader on TerrainLod's vertex layout. Snow, rock
// where the pack mask says (mask r) or the face is too steep to hold snow; URP's main light (with its shadows) plus
// ambient (SampleSH). It outputs linear light with no fog or haze: U-56's atmosphere pass adds haze and tone mapping.
// Depth: the DepthOnly and ShadowCaster passes write it like the forward pass, so _CameraDepthTexture holds the terrain.
// U-42 replaces the look; it keeps the inputs (ChunkMesh.TerrainVertex):
//   NORMAL     smooth normal from the chunk's heights
//   COLOR      pack mask on chunks of 8 m and finer: r rock, g scree, b groomed, a canopy (zero on coarser chunks)
//   TEXCOORD0  chunk UV, 0..1 from the chunk's south-west corner (TerrainChunk.MinX/MinY/Size give the pack rect)
//   TEXCOORD1  lod: x level, y grid spacing (m), z 1 on skirt vertices
//   TEXCOORD2  U-43 mogul field inputs, TEXCOORD3 its tree line weight (Moguls.hlsl; keep its two calls below)
//   world position from the transform; pack x, y = world x, z + _TerrainPackOrigin.xy (global, set by TerrainLod)
// U-49's snow sag (Snow/SnowDeform.hlsl, keyword _SNOW_DEFORM, on while SnowDeform runs): the forward, depth and
// depth-normals vertices go through SnowSag (adds SnowDeformSagAt) and the forward pass tilts the normal with SnowDeformTilt.
// Debug (the seam check): _LevelTint 1 tints each LOD level and draws the quad grid and chunk borders; _HideSkirts 1
// drops the skirts so any crack between chunks shows the camera's clear colour.
Shader "SnowboardAnywhere/Terrain"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.95, 0.96, 1, 1)
        _Rock ("Rock", Color) = (0.36, 0.34, 0.32, 1)

        _SteepRock ("Steep rock (slope cos min, max)", Vector) = (0.5, 0.62, 0, 0)
        _LevelTint ("Debug: LOD level tint and grid", Float) = 0
        _HideSkirts ("Debug: hide skirts", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Game/Snow/SnowDeform.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Snow, _Rock;
            float _LevelTint, _HideSkirts;
            float4 _SteepRock;
        CBUFFER_END
        float3 SnowSag(float3 ws)
        {
        #if defined(_SNOW_DEFORM)
            ws.y += SnowDeformSagAt(ws);
        #endif
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _SNOW_DEFORM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Moguls.hlsl"

            struct A { float4 pos : POSITION; float3 nor : NORMAL; half4 mask : COLOR; float2 uv : TEXCOORD0; float3 lod : TEXCOORD1; float4 mogul : TEXCOORD2; float mogLine : TEXCOORD3; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 mask : COLOR; float2 uv : TEXCOORD2; float3 lod : TEXCOORD3; float4 mogul : TEXCOORD4; float mogLine : TEXCOORD5; };

            V vert(A a)
            {
                V o;
                o.ws = SnowSag(TransformObjectToWorld(a.pos.xyz));
                o.cs = TransformWorldToHClip(o.ws);
                o.nor = TransformObjectToWorldNormal(a.nor);
                o.mask = a.mask;
                o.uv = a.uv;
                o.lod = a.lod;
                o.mogul = a.mogul;
                o.mogLine = a.mogLine;
                return o;
            }

            half3 LevelHue(float l)
            {
                float h = frac(l * 0.137);
                return saturate(abs(frac(h + float3(0, 0.667, 0.333)) * 6 - 3) - 1);
            }

            half4 frag(V i) : SV_Target
            {
                if (_HideSkirts > 0.5 && i.lod.z > 0) discard;
                float3 n = normalize(i.nor);
                half rock = max(i.mask.r, 1 - smoothstep(_SteepRock.x, _SteepRock.y, n.y));
            #if defined(_SNOW_DEFORM)
                n = SnowDeformTilt(i.ws, n, 1 - smoothstep(0.35, 0.6, rock));
            #endif
                half3 alb = lerp(_Snow.rgb, _Rock.rgb, smoothstep(0.35, 0.6, rock));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                MogulShade(i.ws, i.mogul, i.mogLine, 1 - smoothstep(0.35, 0.6, rock), distance(_WorldSpaceCameraPos, i.ws), sun.direction, n, alb);
                MogulDebug(i.mogul, alb);
                half3 c = alb * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + SampleSH(n));
                if (_LevelTint > 0.5)
                {
                    c = c * 0.5 + LevelHue(i.lod.x) * 0.5;
                    float2 g = i.uv * 32, w = fwidth(g);
                    float2 q = abs(frac(g + 0.5) - 0.5) / max(w, 1e-5);
                    c *= lerp(0.55, 1, saturate(min(q.x, q.y))); // quad grid
                    float2 e = min(i.uv, 1 - i.uv) / max(fwidth(i.uv), 1e-6);
                    c = lerp(half3(0, 0, 0), c, saturate(min(e.x, e.y) - 0.5)); // chunk border, dark
                    return half4(c, 1);
                }
                return half4(c, 1); // linear light, no fog or haze: the atmosphere pass (U-56) adds those and tone maps
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(float4 pos : POSITION, float3 nor : NORMAL) : SV_POSITION
            {
                float4 cs = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(pos.xyz), TransformObjectToWorldNormal(nor), _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                return cs;
            }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }

        // the depth prepass URP runs when a feature needs normals (the PC renderer's SSAO): without this pass the terrain
        // was missing from _CameraDepthTexture (U-56's report; a Lit cube showed, the terrain read the far plane)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile _ _SNOW_DEFORM
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct V { float4 cs : SV_POSITION; float3 nor : TEXCOORD0; float skirt : TEXCOORD1; };
            V vert(float4 pos : POSITION, float3 nor : NORMAL, float3 lod : TEXCOORD1)
            {
                V o; o.cs = TransformWorldToHClip(SnowSag(TransformObjectToWorld(pos.xyz))); o.nor = TransformObjectToWorldNormal(nor); o.skirt = lod.z; return o;
            }
            half4 frag(V i) : SV_Target
            {
                if (_HideSkirts > 0.5 && i.skirt > 0) discard;
                float3 n = normalize(i.nor);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _SNOW_DEFORM
            struct V { float4 cs : SV_POSITION; float skirt : TEXCOORD0; };
            V vert(float4 pos : POSITION, float3 lod : TEXCOORD1) { V o; o.cs = TransformWorldToHClip(SnowSag(TransformObjectToWorld(pos.xyz))); o.skirt = lod.z; return o; }
            // URP may render the depth texture as a colour target (a depth prepass, MSAA): the colour must be the depth, as
            // URP's own DepthOnlyFragment returns; "return 0" left _CameraDepthTexture at the far plane (U-56's report)
            float frag(V i) : SV_Target { if (_HideSkirts > 0.5 && i.skirt > 0) discard; return i.cs.z; }
            ENDHLSL
        }
    }
}
