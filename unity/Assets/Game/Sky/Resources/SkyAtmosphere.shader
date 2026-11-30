// U-56: the sky and aerial perspective as one full-screen pass (AtmospherePass.cs), ported from TS world/Atmosphere.ts:
// the sky dome's fragment shader for sky pixels and the fog chunk's atmoApply for the rest, both after three.js's
// tone mapping (ACESFilmic at the exposure, then sRGB), which this pass also does. The input is URP's linear HDR colour;
// the output is linear again so URP's final sRGB write gives TS's display value.
// _SA_Atmo is TS's uAtmo (SkyLight.Atmo) with the sun direction in Unity world; its heights are pack z (TS three.js y).
// U-57 hooks: the overcast deck and cirrus (SkyLight.Deck, CirrusOn) go in Sky() after the horizon blend, as in TS.
Shader "Hidden/SnowboardAnywhere/SkyAtmosphere"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Atmosphere"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _SA_Atmo[10];
            float4 _SA_SunDisc;    // rgb the disc's radiance, w the exposure
            float4 _SA_AtmoParams; // x pack z of Unity y 0
            float4 _SA_Frustum[3]; // right * tan, up * tan, forward
            TEXTURE2D(_SA_SkyView); SAMPLER(sampler_SA_SkyView);
            TEXTURE2D_X(_SA_Depth); // the camera depth attachment, bound by AtmospherePass

            // TS scattering.ts toDisplay / three.js ACESFilmicToneMapping + sRGB
            float3 Rrt(float3 v) { return (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.432951) + 0.238081); }
            float3 AtmoDisplay(float3 c)
            {
                c *= _SA_SunDisc.w / 0.6;
                float3 a = Rrt(float3(dot(float3(0.59719, 0.35458, 0.04823), c), dot(float3(0.07600, 0.90834, 0.01566), c), dot(float3(0.02840, 0.13383, 0.83777), c)));
                float3 o = float3(dot(float3(1.60475, -0.53108, -0.07367), a), dot(float3(-0.10208, 1.10813, -0.00605), a), dot(float3(-0.00327, -0.07276, 1.07602), a));
                return LinearToSRGB(saturate(o));
            }

            float AtmoLayer(float d0, float k, float ref, float y0, float y1, float t)
            {
                // optical depth of an exponential layer d0 * exp(-(y - ref) * k) along a straight segment
                float a = clamp(-(y0 - ref) * k, -80.0, 80.0);
                float dy = (y1 - y0) * k;
                if (abs(dy) < 1e-4) return d0 * t * exp(a);
                float b = clamp(-(y1 - ref) * k, -80.0, 80.0);
                return d0 * t * (exp(a) - exp(b)) / dy;
            }

            float3 AtmoHorizon(float3 rd)
            {
                float2 h = rd.xz, s = _SA_Atmo[1].xz;
                float hl = length(h), sl = length(s);
                float c = (hl > 1e-5 && sl > 1e-5) ? dot(h, s) / (hl * sl) : 0.0;
                float a = acos(clamp(c, -1.0, 1.0)) * (4.0 / 3.14159265);
                int i = (int)min(floor(a), 3.0);
                return lerp(_SA_Atmo[2 + i].rgb, _SA_Atmo[3 + i].rgb, a - (float)i);
            }

            float3 AtmoApply(float3 col, float3 ray, float y0)
            {
                float t = length(ray);
                if (t < 1e-3) return col;
                float3 rd = ray / t;
                float y1 = y0 + ray.y;
                float3 odA = _SA_Atmo[7].rgb * (_SA_Atmo[0].w * AtmoLayer(1.0, _SA_Atmo[7].w, 0.0, y0, y1, t));
                float odH = AtmoLayer(_SA_Atmo[0].x, _SA_Atmo[0].y, _SA_Atmo[0].z, y0, y1, t) + AtmoLayer(_SA_Atmo[8].x, _SA_Atmo[8].y, _SA_Atmo[8].z, y0, y1, t);
                float3 T = exp(-(odA + odH));
                float wH = odH / (odH + dot(odA, 0.3333) + 1e-6);
                float3 sky = AtmoHorizon(rd);
                float3 inscat = lerp(sky, lerp(sky, _SA_Atmo[9].rgb, _SA_Atmo[9].w), wH);
                return col * T + inscat * (1.0 - T);
            }

            float3 Sky(float3 rd, float2 pixel)
            {
                float3 s = _SA_Atmo[1].xyz;
                float e = asin(clamp(rd.y, -1.0, 1.0)) / 1.5707963;
                float v = 0.5 + 0.5 * sign(e) * sqrt(abs(e));
                float2 h = rd.xz, sh = s.xz;
                float c = (length(h) > 1e-5 && length(sh) > 1e-5) ? dot(normalize(h), normalize(sh)) : 0.0;
                float3 L = SAMPLE_TEXTURE2D_LOD(_SA_SkyView, sampler_SA_SkyView, float2(acos(clamp(c, -1.0, 1.0)) / 3.14159265, v), 0).rgb;
                float disc = smoothstep(0.99996387, 0.99997408, dot(rd, s)) * step(-0.01, rd.y); // cos 0.0085, cos 0.0072
                float3 d = AtmoDisplay(L + _SA_SunDisc.rgb * disc);
                // at and below the horizon: exactly the colour the terrain fog converges to in this azimuth
                float k = exp(-max(rd.y, 0.0) * 30.0) * (1.0 - disc);
                d = lerp(d, AtmoHorizon(rd), k);
                return d + (frac(sin(dot(pixel, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float raw = SAMPLE_TEXTURE2D_X_LOD(_SA_Depth, sampler_PointClamp, uv, 0).r;
                float3 dir = _SA_Frustum[2].xyz + (2 * uv.x - 1) * _SA_Frustum[0].xyz + (2 * uv.y - 1) * _SA_Frustum[1].xyz;
                float3 d;
                if (raw == UNITY_RAW_FAR_CLIP_VALUE) d = Sky(normalize(dir), i.positionCS.xy);
                else
                {
                    float3 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb;
                    d = AtmoApply(AtmoDisplay(col), dir * LinearEyeDepth(raw, _ZBufferParams), _WorldSpaceCameraPos.y + _SA_AtmoParams.x);
                }
                return float4(SRGBToLinear(saturate(d)), 1);
            }
            ENDHLSL
        }
    }
}
