// The time trial ghost's particles, halo and trail: unlit, the vertex colour times _Color, soft toward the edge of the
// UV square (a round puff on a particle quad; across its width on the trail, whose UV v is 0.5). _SrcBlend / _DstBlend
// pick additive (the glows) or alpha blending (shadow, smoke). It fades near the camera (GhostFade.hlsl).
Shader "SnowboardAnywhere/GhostGlow"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _SrcBlend ("Src blend", Float) = 5
        _DstBlend ("Dst blend", Float) = 1
        _FadeNear ("Fade near (m)", Float) = 0.6
        _FadeFar ("Fade far (m)", Float) = 2.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GhostFade.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _SrcBlend;
            float _DstBlend;
            float _FadeNear;
            float _FadeFar;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                half soft = saturate(1 - dot(q, q));
                half alpha = i.color.a * soft * soft * GhostCameraFade(i.positionWS, _FadeNear, _FadeFar);
                return half4(MixFog(i.color.rgb, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
