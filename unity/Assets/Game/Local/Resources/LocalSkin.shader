// The local's skin and clothes, and his hair (_HAIR): LocalSkin.hlsl says how. The room's own light only: no sun, fog or snow.
Shader "SnowboardAnywhere/LocalSkin"
{
    Properties
    {
        [NoScaleOffset] _Color("Colour", 2D) = "white" {}
        [NoScaleOffset] [Normal] _Normal("Normal", 2D) = "bump" {}
        [NoScaleOffset] _Mask("Occlusion, smoothness, weave, skin", 2D) = "white" {}
        [NoScaleOffset] _Weave("Weave and grain", 2D) = "gray" {}
        [NoScaleOffset] _Locks("Locks: shade, coverage", 2D) = "white" {}
        _Weaves("Weaves across the atlas", Float) = 20
        _Metallic("Metallic", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off // the locks, and a hem you see into

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ _HAIR
        #define _ALPHATEST_ON
        #include "LocalSkin.hlsl"
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex LocalVertex
            #pragma fragment LocalFragment
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            LocalVaryings ShadowVertex(LocalAttributes v)
            {
                LocalVaryings o = LocalVertex(v);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toward = normalize(_LightPosition - o.positionWS);
            #else
                float3 toward = _LightDirection;
            #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, toward)));
                return o;
            }

            half4 ShadowFragment(LocalVaryings i) : SV_Target
            {
                clip(LocalCoverage(i) - 0.5);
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
            #pragma vertex LocalVertex
            #pragma fragment DepthFragment
            half DepthFragment(LocalVaryings i) : SV_Target
            {
                clip(LocalCoverage(i) - 0.5);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
}
