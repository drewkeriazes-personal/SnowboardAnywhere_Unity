// FEAT-441 (U-52): the haul ropes and the boarding ring, unlit and see-through. A rope is a line (MeshTopology.Lines),
// never thinner than a pixel, so far away a solid one is 10 to 20 times too heavy (TS BUG-029): with _Cover on, alpha is
// the rope's projected width in pixels, 5 cm times the focal length over the distance, clamped to 0.15..1, then fogged.
// The ring (_Cover off) is a flat colour at the material's alpha, both sides.
Shader "SnowboardAnywhere/LiftUnlit"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Cover ("Fade by projected width", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Cover;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float cover : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS);
                float3 vs = TransformWorldToView(ws);
                o.positionCS = TransformWViewToHClip(vs);
                float px = 0.05 * abs(UNITY_MATRIX_P[1][1]) * 0.5 * _ScreenParams.y / max(-vs.z, 1.0);
                o.cover = _Cover > 0.5 ? clamp(px, 0.15, 1.0) : 1.0;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(_Color.rgb, i.fog), _Color.a * i.cover); }
            ENDHLSL
        }
    }
}
