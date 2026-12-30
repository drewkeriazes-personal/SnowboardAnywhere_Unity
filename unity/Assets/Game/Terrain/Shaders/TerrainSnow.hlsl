// The terrain's snow as both the terrain and anything snowed on that sits in it (the rocks' caps) shade it: the ungroomed
// snow's tone, the cover levels' forest share, and the baked sky visibility with the shade under the canopy. One home, so
// a cap at ground level, a track or a boot print lights like the snow it meets. Positions are in the TS frame; needs
// TerrainNoise.hlsl first, and URP's Lighting.hlsl for SnowLight.
#ifndef SBA_TERRAIN_SNOW
#define SBA_TERRAIN_SNOW
#include "TerrainTerms.hlsl"
#include "LampLight.hlsl"
#include "SkyShade.hlsl"

#define SNOW float3(0.93, 0.95, 1.0)
#define SNOW_SHADE float3(0.72, 0.80, 0.96)
#define SHADE_TINT float3(0.80, 0.93, 1.22)
#define SSS float3(0.30, 0.48, 0.80)
#define WRAP 0.45
#define AO_POW 2.6
#define AO_DIRECT 0.6
#define STAND_NEAR 1200.0
#define STAND_FAR 2800.0

TEXTURE2D(_TerrainCov0); TEXTURE2D(_TerrainCov1); TEXTURE2D(_TerrainCov2); SAMPLER(sampler_TerrainCov0);
float4 _TerrainCovRect[3];
TEXTURE2D(_TerrainAo); SAMPLER(sampler_TerrainAo);
float4 _TerrainAoRect;
float _TerrainFlat, _TerrainStemReach;
// where the generated stems start handing over to the grown crowns (TreeBands.StemFade), m; they are gone by _TerrainStemReach
float _TerrainStemFrom;

// 0..1: how far the drawn trees have handed the stems over to the crowns at dist; 0 with no stems drawn (reach 1e8)
float StemHandover(float dist) { return _TerrainStemReach < 1e7 ? smoothstep(_TerrainStemFrom, _TerrainStemReach, dist) : 0.0; }

// cover levels: (forest share, how much of it is data, rock). Blend weight of a level, and its uv (row 0 north)
float covW(float2 p, float4 r) { float2 d = min(p - r.xy, r.zw - p); return smoothstep(0.0, 500.0, min(d.x, d.y)); }
float2 covUV(float2 p, float4 r) { return float2((p.x - r.x) / (r.z - r.x), (r.w - p.y) / (r.w - r.y)); }
float3 coverForest(float2 p, float dist)
{
    // BUG-120: G while the stems are drawn, R once the crowns stand in for them; 1e8: no stems drawn, BUG-069's distances
    float2 stem = _TerrainStemReach < 1e7 ? float2(_TerrainStemFrom, _TerrainStemReach) : 0.0;
    float farK = smoothstep(max(STAND_NEAR, stem.x), max(STAND_FAR, stem.y), dist);
    float3 t0 = SAMPLE_TEXTURE2D(_TerrainCov0, sampler_TerrainCov0, covUV(p, _TerrainCovRect[0])).rgb;
    float3 t1 = SAMPLE_TEXTURE2D(_TerrainCov1, sampler_TerrainCov0, covUV(p, _TerrainCovRect[1])).rgb;
    float3 t2 = SAMPLE_TEXTURE2D(_TerrainCov2, sampler_TerrainCov0, covUV(p, _TerrainCovRect[2])).rgb;
    float w0 = covW(p, _TerrainCovRect[0]), w1 = covW(p, _TerrainCovRect[1]), w2 = covW(p, _TerrainCovRect[2]);
    float2 f = float2(lerp(t0.g, t0.r, farK), t0.b) * w0; float c = w0;
    f = lerp(f, float2(lerp(t1.g, t1.r, farK), t1.b), w1); c = lerp(c, 1.0, w1);
    f = lerp(f, float2(lerp(t2.g, t2.r, farK), t2.b), w2); c = lerp(c, 1.0, w2);
    f = c > 1e-4 ? f / c : 0.0;
    return float3(f.x, c, f.y);
}

// ungroomed snow: wind-scoured tone, ripples along the westerly, grain; the tone evens out with distance.
// pixM: the pixel's footprint (m); the grain is its mean once a 40 cm cell is under a pixel
float3 snowTone(float3 wp, float dist, float pixM)
{
    float wind = fbm2(wp.xz * 0.08 + float2(wp.y * 0.01, 0.0));
    float rippleK = 1.0 - smoothstep(30.0, 140.0, dist);
    float ripple = rippleK > 0.0 ? vnoise(float3(wp.x * 0.35, 0.0, wp.z * 1.6)) * rippleK : 0.0;
    float grain = pixM < 0.4 ? vnoise(wp * 2.5) : 0.5;
    float windAmt = lerp(0.55, 0.1, smoothstep(80.0, 700.0, dist));
    return lerp(SNOW_SHADE, SNOW, 1.0 - windAmt + windAmt * wind) * (0.93 + 0.05 * grain + 0.04 * ripple);
}

