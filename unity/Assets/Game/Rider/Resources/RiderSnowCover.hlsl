// The snow over the rider's gear (TS world/SnowCover.ts): below the untouched snow surface under the rider a fragment
// is snow, with a soft noisy edge a few cm either side of the surface, so gear set down in powder fades into the snow
// instead of being sliced by the terrain. RiderView sets the three globals each frame for the player's rider; only its
// materials (RiderSnow.mat) read them, and with _RiderSnowCoverK 0 (groomers, ice, rock, the air) nothing changes.
#ifndef SNOWBOARDANYWHERE_RIDER_SNOW_COVER
#define SNOWBOARDANYWHERE_RIDER_SNOW_COVER

// a point on the untouched surface under the rider and its normal (world), and 0..1 how much the cover applies
float3 _RiderSnowOrigin;
float3 _RiderSnowN;
float _RiderSnowCoverK;

// the terrain's typical snow (linear, TS SNOW_ALBEDO) and its smoothness (TS roughness 0.9)
static const float3 SNOW_COVER_ALBEDO = float3(0.83, 0.86, 0.94);
static const float SNOW_COVER_SMOOTHNESS = 0.1;
// snow from EDGE_LO m below the surface, none from EDGE_HI above it, the noise moving the edge by up to EDGE_NOISE / 2
static const float SNOW_COVER_EDGE_LO = -0.02, SNOW_COVER_EDGE_HI = 0.04, SNOW_COVER_EDGE_NOISE = 0.06;

float SnowCoverHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float SnowCoverNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    float z0 = lerp(lerp(SnowCoverHash(i), SnowCoverHash(i + float3(1, 0, 0)), f.x),
                    lerp(SnowCoverHash(i + float3(0, 1, 0)), SnowCoverHash(i + float3(1, 1, 0)), f.x), f.y);
    float z1 = lerp(lerp(SnowCoverHash(i + float3(0, 0, 1)), SnowCoverHash(i + float3(1, 0, 1)), f.x),
                    lerp(SnowCoverHash(i + float3(0, 1, 1)), SnowCoverHash(i + float3(1, 1, 1)), f.x), f.y);
    return lerp(z0, z1, f.z);
}

// 0..1 snow over the fragment at world position `ws`: under the surface it is snow, a few cm above it clumps of it.
// The offset from the origin is taken before the noise so it keeps its precision far from the pack origin.
float SnowCoverAt(float3 ws)
{
    if (_RiderSnowCoverK <= 0.0) return 0.0;
    float3 rel = ws - _RiderSnowOrigin;
    float h = dot(_RiderSnowN, rel);
    float n = 0.65 * SnowCoverNoise(rel * 22.0) + 0.35 * SnowCoverNoise(rel * 57.0);
    return _RiderSnowCoverK * (1.0 - smoothstep(SNOW_COVER_EDGE_LO, SNOW_COVER_EDGE_HI, h + (n - 0.5) * SNOW_COVER_EDGE_NOISE));
}

#endif
