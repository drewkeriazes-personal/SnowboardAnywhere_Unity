// The mountains past the resort, finer than the chunks drawn there (128 m a vertex past 11 km): which way the ground faces
// and how much of it is steep rock, from the pack's own heights (ReliefMap.cs, bound by TerrainRelief.cs). A cell's values
// are multiplied by its known share, so mips and filtering average them right, mid lies over far as over + (1 - known) *
// under, and where neither knows the chunks' own look is left. Pack metres; needs TerrainNoise.hlsl,
// TerrainSnow.hlsl and TerrainForest.hlsl.
#ifndef SBA_TERRAIN_RELIEF
#define SBA_TERRAIN_RELIEF

TEXTURE2D(_TerrainReliefMid); TEXTURE2D(_TerrainReliefFar); SAMPLER(sampler_TerrainReliefMid);
// west, south, and one over the width and the height (m); 0 with no such map
float4 _TerrainReliefMidAt, _TerrainReliefFarAt;
float _TerrainReliefOn; // 0 with no map
// the rock satellites saw in winter, on mid's cells, and what each of its values counts for (WinterRockMap.cs: Weights)
TEXTURE2D(_TerrainWinterRock);
float4 _TerrainWinterMix; // 0 with no layer

// it comes in over the distance where the chunks get coarser than its 32 m cells
#define RELIEF_FROM 2700.0
#define RELIEF_FULL 5300.0
// the share of the far rock a powder day hides
#define RELIEF_BURIED 0.5
// a cliff's tone from far off: rockSurfaceG's mean, darkened by the ledges and cracks that shade each other
#define RELIEF_ROCK (_RockTint * 0.55)
#define RELIEF_ROUGH 0.85
// what all steep counts for in the rock share, the rest being the summer's; rock seen in winter counts in full
#define RELIEF_STEEP 0.75

// 0..1: how far the relief map decides here; never on the resort's own ground (the finest cover level)
float ReliefShare(float2 p, float dist)
{
    return _TerrainReliefOn * smoothstep(RELIEF_FROM, RELIEF_FULL, dist) * (1.0 - covW(p, _TerrainCovRect[2]));
}

// the rise per metre east and north, the rock share, the known share; where the winter layer knows the ground it has the word
// over the summer's rock too
float4 ReliefAt(float2 p, float2 dx, float2 dy, inout float summer)
{
    float4 m = _TerrainReliefMidAt, f = _TerrainReliefFarAt;
    float4 mid = SAMPLE_TEXTURE2D_GRAD(_TerrainReliefMid, sampler_TerrainReliefMid, (p - m.xy) * m.zw, dx * m.zw, dy * m.zw) * (m.z > 0.0);
    float4 rest = SAMPLE_TEXTURE2D_GRAD(_TerrainReliefFar, sampler_TerrainReliefMid, (p - f.xy) * f.zw, dx * f.zw, dy * f.zw) * (f.z > 0.0);
    [branch] if (_TerrainWinterMix.x > 0.0)
    {
        float4 w = SAMPLE_TEXTURE2D_GRAD(_TerrainWinterRock, sampler_TerrainReliefMid, (p - m.xy) * m.zw, dx * m.zw, dy * m.zw);
        mid.z = max(0.0, mid.z + dot(w.xzw, _TerrainWinterMix.xzw * float3(1.0 / RELIEF_STEEP, 1.0, 1.0)));
        summer *= saturate(1.0 + _TerrainWinterMix.y * w.y);
    }
    return mid + (1.0 - mid.w) * rest;
}

// TS frame, the chunk's own slope where the map knows nothing
float3 ReliefNormal(float4 r, float3 n)
{
    float2 rise = r.xy + (1.0 - r.w) * float2(-n.x, n.z) / max(n.y, 0.1);
    return normalize(float3(-rise.x, 1.0, rise.y));
}

// The bare rock's share, 0..1, before new snow: steep ground, helped by the summer's bare rock where the slope is past what a
// winter's snow stays deep on (gentler scree and tundra lie under it). The pack's cells blur a rib's edge, so the share is
// drawn sharper while a cell is over a pixel, broken into ribs and the gullies between them down the face (each gone before
// it is finer than a pixel), and as it is once the mips average many. p: pack metres.
float ReliefRockShare(float4 r, float summer, float2 p, FarPixel px)
{
    float known = max(r.w, 1e-3), slope = atan(length(r.xy) / known);
    float rock = RELIEF_STEEP * r.z / known + 0.35 * smoothstep(0.2, 0.8, summer) * smoothstep(0.35, 0.6, slope);
    [branch] if (rock > 0.02)
        rock += 0.55 * FallNoise(p, r.xy, float2(420.0, 75.0), px) + 0.45 * FallNoise(p, r.xy, float2(150.0, 26.0), px);
    float far = smoothstep(30.0, 200.0, px.mean);
    return saturate((rock - lerp(0.42, 0.5, far)) / lerp(0.35, 1.0, far) + 0.5);
}

// Takes the place of the near rock by k (how far the map decides): painted as the share it is, with none of the noise that
// is finer than a pixel out there. newSnow: _TerrainSnowCover
void ReliefRock(float rock, float k, float newSnow, inout float3 alb, inout float rough, inout float bare, inout float cover)
{
    float shown = rock * (1.0 - RELIEF_BURIED * newSnow) * k, own = cover * (1.0 - k);
    cover = own + shown;
    float share = shown / max(cover, 1e-4);
    alb = lerp(alb, RELIEF_ROCK, share);
    rough = lerp(rough, RELIEF_ROUGH, share);
    bare = lerp(bare, rock, k);
}

#endif
