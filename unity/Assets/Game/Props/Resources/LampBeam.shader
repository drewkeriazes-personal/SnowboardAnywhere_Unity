// The light a lamp throws through a room's dust: a cone that only adds, strongest at the lamp (uv.y 0) and gone at its foot,
// and fading to nothing at its sides, where the eye looks through the least of it.
Shader "SnowboardAnywhere/LampBeam"
{
    Properties { _Color ("Color", Color) = (1, 0.72, 0.42, 1) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half facing = saturate(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.positionWS)));
                half along = saturate(1 - i.uv.y);
                return half4(_Color.rgb * (_Color.a * facing * facing * along * along), 0);
            }
            ENDHLSL
        }
    }
}
