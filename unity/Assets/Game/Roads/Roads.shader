// FEAT-443 (U-54): roads and bridges, lit like the terrain (Terrain.shader's contract): vertex colour as albedo (linear,
// as TS vertex colours are), URP's main light with its shadows plus ambient (SampleSH), linear light out with no fog or
// haze (the atmosphere pass adds those). Roads draw both faces pulled toward the camera (TS polygonOffset -2, -2) so
// the ribbon wins over the terrain it is draped on; bridges set Cull Back and no offset. Every pass carries the same
// offset, so the depth prepass (DepthNormals for SSAO, DepthOnly) and the forward pass agree.
Shader "SnowboardAnywhere/Roads"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        _OffsetFactor ("Depth offset factor", Float) = -2
        _OffsetUnits ("Depth offset units", Float) = -2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]
        Offset [_OffsetFactor], [_OffsetUnits]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Cull, _OffsetFactor, _OffsetUnits;
        CBUFFER_END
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

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.nor);
                n = front ? n : -n; // a ribbon seen from below (double sided, as TS)
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half3 c = i.col.rgb * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + SampleSH(n));
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Offset 0, 0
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

        // the prepass URP runs for SSAO (Terrain.shader's note): without it the roads and bridges would be missing from
        // _CameraDepthTexture and _CameraNormalsTexture
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct V { float4 cs : SV_POSITION; float3 nor : TEXCOORD0; };
            V vert(float4 pos : POSITION, float3 nor : NORMAL) { V o; o.cs = TransformObjectToHClip(pos.xyz); o.nor = TransformObjectToWorldNormal(nor); return o; }
            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.nor);
                n = front ? n : -n;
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
            float4 vert(float4 pos : POSITION) : SV_POSITION { return TransformObjectToHClip(pos.xyz); }
            float frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; } // the depth as colour, as URP's DepthOnlyFragment
            ENDHLSL
        }
    }
}
