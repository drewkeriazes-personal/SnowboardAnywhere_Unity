// Old ski and board tracks on skied snow (port of game/src/terrain/oldTracks.ts TRACK_GLSL). Three families of tracks:
// a family's direction is the travel direction turned by up to about 50 degrees where coherence is low (bowls: tracks
// cross) and a few where it is high (cat tracks), and its grooves run along the nearest of 12 fixed world directions,
// blending to the next as the field turns, so they stay put on the snow (a direction turned per pixel swings grooves into
// short slashes wherever the run curves). Within a family each slot across the direction may hold a track with its own
// place, turn size, rhythm, width and phase; a noise along it starts and stops it, so density sets how many hold one. Low
// frequency noise moves the families sideways (no hallway of parallel lines) and clumps the density. Height and gradient
// come out analytically in one pass. Positions are in the TS frame (x east, z south), metres.
#ifndef SBA_TERRAIN_TRACKS
#define SBA_TERRAIN_TRACKS
#include "TerrainNoise.hlsl"
#ifndef PI // Core.hlsl's, for a compute kernel that includes this alone
#define PI 3.14159265358979323846
#define TWO_PI 6.28318530717958647693
#endif

#define TRK_BINS 12.0

// GLSL mod: the result takes the divisor's sign (HLSL fmod truncates toward zero, and the angles here go negative)
float trkMod(float x, float y) { return x - y * floor(x / y); }

// one family's grooves along fixed world direction bin kb: x = height (-1..0), yz = its gradient per m (world x, z)
float3 trackSet(float2 p, float kb, float fi, float S, float dens, float swing, float wob, float wide)
{
    float a = kb * (PI / TRK_BINS);
    float2 d = float2(cos(a), sin(a)), acr = float2(-d.y, d.x);
    float al = dot(p, d), ac = dot(p, acr) + wob;
    float k0 = floor(ac / S), thr = 1.0 - dens;
    float3 r = 0.0;
    [unroll] for (int j = -1; j <= 1; j++)
    {
        float k = k0 + (float)j;
        float3 seed = float3(k, kb + 17.0 * fi, 5.0);
        float h1 = hash3(seed), h2 = hash3(seed + 31.7);
        // starts and stops: a value noise along the track, 15 to 45 m a step; it holds a track where it tops 1 - density
        float s = al / lerp(15.0, 45.0, h2) + 9.0 * h1, sf = floor(s);
        float g = lerp(hash3(seed + float3(0.0, sf, 3.1)), hash3(seed + float3(0.0, sf + 1.0, 3.1)), smoothstep(0.0, 1.0, s - sf));
        float on = smoothstep(thr - 0.08, thr + 0.08, g);
        if (on < 0.01) continue;
        // its own place in the slot, turn size and rhythm (12 to 40 m a turn pair), phase and width
        float A = S * lerp(0.1, 0.75, frac(h1 * 7.13)) * swing, w = lerp(0.16, 0.5, frac(h2 * 5.71)), ph = TWO_PI * frac(h1 * 3.37);
        float sn = sin(al * w + ph);
        float dd = ac - (k + 0.2 + 0.6 * h1) * S - A * sn;
        float s2 = lerp(0.0025, 0.007, frac(h2 * 9.31)) * wide;
        float e = on * exp(-dd * dd / s2);
        // the deepest groove here wins: crossing tracks do not add up into a dark knot
        if (e > -r.x) r = float3(-e, e * 2.0 * dd / s2 * (acr - A * w * cos(al * w + ph) * d));
    }
    return r;
}

// p: position (TS frame xz); tv: travel direction (TS frame xz, length = coherence); dens 0..1; wide: groove width factor
// (spring slush). x = height (-1..0), yz = its gradient per m.
float3 oldTracks(float2 p, float2 tv, float dens, float wide)
{
    float coh = min(length(tv), 1.0);
    float th = atan2(tv.y, tv.x);
    // uneven traffic: clumps and gaps; and the per-pixel noise phase that keeps the families from running in step
    float clump = vnoise(float3(p * 0.025, 3.0));
    float n1 = vnoise(float3(p * 0.06, 9.0)), n2 = vnoise(float3(p * 0.06, 21.0));
    float densC = saturate(dens * (0.45 + 1.1 * clump));
    float spread = lerp(0.85, 0.1, coh), swing = lerp(1.0, 0.35, coh), wander = lerp(2.5, 0.6, coh);
    float3 r = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float fi = (float)i;
        float nf = i == 0 ? n1 : i == 1 ? n2 : 1.0 - 0.5 * (n1 + n2);
        float ang = th + (fi - 1.0) * spread + (nf - 0.5) * spread * 0.8;
        float u = trkMod(ang, PI) / (PI / TRK_BINS);
        float kb = floor(u), t = smoothstep(0.35, 0.65, u - kb);
        float S = 2.2 + 1.0 * fi, wob = (nf - 0.5) * wander * (1.0 + 0.6 * fi);
        float3 f = 0.0;
        [branch] if (t < 1.0) f = trackSet(p, kb, fi, S, densC, swing, wob, wide) * (1.0 - t);
        [branch] if (t > 0.0) f += trackSet(p, trkMod(kb + 1.0, TRK_BINS), fi, S, densC, swing, wob, wide) * t;
        if (f.x < r.x) r = f;
    }
    return r;
}

#endif
