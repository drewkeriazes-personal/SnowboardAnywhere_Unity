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

            #include "Assets/Game/Sky/Shaders/CloudDensity.hlsl"

            #define SIGMA 0.09
            #define CLEAR 2
            #define BELLY 0.5   // the light from the snow and the sky that a thick cloud's underside gives back
            #define THROUGH 0.05 // and the sun's that comes down through a thin one, its color kept
            #define PALE 0.45    // and what it adds in the sky's color, scattered on the way

            float4 _SA_Frustum[3];  // Unity world: right * tan, up * tan, forward
            float4 _SA_CloudCam;    // the camera (three.js world)
            float4 _SA_CloudSunDir; // three.js world
            float4 _SA_CloudSun, _SA_CloudSky, _SA_CloudGround, _SA_CloudHaze; // linear, three.js units

            float Hg(float c, float g) { float g2 = g * g; return 0.0795775 * (1.0 - g2) / pow(1.0 + g2 - 2.0 * g * c, 1.5); }
            float Phase(float c, float k) { return lerp(Hg(c, 0.8 * k), Hg(c, -0.3 * k), 0.25); }

            float Density(float3 p, bool detail)
            {
                float h, c = CloudForm(p, h);
                return detail && c > 0.0 ? CloudWorn(c, h, CloudDetail(p)) : c;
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
                // long strides through the clear, short ones from just before a cloud: a stride can be 300 m, and jittered by
                // that much an edge combs into streaks
                float stride = (t1 - t0) / steps, fine = clamp(stride / 2.5, min(25.0, stride), stride);
                float t = t0 + stride * Ign(i.positionCS.xy);
                int clear = CLEAR; // short strides since the last cloud; CLEAR and over: long ones
                float3 s3 = _SA_CloudSunDir.xyz;
                float cosS = dot(rd, s3);
                float T = 1.0;
                float3 L = 0;
                float tHit = -1.0;
                float od = 0.0; // optical depth toward the sun, looked up at every other short stride: it changes slowly
                bool look = true;
                static const float lens[6] = { 70.0, 110.0, 170.0, 260.0, 400.0, 620.0 };
                [loop] for (int k = 0; k < steps + 40 && t < t1; k++)
                {
                    float3 p = ro + rd * t;
                    float d = Density(p, false);
                    if (d > 0.0)
                    {
                        if (clear >= CLEAR) { clear = 0; look = true; t = max(t0, t - stride + fine); continue; }
                        clear = 0;
                        d = Density(p, true);
                        if (d > 0.001)
                        {
                            if (tHit < 0.0) tHit = t;
                            [branch] if (look)
                            {
                                float s = 0.0;
                                od = 0.0;
                                [unroll] for (int j = 0; j < 6; j++) { s += lens[j]; od += Density(p + s3 * (s - lens[j] * 0.5), j < 3) * lens[j]; }
                            }
                            look = !look;
                            float h = saturate((p.y - BASE) / (TOP - BASE));
                            // two-octave multiple scattering approximation
                            float3 sun = 0;
                            float a = 1.0, bsc = 1.0, kk = 1.0;
                            [unroll] for (int o = 0; o < 2; o++) { sun += bsc * Phase(cosS, kk) * exp(-od * SIGMA * a); a *= 0.5; bsc *= 0.5; kk *= 0.5; }
                            float powder = 1.0 - exp(-d * 2.0 * 6.0);
                            sun *= _SA_CloudSun.rgb * lerp(1.0, powder, 0.5 + 0.5 * (1.0 - cosS) * 0.5) * 9.0;
                            // what comes out after many bounces: a thick cloud's belly keeps about half, a thin rim all of it, so
                            // the underside is shaped by the cloud over it and not one flat grey
                            float through = 1.0 / (1.0 + 0.11 * od * SIGMA);
                            float3 amb = lerp(_SA_CloudGround.rgb, _SA_CloudSky.rgb, smoothstep(0.0, 0.7, h)) * (lerp(BELLY, 1.0, max(h, through)) + PALE * through) * (1.15 - 0.4 * d);
                            amb += _SA_CloudSun.rgb * (THROUGH * through);
                            float tr = exp(-d * SIGMA * fine);
                            L += T * (sun + amb) * (1.0 - tr); // energy-conserving: (S - S tr) / sig * sig
                            T *= tr;
                            if (T < 0.015) break;
                        }
                    }
                    else clear++;
                    t += clear >= CLEAR ? stride : fine;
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
