// What is printed on a sign (Props/SignPrint.cs): letters and symbols from an atlas of distances to their edges, blended onto the
// board they lie on and lit as it is. Drawn with the opaque things, after them, so fog and cloud take it with its board.
Shader "SnowboardAnywhere/SignPrint"
{
    Properties
    {
        [NoScaleOffset] _Letters ("Letters", 2D) = "black" {}
        // texels from an edge to where the atlas's distances end (SignFont.json)
        _Spread ("Spread", Float) = 8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+10" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #define _ENVIRONMENTREFLECTIONS_OFF // BuiltLit.hlsl
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #include "Assets/Game/World/Shaders/BuiltLit.hlsl"
            #define PRINT_ROUGHNESS 0.5
            #define SNOW_FILL 0.42 // half of what an upright board sees is snow, which returns about 0.85
            TEXTURE2D(_Letters);
            SAMPLER(sampler_Letters);
            CBUFFER_START(UnityPerMaterial)
            float4 _Letters_TexelSize;
            float _Spread;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; half3 color : COLOR; float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1; float fog : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color.rgb;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                float2 texels = fwidth(i.uv * _Letters_TexelSize.zw);
                float inside = (SAMPLE_TEXTURE2D(_Letters, sampler_Letters, i.uv).r - 0.5) * 2 * _Spread;
                // one pixel of edge. Past the whole spread the mips have averaged the letter away and hold its share of the pixel
                half ink = saturate(inside / clamp(max(texels.x, texels.y), 1e-3, 2 * _Spread) + 0.5);
                Built b;
                b.albedo = i.color;
                b.metallic = 0;
                b.roughness = PRINT_ROUGHNESS;
                b.normal = normalize(i.normalWS);
                // the sunlit snow in front of a sign lights it when the sun is behind it, so white paint stays white in its own shade
                Light sun = GetMainLight();
                b.glow = i.color * SNOW_FILL * saturate(sun.direction.y) * sun.color * MountainSun(i.positionWS);
                return half4(MixFog(BuiltLit(b, i.positionWS, GetWorldSpaceNormalizeViewDir(i.positionWS)), i.fog), ink);
            }
            ENDHLSL
        }
    }
}
