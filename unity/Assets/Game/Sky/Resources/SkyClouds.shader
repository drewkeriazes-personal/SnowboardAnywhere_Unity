// U-57: the volumetric cumulus ray march (TS world/Clouds.ts marchFrag), drawn at half resolution by AtmospherePass into
// a premultiplied linear RGBA target that the atmosphere pass composites over the sky. Positions and directions are in
// TS's three.js world (x east, y up as pack z, z south) so the clouds sit where TS has them; heights are metres above
// sea level. The noise textures are CloudNoise's (TS makeNoise), byte for byte.
Shader "Hidden/SnowboardAnywhere/SkyClouds"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Clouds"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #define BASE 4700.0
            #define TOP 6300.0
            #define SIGMA 0.09

            TEXTURE3D(_SA_CloudBase); SAMPLER(sampler_SA_CloudBase);
            TEXTURE3D(_SA_CloudDetail); SAMPLER(sampler_SA_CloudDetail);
            float4 _SA_Frustum[3];  // Unity world: right * tan, up * tan, forward
            float4 _SA_CloudCam;    // the camera (three.js world)
            float4 _SA_CloudParams; // x wind time (s), y coverage, z march steps
            float4 _SA_CloudSunDir; // three.js world
            float4 _SA_CloudSun, _SA_CloudSky, _SA_CloudGround, _SA_CloudHaze; // linear, three.js units

            float RemapTs(float v, float a, float b, float c, float d) { return c + (v - a) / (b - a) * (d - c); }
            float Hg(float c, float g) { float g2 = g * g; return 0.0795775 * (1.0 - g2) / pow(1.0 + g2 - 2.0 * g * c, 1.5); }
            float Phase(float c, float k) { return lerp(Hg(c, 0.8 * k), Hg(c, -0.3 * k), 0.25); }

            float Density(float3 p, bool detail)
            {
                float h = (p.y - BASE) / (TOP - BASE);
                if (h <= 0.0 || h >= 1.0) return 0.0;
                float t = _SA_CloudParams.x, cover = _SA_CloudParams.y;
                float3 w = float3(t * 7.0, 0.0, t * 2.5);
                // weather: where clouds are (very low frequency), and how tall they get there
                float2 q = (p.xz + w.xz * 0.5) * 0.00007;
                float wx = SAMPLE_TEXTURE3D_LOD(_SA_CloudBase, sampler_SA_CloudBase, float3(q.x, 0.37, q.y), 0).g;
                float cov = saturate(RemapTs(wx, 1.0 - cover - 0.08, 1.0 - cover + 0.22, 0.0, 1.0));
                if (cov <= 0.0) return 0.0;
                float topH = 0.45 + 0.55 * cov; // bigger towers where coverage is high
                float grad = smoothstep(0.0, 0.07, h) * (1.0 - smoothstep(topH * 0.55, topH, h));
                float2 b = SAMPLE_TEXTURE3D_LOD(_SA_CloudBase, sampler_SA_CloudBase, (p + w) * 0.00032, 0).rg;
                float shape = RemapTs(b.r, b.g - 1.0, 1.0, 0.0, 1.0) * grad;
                float c = saturate(RemapTs(shape, 1.0 - cov, 1.0, 0.0, 1.0)) * cov;
                if (detail && c > 0.0)
                {
                    float dn = SAMPLE_TEXTURE3D_LOD(_SA_CloudDetail, sampler_SA_CloudDetail, (p + w * 1.6) * 0.0022, 0).r;
                    float m = lerp(dn, 1.0 - dn, saturate(h * 4.0)); // wispy base, billowy top
                    c = saturate(RemapTs(c, m * 0.45, 1.0, 0.0, 1.0));
                }
                return c;
            }

            float Ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float3 dir = _SA_Frustum[2].xyz + (2 * uv.x - 1) * _SA_Frustum[0].xyz + (2 * uv.y - 1) * _SA_Frustum[1].xyz;
                float3 rd = normalize(float3(dir.x, dir.y, -dir.z)); // Unity z north to three.js z south
                float3 ro = _SA_CloudCam.xyz;
                if (rd.y < 0.003 || ro.y > TOP || _SA_CloudParams.y <= 0.0) return 0;
                float t0 = max(0.0, (BASE - ro.y) / rd.y);
                float t1 = (TOP - ro.y) / rd.y;
                if (t0 > 120000.0) return 0;
                t1 = min(t1, t0 + 14000.0); // grazing rays: cap the path through the slab
                int steps = (int)_SA_CloudParams.z;
                float dt = (t1 - t0) / steps;
                float t = t0 + dt * Ign(i.positionCS.xy);
                float3 s3 = _SA_CloudSunDir.xyz;
                float cosS = dot(rd, s3);
                float T = 1.0;
                float3 L = 0;
                float tHit = -1.0;
                static const float lens[6] = { 70.0, 110.0, 170.0, 260.0, 400.0, 620.0 };
                [loop] for (int k = 0; k < steps; k++)
                {
                    float3 p = ro + rd * t;
                    float d = Density(p, false);
                    if (d > 0.0)
                    {
                        d = Density(p, true);
                        if (d > 0.001)
                        {
                            if (tHit < 0.0) tHit = t;
                            // optical depth toward the sun
                            float od = 0.0, s = 0.0;
                            [unroll] for (int j = 0; j < 6; j++) { s += lens[j]; od += Density(p + s3 * (s - lens[j] * 0.5), j < 3) * lens[j]; }
                            float h = saturate((p.y - BASE) / (TOP - BASE));
                            // two-octave multiple scattering approximation
                            float3 sun = 0;
                            float a = 1.0, bsc = 1.0, kk = 1.0;
                            [unroll] for (int o = 0; o < 2; o++) { sun += bsc * Phase(cosS, kk) * exp(-od * SIGMA * a); a *= 0.5; bsc *= 0.5; kk *= 0.5; }
                            float powder = 1.0 - exp(-d * 2.0 * 6.0);
                            sun *= _SA_CloudSun.rgb * lerp(1.0, powder, 0.5 + 0.5 * (1.0 - cosS) * 0.5) * 9.0;
                            float3 amb = lerp(_SA_CloudGround.rgb, _SA_CloudSky.rgb, smoothstep(0.0, 0.7, h)) * (0.5 + 0.5 * h);
                            float tr = exp(-d * SIGMA * dt);
                            L += T * (sun + amb) * (1.0 - tr); // energy-conserving: (S - S tr) / sig * sig
                            T *= tr;
                            if (T < 0.015) break;
                        }
                    }
                    t += dt;
                }
                float alpha = 1.0 - T;
                // aerial perspective: distant clouds take on the horizon haze
                if (tHit > 0.0) L = lerp(L, _SA_CloudHaze.rgb * alpha, 1.0 - exp(-tHit / 38000.0));
                float edge = smoothstep(0.003, 0.06, rd.y);
                return float4(L * edge, alpha * edge);
            }
            ENDHLSL
        }
    }
}
