// The time trial ghost's body: the outfit tinted and see-through, lit half-Lambert by the main light over the ambient,
// with a fresnel rim (_RimColor's alpha is how solid the silhouette gets) and a glow. Blended over the scene, so a dark
// rim (Shadow) outlines against the snow as a bright one (Ice, Fire) does. It fades near the camera (GhostFade.hlsl).
// Its clothes flutter as the player's do (RiderWind.hlsl).
Shader "SnowboardAnywhere/GhostBody"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 0.38)
        _EmissionColor ("Glow", Color) = (0, 0, 0, 1)
        _RimColor ("Rim", Color) = (1, 1, 1, 0.6)
        _RimPower ("Rim power", Float) = 2.5
        _FadeNear ("Fade near (m)", Float) = 0.6
        _FadeFar ("Fade far (m)", Float) = 2.5
        [HideInInspector] _RiderWind ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RiderHandL ("Left hand", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RiderHandR ("Right hand", Vector) = (0, 0, 0, 0)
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
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "GhostFade.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _RimColor;
            float _RimPower;
            float _FadeNear;
            float _FadeFar;
            float4 _RiderWind;
            float4 _RiderHandL;
            float4 _RiderHandR;
            CBUFFER_END
            #define RIDER_WIND_PER_MATERIAL
            #include "RiderWind.hlsl"
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                // the clothes in the wind of the ghost's own speed (RiderView sets this material's _RiderWind)
                o.positionWS = TransformObjectToWorld(RiderWindOffset(v.positionOS, v.normalOS, v.color.r, v.color.a));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                half wrap = dot(n, sun.direction) * 0.5h + 0.5h;
                half3 lit = _BaseColor.rgb * (SampleSH(n) + sun.color * wrap);
                half rim = pow(1 - saturate(dot(n, view)), _RimPower) * _RimColor.a;
                half3 color = lerp(lit, _RimColor.rgb, rim) + _EmissionColor.rgb;
                half alpha = saturate(_BaseColor.a + rim) * GhostCameraFade(i.positionWS, _FadeNear, _FadeFar);
                return half4(MixFog(color, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
