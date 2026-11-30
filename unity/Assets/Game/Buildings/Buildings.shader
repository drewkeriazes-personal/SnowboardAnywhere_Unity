// FEAT-442 (U-53): the buildings, vertex-coloured (TS MeshStandardMaterial with vertexColors, roughness 0.85, no metal):
// sun with the main light's shadow plus a flat sky fill, and aerial haze toward the sky colour with distance, as the
// spike terrain lights the snow, so the two sit together in a still until U-42 and U-56 bring the real terrain and sky.
Shader "SnowboardAnywhere/Buildings"
{
    Properties
    {
        _Fill ("Sky fill", Color) = (0.42, 0.48, 0.6, 1)
        _Haze ("Haze", Color) = (0.62, 0.74, 0.9, 1)
        _HazeDist ("Haze distance (m)", Float) = 45000
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Fill, _Haze;
            float _HazeDist;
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

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.nor);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half3 c = i.col.rgb * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + _Fill.rgb * (0.6 + 0.4 * n.y));
                float d = distance(i.ws, _WorldSpaceCameraPos);
                return half4(lerp(c, _Haze.rgb, 1 - exp(-d / _HazeDist)), 1);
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
