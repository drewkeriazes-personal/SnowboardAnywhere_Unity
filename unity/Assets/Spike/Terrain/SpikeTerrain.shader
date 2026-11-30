// FEAT-403 (U-11 spike): plain snow and rock for the chunked terrain. Rock where the pack mask says (vertex colour r) or
// the face is too steep to hold snow; sun plus a flat sky fill; aerial haze toward the sky colour with distance.
// Vertex colour g is the chunk's LOD level / 14, tinted when _LevelTint is 1 (the far-ring view).
Shader "SnowboardAnywhere/SpikeTerrain"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.95, 0.96, 1, 1)
        _Rock ("Rock", Color) = (0.36, 0.34, 0.32, 1)
        _Fill ("Sky fill", Color) = (0.42, 0.48, 0.6, 1)
        _Haze ("Haze", Color) = (0.62, 0.74, 0.9, 1)
        _HazeDist ("Haze distance (m)", Float) = 45000
        _SteepRock ("Steep rock (slope cos min, max)", Vector) = (0.5, 0.62, 0, 0)
        _LevelTint ("LOD level tint", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Snow, _Rock, _Fill, _Haze;
            float _HazeDist, _LevelTint;
            float4 _SteepRock;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // U-14's shadows pass (SpikeMeasure -tslike): the main light's shadow map, when URP renders one
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A { float4 pos : POSITION; float3 nor : NORMAL; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 col : COLOR; };

            V vert(A a)
            {
                V o;
                o.ws = TransformObjectToWorld(a.pos.xyz);
                o.cs = TransformWorldToHClip(o.ws);
                o.nor = TransformObjectToWorldNormal(a.nor);
                o.col = a.col;
                return o;
            }

            half3 LevelHue(float l)
            {
                float h = frac(l * 14.0 * 0.137);
                return saturate(abs(frac(h + float3(0, 0.667, 0.333)) * 6 - 3) - 1);
            }

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.nor);
                half rock = max(i.col.r, 1 - smoothstep(_SteepRock.x, _SteepRock.y, n.y));
                half3 alb = lerp(_Snow.rgb, _Rock.rgb, smoothstep(0.35, 0.6, rock));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half3 c = alb * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + _Fill.rgb * (0.6 + 0.4 * n.y));
                c = lerp(c, c * 0.5 + LevelHue(i.col.g) * 0.5, _LevelTint);
                float d = distance(i.ws, _WorldSpaceCameraPos);
                c = lerp(c, _Haze.rgb, (1 - exp(-d / _HazeDist)) * (1 - _LevelTint));
                return half4(c, 1);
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

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 pos : POSITION) : SV_POSITION { return TransformObjectToHClip(pos.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
