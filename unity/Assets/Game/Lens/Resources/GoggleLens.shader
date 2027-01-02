// U-58: the goggle lens (LensPass.cs), ported from TS world/Lens.ts FRAG. The camera colour here is display-linear: U-56's
// AtmospherePass (and U-50's snow pass after it) wrote three.js's tone mapped, sRGB display value decoded to linear, so
// URP's final sRGB write shows TS's value. Pass 0 encodes it to sRGB into a half-float target with mips, as TS's lens
// target holds it (TS's mips and blur taps average encoded values); pass 1 is TS's FRAG on that target; pass 2 runs the
// same maths on fixture rows (LensCheck.Pixels: row 0 the pixel, rows 1 and 2 its two blurs, all encoded).
// Past TS: pass 1 adds the sun's glare (LensGlare.cs) over the lens's own picture and curves it (LensCurve.cs); pass 3 is the
// curve alone, for a view with no tint. Both sample the curved picture with Catmull-Rom, as its middle is enlarged.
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
        float4 _SA_LensBend; // LensCurve.Uniform: xy to the curve's own lengths, z 1 / k, w the gain; 0 for a flat picture

        float4 _SA_LensSize; // xy the picture's pixels

        // where the camera drew what the curved lens shows at uv (LensCurve.ToSource)
        float2 Source(float2 uv)
        {
            if (_SA_LensBend.z <= 0.0) return uv;
            float2 p = 2.0 * uv - 1.0;
            float r = max(length(p * _SA_LensBend.xy), 1e-4);
            return 0.5 + 0.5 * p * _SA_LensBend.w * tan(atan(r) * _SA_LensBend.z) / r;
        }

        // The picture at uv, which the curve shows up to 1.26 times its size: Catmull-Rom over the 4 x 4 texels round it, in
        // nine bilinear taps, and held within the four nearest so that a hard edge on snow gets no dark or bright line. On a
        // texel's middle it is the texel, so a flat picture is the camera's own
        float3 Sharp(float2 uv)
        {
            float2 size = _SA_LensSize.xy, at = uv * size, mid = floor(at - 0.5) + 0.5, f = at - mid;
            float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (1.5 * f - 2.5);
            float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (0.5 * f - 0.5), w12 = w1 + w2;
            float2 uvs[3] = { (mid - 1.0) / size, (mid + w2 / w12) / size, (mid + 2.0) / size }, weigh[3] = { w0, w12, w3 };
            float3 sum = 0.0;
            [unroll] for (int j = 0; j < 3; j++)
            {
                [unroll] for (int i = 0; i < 3; i++)
                {
                    float2 tap = float2(uvs[i].x, uvs[j].y);
                    sum += weigh[i].x * weigh[j].y * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, tap, 0).rgb;
                }
            }
            float3 low = 1e9, high = -1e9;
            [unroll] for (int k = 0; k < 4; k++)
            {
                float2 beside = (mid + float2(k & 1, k >> 1)) / size;
                float3 c = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, beside, 0).rgb;
                low = min(low, c); high = max(high, c);
            }
            return clamp(sum, low, high);
        }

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
            #pragma vertex GlareVert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_local _ _SA_DEPTH_MS

            // lengths are half-heights of the picture from its middle
            float4 _SA_GlareSun;    // xy the sun, z the glare's strength, w how far round the sun to look for what hides it
            float4 _SA_GlareColour; // rgb the ghosts' colour, w the picture's aspect
            float4 _SA_GlareHalo;   // x its peak, y its size squared, z the share of the glare a black pixel takes, w the halo's on the ground
            float4 _SA_Ghosts[3];   // xy the middle, z 1 / radius squared, w the peak

            // the camera depth attachment, its samples where it is bound multisampled (as SkyAtmosphere.shader)
            #if defined(_SA_DEPTH_MS)
            Texture2DMS<float> _SA_DepthMS;
            #else
            Texture2D<float> _SA_Depth;
            #endif

            #define LOOKS 16
            // the glare's strength past what stands in front of the sun: the share of a disc round it with nothing drawn on it
            float Glare()
            {
                if (_SA_GlareSun.z <= 0.0) return 0.0;
                uint w, h;
            #if defined(_SA_DEPTH_MS)
                uint n;
                _SA_DepthMS.GetDimensions(w, h, n);
            #else
                _SA_Depth.GetDimensions(w, h);
            #endif
                float open = 0.0;
                [loop] for (uint k = 0; k < LOOKS; k++)
                {
                    float r = _SA_GlareSun.w * sqrt((k + 0.5) / LOOKS), a = k * 2.399963; // the golden angle: an even disc
                    float2 at = _SA_GlareSun.xy + r * float2(cos(a), sin(a));
                    float2 uv = 0.5 + 0.5 * at / float2(_SA_GlareColour.w, 1.0);
                    int2 px = clamp(int2(uv * float2(w, h)), 0, int2(w, h) - 1);
            #if defined(_SA_DEPTH_MS)
                    float raw = _SA_DepthMS.Load(px, k % n);
            #else
                    float raw = _SA_Depth.Load(int3(px, 0));
            #endif
                    open += raw == UNITY_RAW_FAR_CLIP_VALUE ? 1.0 : 0.0;
                }
                return _SA_GlareSun.z * open / LOOKS;
            }

            // the share of a pixel with nothing drawn on it: open sky
            float Sky(float2 uv)
            {
                float open = 0.0;
                uint w, h;
            #if defined(_SA_DEPTH_MS)
                uint n;
                _SA_DepthMS.GetDimensions(w, h, n);
                [loop] for (uint k = 0; k < n; k++) open += _SA_DepthMS.Load(int2(uv * float2(w, h)), k) == UNITY_RAW_FAR_CLIP_VALUE ? 1.0 : 0.0;
                return open / n;
            #else
                _SA_Depth.GetDimensions(w, h);
                return _SA_Depth.Load(int3(uv * float2(w, h), 0)) == UNITY_RAW_FAR_CLIP_VALUE ? 1.0 : 0.0;
            #endif
            }

            struct GlareVaryings
            {
                Varyings blit;
                nointerpolation float glare : TEXCOORD1;
            };

            GlareVaryings GlareVert(Attributes i)
            {
                GlareVaryings o;
                o.blit = Vert(i);
                o.glare = Glare(); // here, so it is looked up three times a frame and not once a pixel
                return o;
            }

            float3 AddGlare(float3 c, float2 uv, float strength)
            {
                float2 p = (2.0 * uv - 1.0) * float2(_SA_GlareColour.w, 1.0), d = p - _SA_GlareSun.xy;
                float3 halo = _SA_GlareHalo.x * _SA_GlareHalo.y / (_SA_GlareHalo.y + dot(d, d)) * _SA_Lens0.rgb, g = 0.0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float2 e = p - _SA_Ghosts[k].xy;
                    float f = saturate(1.0 - dot(e, e) * _SA_Ghosts[k].z);
                    g += _SA_Ghosts[k].w * f * f * _SA_GlareColour.rgb;
                }
                float L = dot(c, float3(0.2126, 0.7152, 0.0722));
                float sky = Sky(uv), ground = lerp(_SA_GlareHalo.z, 1.0, L);
                g = g * lerp(ground, 1.0, sky) + halo * lerp(_SA_GlareHalo.w * ground, 1.0, sky);
                return saturate(c + strength * g * (1.0 - c));
            }

            float4 Frag(GlareVaryings v) : SV_Target
            {
                Varyings i = v.blit;
                float2 uv = Source(i.texcoord);
                float3 s = _SA_LensBend.z > 0.0 ? Sharp(uv) : SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_TrilinearClamp, uv, 0).rgb;
                float3 c = Lens(s, Blur(uv, _SA_Lens2.x, _SA_Lens3.xy), Blur(uv, _SA_Lens2.y, _SA_Lens3.zw));
                return float4(v.glare > 0.0 ? AddGlare(c, uv, v.glare) : c, 1);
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

        Pass
        {
            Name "Curve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                return float4(Sharp(Source(i.texcoord)), 1);
            }
            ENDHLSL
        }
    }
}
