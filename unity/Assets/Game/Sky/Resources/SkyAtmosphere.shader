// U-56: the sky and aerial perspective as one full-screen pass (AtmospherePass.cs), ported from TS world/Atmosphere.ts:
// the sky dome's fragment shader for sky pixels and the fog chunk's atmoApply for the rest, both after three.js's
// tone mapping (ACESFilmic at the exposure, then sRGB), which this pass also does. The input is URP's linear HDR colour;
// the output is linear again so URP's final sRGB write gives TS's display value.
// _SA_Atmo is TS's uAtmo (SkyLight.Atmo) with the sun direction in Unity world; its heights are pack z (TS three.js y).
// U-57: the weather on the sky as TS's sky dome draws it (the overcast deck, cirrus and contrails, the storm dome's flat
// grey), and the cumulus from SkyClouds.shader composited over sky pixels as TS's cloud dome does.
// Past TS: the night (SkyLight.Night.cs). The sky blends to a dark gradient, with a full moon's disc and the stars.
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
            #pragma multi_compile_local_fragment _ _SA_DEPTH_MS
            #pragma target 4.5 // a sample index that is not a literal
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _SA_Atmo[10];
            float4 _SA_SunDisc;    // rgb the disc's radiance, w the exposure
            float4 _SA_AtmoParams; // x pack z of Unity y 0
            float4 _SA_Frustum[3]; // right * tan, up * tan, forward
            TEXTURE2D(_SA_SkyView); SAMPLER(sampler_SA_SkyView);
            TEXTURE2D_X(_SA_Depth); // the camera depth attachment, bound by AtmospherePass
            // under MSAA where the depth attachment is bound multisampled (D3D): its samples, and the camera's clear colour
            // (linear; w 1 when the camera clears to it, else 0), which is what every sky sample of the colour still holds
            #if defined(_SA_DEPTH_MS)
            Texture2DMS<float> _SA_DepthMS;
            #endif
            float4 _SA_Clear;
            float4 _SA_Deck;    // overcast: the deck's horizon grey (display), w 1 when on
            float4 _SA_Weather; // x cirrus on, y storm on, z cumulus on
            TEXTURE2D(_SA_Clouds); // SkyClouds.shader's half-resolution march, premultiplied linear
            float4 _SA_Night;        // x how far into the night (0..1), y the stars' strength
            float4 _SA_NightZenith;  // the night sky's radiance overhead and at the horizon (before exposure)
            float4 _SA_NightHorizon;
            float4 _SA_Moon;         // xyz toward the moon (Unity world), w the night

            float4 _SA_Glow;         // rgb the haze's colour toward the sun (display), w the most of it
            float4 _SA_GlowShape;    // x how soon it comes with depth, y the lobe's g, z m: the haze is thin nearer than this

            // TS Atmosphere.ts cHash / cNoise / cFbm
            float CHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float CNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(CHash(i), CHash(i + float2(1.0, 0.0)), f.x), lerp(CHash(i + float2(0.0, 1.0)), CHash(i + float2(1.0, 1.0)), f.x), f.y);
            }
            float CFbm(float2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 5; i++) { s += a * CNoise(p); p = p * 2.03 + 17.1; a *= 0.5; } return s; }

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

            #define SKY_FAR 200000.0 // m: out of the haze, or as deep in it as a ridge can be

            float HazeDepth(float y0, float y1, float t)
            {
                return AtmoLayer(_SA_Atmo[0].x, _SA_Atmo[0].y, _SA_Atmo[0].z, y0, y1, t) * (t / max(t + _SA_GlowShape.z, 1e-3)) + AtmoLayer(_SA_Atmo[8].x, _SA_Atmo[8].y, _SA_Atmo[8].z, y0, y1, t);
            }

            // the sun scattered on through the haze (Henyey-Greenstein, 1 at the sun and 0 from square to it): warm, and
            // never darker than what is there
            float3 HazeGlow(float3 d, float3 rd, float depth)
            {
                float c = dot(rd, _SA_Atmo[1].xyz), g = _SA_GlowShape.y;
                if (_SA_Glow.w <= 0.0 || c <= 0.0) return d;
                float a = (1.0 - g) * (1.0 - g), b = 1.0 + g * g;
                float square = pow(abs(a / b), 1.5), lobe = (pow(abs(a / (b - 2.0 * g * c)), 1.5) - square) / (1.0 - square);
                return lerp(d, max(d, _SA_Glow.rgb), _SA_Glow.w * (1.0 - exp(-_SA_GlowShape.x * lobe * depth)));
            }

            float3 AtmoApply(float3 col, float3 ray, float y0)
            {
                float t = length(ray);
                if (t < 1e-3) return col;
                float3 rd = ray / t;
                float y1 = y0 + ray.y;
                float3 odA = _SA_Atmo[7].rgb * (_SA_Atmo[0].w * AtmoLayer(1.0, _SA_Atmo[7].w, 0.0, y0, y1, t));
                float odH = HazeDepth(y0, y1, t);
                float3 T = exp(-(odA + odH));
                float wH = odH / (odH + dot(odA, 0.3333) + 1e-6);
                float3 sky = AtmoHorizon(rd);
                float3 inscat = lerp(sky, lerp(sky, _SA_Atmo[9].rgb, _SA_Atmo[9].w), wH);
                return HazeGlow(col * T + inscat * (1.0 - T), rd, odH);
            }

            // stars: one in about 30 cells of a 0.4 deg grid on the dome, most faint, a soft dot a pixel or two across;
            // thinned by the air toward the horizon
            float Stars(float3 rd)
            {
                float3 q = rd * 150.0, c = floor(q);
                float h = frac(sin(dot(c, float3(127.1, 311.7, 74.7))) * 43758.5453);
                if (h < 0.967) return 0.0;
                float3 o = frac(c * float3(0.1031, 0.1030, 0.0973) + h * 19.19) * 0.6 + 0.2; // the star inside its cell
                float d = length(q - c - o);
                float mag = pow(frac(h * 911.7), 6.0);
                return smoothstep(0.16, 0.02, d) * (0.15 + 0.85 * mag) * smoothstep(0.02, 0.25, rd.y);
            }

            float3 Sky(float3 rd, float2 pixel)
            {
                if (_SA_Weather.y > 0.5) return _SA_Atmo[9].rgb; // the storm dome: the fog's grey, past the short far plane
                float3 s = _SA_Atmo[1].xyz;
                float e = asin(clamp(rd.y, -1.0, 1.0)) / 1.5707963;
                float v = 0.5 + 0.5 * sign(e) * sqrt(abs(e));
                float2 h = rd.xz, sh = s.xz;
                float c = (length(h) > 1e-5 && length(sh) > 1e-5) ? dot(normalize(h), normalize(sh)) : 0.0;
                float3 L = SAMPLE_TEXTURE2D_LOD(_SA_SkyView, sampler_SA_SkyView, float2(acos(clamp(c, -1.0, 1.0)) / 3.14159265, v), 0).rgb;
                float disc = smoothstep(0.99996387, 0.99997408, dot(rd, s)) * step(-0.01, rd.y); // cos 0.0085, cos 0.0072
                float night = _SA_Night.x;
                if (night > 0.0)
                {
                    float up = saturate(rd.y);
                    L = lerp(L, lerp(_SA_NightHorizon.rgb, _SA_NightZenith.rgb, sqrt(up)), night);
                    // the full moon: the sun's size, a cool white, with a faint glow round it
                    float m = dot(rd, _SA_Moon.xyz);
                    L += night * step(-0.01, rd.y) * (smoothstep(0.99996387, 0.99997408, m) * float3(3.0, 3.2, 3.6)
                        + pow(saturate(m), 400.0) * float3(0.03, 0.04, 0.06));
                    L += _SA_Night.y * Stars(rd) * float3(0.9, 0.95, 1.0);
                }
                float3 d = AtmoDisplay(L + _SA_SunDisc.rgb * disc);
                // at and below the horizon: exactly the colour the terrain fog converges to in this azimuth
                float k = exp(-max(rd.y, 0.0) * 30.0) * (1.0 - disc);
                d = lerp(d, AtmoHorizon(rd), k);
                if (_SA_Deck.w > 0.5)
                {
                    // overcast: a uniform grey deck, a little darker overhead, no sun disc, only a faint brighter
                    // patch where the sun is behind the cloud (kept off the horizon so distant ridges still meet it)
                    float up = max(rd.y, 0.0);
                    d = _SA_Deck.rgb * lerp(1.0, 0.95, smoothstep(0.0, 0.8, up));
                    d += _SA_Deck.rgb * 0.07 * pow(max(dot(rd, s), 0.0), 4.0) * smoothstep(0.0, 0.25, up);
                }
                else if (_SA_Weather.x > 0.5 && rd.y > 0.0)
                {
                    // FEAT-084 thin high cloud: the sky goes a touch milky, with streaky cirrus on a layer far above
                    // (mapped onto a plane, so streaks converge toward the horizon) and two faint straight contrails
                    float up = rd.y;
                    float2 p = float2(rd.x, -rd.z) / max(up, 0.06); // TS's three.js xz (z south)
                    d = lerp(d, float3(0.86, 0.9, 0.95), 0.1 * (1.0 - smoothstep(0.0, 0.9, up)));
                    float2 w = float2(0.82, 0.57); // streaks run along the high wind
                    float2 q = float2(dot(p, w), dot(p, float2(-w.y, w.x)));
                    // wisps: stretched about 3:1 along the wind and bent by a slow warp, in a few patches
                    float warp = CFbm(q * float2(0.5, 0.8) + 3.0);
                    float streak = CFbm(q * float2(0.9, 2.8) + float2(warp * 3.0, warp * 1.5));
                    float patchy = smoothstep(0.45, 0.68, CFbm(q * 0.3 + 11.0));
                    float cir = smoothstep(0.52, 0.8, streak) * patchy;
                    // contrails: thin straight lines on the layer, softened and broken along their length
                    float2 n1 = normalize(float2(-0.3, 1.0)), n2 = normalize(float2(1.0, 0.45));
                    float d1 = abs(dot(p - float2(0.4, -0.6), n1)), d2 = abs(dot(p - float2(-1.2, 0.9), n2));
                    float con = exp(-d1 * d1 / 0.0016) * smoothstep(0.35, 0.6, CNoise(float2(dot(p, float2(n1.y, -n1.x)) * 1.5, 1.0)));
                    con += 0.7 * exp(-d2 * d2 / 0.003) * smoothstep(0.3, 0.6, CNoise(float2(dot(p, float2(n2.y, -n2.x)) * 1.2, 7.0)));
                    float a = clamp(cir * 0.45 + con * 0.45, 0.0, 0.6) * smoothstep(0.02, 0.15, up);
                    float sunGlow = pow(max(dot(rd, s), 0.0), 8.0);
                    d = lerp(d, float3(0.97, 0.98, 1.0) + float3(0.25, 0.2, 0.1) * sunGlow, a);
                }
                // the haze in front of the sky glows as it does in front of a far ridge
                float eyeZ = _WorldSpaceCameraPos.y + _SA_AtmoParams.x;
                d = HazeGlow(d, rd, HazeDepth(eyeZ, eyeZ + max(rd.y, 0.0) * SKY_FAR, SKY_FAR));
                return d + (frac(sin(dot(pixel, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
            }

            // the sky with TS's cloud dome over it: behind every surface, tone mapped, blended in display space
            float3 SkyWithClouds(float3 dir, float2 uv, float2 pixel)
            {
                float3 d = Sky(normalize(dir), pixel);
                if (_SA_Weather.z > 0.5)
                {
                    // four reads over 3 x 3 of its half-size pixels: the march's jitter evens out over that many
                    float2 size; _SA_Clouds.GetDimensions(size.x, size.y);
                    float2 px = 0.5 / size, qx = float2(px.x, -px.y);
                    float4 c = 0.25 * (SAMPLE_TEXTURE2D_LOD(_SA_Clouds, sampler_LinearClamp, uv + px, 0) + SAMPLE_TEXTURE2D_LOD(_SA_Clouds, sampler_LinearClamp, uv - px, 0)
                        + SAMPLE_TEXTURE2D_LOD(_SA_Clouds, sampler_LinearClamp, uv + qx, 0) + SAMPLE_TEXTURE2D_LOD(_SA_Clouds, sampler_LinearClamp, uv - qx, 0));
                    if (c.a >= 0.004) d = lerp(d, AtmoDisplay(c.rgb / c.a), c.a);
                }
                return d;
            }

            // the aerial perspective over a surface `eye` m deep along the view
            float3 Hazed(float3 display, float3 dir, float eye)
            {
                return AtmoApply(display, dir * eye, _WorldSpaceCameraPos.y + _SA_AtmoParams.x);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float3 dir = _SA_Frustum[2].xyz + (2 * uv.x - 1) * _SA_Frustum[0].xyz + (2 * uv.y - 1) * _SA_Frustum[1].xyz;
                float3 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb;
                float3 d;
            #if defined(_SA_DEPTH_MS)
                // TS tone maps and hazes each sample before the MSAA resolve; here the colour is already resolved. The sky
                // samples hold the clear colour, so the surfaces' share is recovered from it, hazed at their mean depth
                // and blended with the sky by the sky's share of the samples, which is what TS's resolve averages
                uint w, h, n;
                _SA_DepthMS.GetDimensions(w, h, n);
                int2 px = int2(i.positionCS.xy);
                uint sky = 0;
                float eye = 0;
                [loop] for (uint k = 0; k < n; k++)
                {
                    float raw = _SA_DepthMS.Load(px, k);
                    if (raw == UNITY_RAW_FAR_CLIP_VALUE) sky++;
                    else eye += LinearEyeDepth(raw, _ZBufferParams);
                }
                float f = sky / (float)n;
                d = sky > 0 ? SkyWithClouds(dir, uv, i.positionCS.xy) * f : 0;
                if (sky < n)
                {
                    float3 surf = max((col - f * _SA_Clear.w * _SA_Clear.rgb) / (1.0 - f * _SA_Clear.w), 0.0);
                    d += Hazed(AtmoDisplay(surf), dir, eye / (n - sky)) * (1.0 - f);
                }
            #else
                float raw = SAMPLE_TEXTURE2D_X_LOD(_SA_Depth, sampler_PointClamp, uv, 0).r;
                d = raw == UNITY_RAW_FAR_CLIP_VALUE ? SkyWithClouds(dir, uv, i.positionCS.xy)
                    : Hazed(AtmoDisplay(col), dir, LinearEyeDepth(raw, _ZBufferParams));
            #endif
                return float4(SRGBToLinear(saturate(d)), 1);
            }
            ENDHLSL
        }
    }
}
