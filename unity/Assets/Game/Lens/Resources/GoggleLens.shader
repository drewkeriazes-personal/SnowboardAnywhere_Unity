// U-58: the goggle lens (LensPass.cs), ported from TS world/Lens.ts FRAG. The camera colour here is display-linear: U-56's
// AtmospherePass (and U-50's snow pass after it) wrote three.js's tone mapped, sRGB display value decoded to linear, so
// URP's final sRGB write shows TS's value. Pass 0 encodes it to sRGB into a half-float target with mips, as TS's lens
// target holds it (TS's mips and blur taps average encoded values); pass 1 is TS's FRAG on that target; pass 2 runs the
// same maths on fixture rows (LensCheck.Pixels: row 0 the pixel, rows 1 and 2 its two blurs, all encoded).
Shader "Hidden/SnowboardAnywhere/GoggleLens"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _SA_Lens0; // rgb the tint (unit luminance, blended by strength), w the gain
        float4 _SA_Lens1; // rgb the lens-weighted luminance weights, w the local contrast exponent
        float4 _SA_Lens2; // x, y the two blur mip levels, z the mid-tone exponent
        float4 _SA_Lens3; // xy, zw the texel sizes at the two levels
        SamplerState sampler_TrilinearClamp;

        // TS dec: the target holds sRGB-encoded display values
        float3 Dec(float3 c) { c = max(c, 0.0); return lerp(c / 12.92, pow((c + 0.055) / 1.055, 2.4), step(0.04045, c)); }

        // TS FRAG main on an encoded pixel and its two encoded blurs; display-linear out
        float3 Lens(float3 s, float3 s1, float3 s2)
        {
            float3 c = Dec(s);
            float L = dot(c, _SA_Lens1.rgb) + 1e-3, b1 = dot(Dec(s1), _SA_Lens1.rgb) + 1e-3, b2 = dot(Dec(s2), _SA_Lens1.rgb) + 1e-3;
            // log ratios, each boosted only where it is small (the snow's own shading), so hard edges do not halo
            float r1 = log(L / b1), r2 = log(b1 / b2);
            float g = exp(_SA_Lens1.w * r1 * exp(-r1 * r1 * 60.0) + _SA_Lens2.z * r2 * exp(-r2 * r2 * 25.0));
            c *= _SA_Lens0.rgb * g * _SA_Lens0.w;
            // a plain gain; only the brightest channel rolls off softly above 0.85 (hue kept)
            float m = max(max(c.r, c.g), c.b);
            if (m > 0.85) c *= (0.85 + 0.15 * (1.0 - exp((0.85 - m) / 0.15))) / m;
            return saturate(c);
        }

        // TS blurL before the luminance: four bilinear taps around the pixel at a mip level
        float3 Blur(float2 uv, float lod, float2 t)
        {
            return 0.25 * (SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv + float2(-0.5, -0.5) * t, lod).rgb
                + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv + float2(0.5, -0.5) * t, lod).rgb
                + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv + float2(-0.5, 0.5) * t, lod).rgb
                + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv + float2(0.5, 0.5) * t, lod).rgb);
        }
        ENDHLSL

        Pass
        {
            Name "Encode"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                return float4(LinearToSRGB(max(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, i.texcoord, 0).rgb, 0.0)), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lens"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float3 s = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv, 0).rgb;
                return float4(Lens(s, Blur(uv, _SA_Lens2.x, _SA_Lens3.xy), Blur(uv, _SA_Lens2.y, _SA_Lens3.zw)), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Check"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                uint x = (uint)i.positionCS.x;
                return float4(Lens(LOAD_TEXTURE2D_X(_BlitTexture, uint2(x, 0)).rgb, LOAD_TEXTURE2D_X(_BlitTexture, uint2(x, 1)).rgb,
                    LOAD_TEXTURE2D_X(_BlitTexture, uint2(x, 2)).rgb), 1);
            }
            ENDHLSL
        }
    }
}
