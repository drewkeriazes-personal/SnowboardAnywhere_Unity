// The time trial ghost's particles, halo, trail and Fire's flames and glow: unlit, the vertex colour times _Color, soft
// toward the edge of the UV square (a round puff on a particle quad; across its width on the trail, whose UV v is 0.5),
// or with _Shape 1 a flame: a flickering teardrop, wide at the base and licking up to a point. _SrcBlend / _DstBlend
// pick additive (the glows) or alpha blending (shadow, smoke, slush). _OnSnow 1 rides the snow's sag (SnowDeform.hlsl),
// as the track ribbon does. It fades near the camera (GhostFade.hlsl).
Shader "SnowboardAnywhere/GhostGlow"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _SrcBlend ("Src blend", Float) = 5
        _DstBlend ("Dst blend", Float) = 1
        _FadeNear ("Fade near (m)", Float) = 0.6
        _FadeFar ("Fade far (m)", Float) = 2.5
        _Shape ("Shape (0 puff, 1 flame)", Float) = 0
        _OnSnow ("Rides the snow's sag", Float) = 0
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
            #include "../../Snow/SnowDeform.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _SrcBlend;
            float _DstBlend;
            float _FadeNear;
            float _FadeFar;
            float _Shape;
            float _OnSnow;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                if (_OnSnow > 0) o.positionWS.y += SnowDeformSagAt(o.positionWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                half3 rgb = i.color.rgb;
                if (_Shape > 0)
                {
                    // a flame: narrower toward the top (uv.y 1), swaying more the higher it reaches, hotter at its core
                    float up = i.uv.y;
                    float sway = sin(up * 7 + _Time.y * 11 + i.positionWS.x * 3) * 0.18 * up;
                    q.x = (q.x - sway) / lerp(0.9, 0.18, up);
                    q.y = q.y * 0.85 + 0.1;
                    rgb += half3(0.35, 0.25, 0.1) * saturate(1 - dot(q, q) * 2);
                }
                half soft = saturate(1 - dot(q, q));
                half alpha = i.color.a * soft * soft * GhostCameraFade(i.positionWS, _FadeNear, _FadeFar);
                return half4(MixFog(rgb, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
