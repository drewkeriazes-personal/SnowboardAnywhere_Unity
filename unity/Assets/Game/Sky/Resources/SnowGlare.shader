// The glare of sunlit snow (SnowGlarePass.cs): what the atmosphere pass drew brighter than flat sunlit snow, spread wide
// and screened back on faintly. It works on the tone mapped picture, linear 0..1, so the haze, the sky and the sun's disc
// are in it and no value can run away.
Shader "Hidden/SnowboardAnywhere/SnowGlare"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
        #pragma vertex Vert
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        // the source's texel size (URP's _BlitTexture_TexelSize is not set for render graph textures)
        float4 _SA_GlareTexel;

        float3 Tap(float2 uv, float2 off)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + off * _SA_GlareTexel.xy, 0).rgb;
        }
        // four bilinear taps `r` texels out along the diagonals
        float3 Box(float2 uv, float r)
        {
            return 0.25 * (Tap(uv, float2(-r, -r)) + Tap(uv, float2(r, -r)) + Tap(uv, float2(-r, r)) + Tap(uv, float2(r, r)));
        }
        ENDHLSL

        Pass // 0: a quarter the size, only what is brighter than flat snow at noon (about 0.8 here)
        {
            Name "Bright"
            HLSLPROGRAM
            #pragma fragment Frag
            #define FLAT_SNOW 0.8
            float4 Frag(Varyings i) : SV_Target
            {
                float3 c = saturate(Box(i.texcoord, 1.0));
                float over = saturate((dot(c, float3(0.2126, 0.7152, 0.0722)) - FLAT_SNOW) / (1.0 - FLAT_SNOW));
                return float4(c * over, 1.0);
            }
            ENDHLSL
        }
        Pass // 1: the next size down
        {
            Name "Down"
            HLSLPROGRAM
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target { return float4(Box(i.texcoord, 1.0), 1.0); }
            ENDHLSL
        }
        Pass // 2: the next size up, added to what is there
        {
            Name "Up"
            Blend One One
            HLSLPROGRAM
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target { return float4(Box(i.texcoord, 0.75), 1.0); }
            ENDHLSL
        }
        Pass // 3: screened over the picture, so nothing goes past white and white snow keeps its detail
        {
            Name "Screen"
            Blend One OneMinusSrcColor
            HLSLPROGRAM
            #pragma fragment Frag
            #define GLARE 0.045 // of each of the three sizes
            float4 Frag(Varyings i) : SV_Target { return float4(GLARE * Box(i.texcoord, 0.75), 0.0); }
            ENDHLSL
        }
    }
}
