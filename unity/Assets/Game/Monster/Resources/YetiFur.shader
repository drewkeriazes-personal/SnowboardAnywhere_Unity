// The yeti's hide, undercoat (_COAT) and locks (_LOCKS): YetiFur.hlsl says how.
Shader "SnowboardAnywhere/YetiFur"
{
    Properties
    {
        [NoScaleOffset] _Locks("Locks: shade, depth, random, coverage", 2D) = "white" {}
        [NoScaleOffset] _Strands("Undercoat: strand height, shade, clump", 2D) = "white" {}
        [NoScaleOffset] _Hide("Hide: height, mottling", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        // cards are seen from both sides, and the open mouth's corners fold over
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ _COAT _LOCKS
        #define _ALPHATEST_ON
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex YetiVertex
            #pragma fragment YetiFragment
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "YetiFur.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "YetiFur.hlsl"
            float3 _LightDirection, _LightPosition;

            YetiVaryings ShadowVertex(YetiAttributes v)
            {
                YetiVaryings o = YetiVertex(v);
            #ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toLight = normalize(_LightPosition - o.positionWS);
            #else
                float3 toLight = _LightDirection;
            #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS.xyz, toLight)));
                return o;
            }

            half4 ShadowFragment(YetiVaryings i) : SV_Target
            {
                float4 map;
                clip(YetiCoverage(i, map) - 0.5);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex YetiVertex
            #pragma fragment DepthFragment
            #include "YetiFur.hlsl"
            half DepthFragment(YetiVaryings i) : SV_Target
            {
                float4 map;
                clip(YetiCoverage(i, map) - 0.5);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex YetiVertex
            #pragma fragment NormalsFragment
            #include "YetiFur.hlsl"
            half4 NormalsFragment(YetiVaryings i) : SV_Target
            {
                float4 map;
                clip(YetiCoverage(i, map) - 0.5);
                return half4(NormalizeNormalPerPixel(i.normalWS.xyz), 0);
            }
            ENDHLSL
        }
    }
}