// how much of its shape the snow loses to the light, 0 to 1: the grey of the day, less where a deck has a bright side
float FlatPull() { return _TerrainFlat * _SunDiffuse; }

// the blue a snow surface (the share `snow` of it) takes from the sky's fill: under a grey sky most of it goes
float3 SkyTint(float snow) { return lerp(1.0, SHADE_TINT, snow * (1.0 - 0.6 * _TerrainFlat)); }

// baked sky visibility at pxy (pack m) as a contrast curve, faded out by 5 km; 1 outside the baked rect
float skyVisibility(float2 pxy, float dist)
{
    float2 aoUV = (pxy - _TerrainAoRect.xy) / (_TerrainAoRect.zw - _TerrainAoRect.xy);
    float ao = SAMPLE_TEXTURE2D(_TerrainAo, sampler_TerrainAo, aoUV).r;
    ao = all(aoUV == saturate(aoUV)) ? ao : 1.0;
    return lerp(1.0, pow(max(ao, 1e-4), AO_POW), 1.0 - smoothstep(3500.0, 5000.0, dist));
}

// three.js BRDF_GGX (F0 0.04, F90 1), alpha = roughness^2; the terrain, the tracks, the pipe and the instanced rocks use it
float GGX(float3 n, float3 l, float3 v, float rough)
{
    float3 h = normalize(l + v);
    float nl = saturate(dot(n, l)), nv = saturate(dot(n, v)), nh = saturate(dot(n, h)), vh = saturate(dot(v, h));
    float a = max(rough, 0.0525); a *= a; float a2 = a * a;
    float fr = 0.04 + 0.96 * pow(1.0 - vh, 5.0);
    float vis = 0.5 / max(nl * sqrt(a2 + (1.0 - a2) * nv * nv) + nv * sqrt(a2 + (1.0 - a2) * nl * nl), 1e-6);
    float dd = nh * nh * (a2 - 1.0) + 1.0;
    return fr * vis * a2 / (PI * dd * dd);
}

// a snow surface to light (Unity frame): the shares of it that are snow for the sun (snow) and for the sky fill's cool
// tint (shade), the sky it sees (ao) and what the things near it leave of that (open), how much of the direct sun reaches
// it past the shadow map (sunKeep), and the crystal glints' strength; ice shows the sky at a glancing angle; sun is what
// the mountains leave it (MountainSnow)
struct SnowSurface { float3 n, albedo; float rough, ao, open, snow, shade, wrap, sunKeep, glint, ice; float2 sun; };

// the light that crosses a cast shadow's soft edge inside the snow comes out blue, as at the sun's own terminator
#define EDGE_TINT 0.35

// The sun with wrap and subsurface, the GGX sheen, the glints, the hemisphere fill and any lamps: linear light, no fog or haze
float3 SnowLight(SnowSurface s, Light sun, float3 v, float3 positionWS)
{
    float lit = sun.shadowAttenuation;
    float3 open = sun.color * lit, col = open * s.sun.x;
    float nlr = dot(s.n, sun.direction), nl = saturate(nlr);
    float wrapNL = saturate((nlr + s.wrap) / (1.0 + s.wrap));
    float3 irr = nl * col + max(wrapNL - nl, 0.0) * s.snow * SSS * open * s.sun.y;
    if (TERM_ON(TERM_SHADOW_EDGE)) irr += (4.0 * EDGE_TINT * lit * (1.0 - lit) * wrapNL * s.snow * s.sun.y) * SSS * sun.color;
    float3 diffuse = irr * s.albedo * lerp(1.0, s.ao, AO_DIRECT) * s.sunKeep;
    float3 spec = PI * col * (nl * GGX(s.n, sun.direction, v, s.rough) + s.glint * nl);
    float3 fill = SampleSH(s.n) * s.albedo * (s.ao * s.open) * SkyTint(s.shade);
    float glance = pow(1.0 - saturate(dot(s.n, v)), 5.0);
    float3 sheen = SampleSH(reflect(-v, s.n)) * (s.ao * s.open * s.ice * (0.04 + 0.5 * glance));
    float3 lamps = LampLight(positionWS, s.n) * s.albedo * lerp(1.0, s.ao, AO_DIRECT);
    return diffuse + spec + fill + sheen + lamps;
}

#endif
