// Snow up close: the relief maps (SnowDetail.cs) on groomed, untracked and chopped snow, the tiller's fine ribs, ice where
// the rider's snow is ice, and the crystals' sparkle. Everything here is gone by CLOSE_FAR, before it could shimmer: the
// maps by their mips, the ribs and the sparkle by the pixel's size. Positions are in the TS frame (x, z), metres; needs
// TerrainNoise.hlsl and TerrainGroomed.hlsl.
#ifndef SBA_TERRAIN_DETAIL
#define SBA_TERRAIN_DETAIL

TEXTURE2D_ARRAY(_SnowDetail); SAMPLER(sampler_SnowDetail);
// SnowIce.cs: x the lowest ground (pack z), y one over the mountain's height, z the night's refreeze, w new snow over it
float4 _SnowIceGround;
float2 _SnowIceDay; // x the day's warmth in the shade at the bottom, y how much more full sun gives

#define DETAIL_GRAIN 0.0
#define DETAIL_CLODS 1.0
#define DETAIL_ICE 2.0
// how much of the grain and the ribs a groomer shows: whole they read as sharp as gravel, none as a flat white sheet
#define GROOMED_CLOSE 0.55
#define CLOSE_FROM 22.0
#define CLOSE_FAR 60.0
#define ICE_ALBEDO float3(0.50, 0.67, 0.83)

// a layer over a square of `tile` m: xy the slope along x and z at strength 1, z the height -1..1
float3 SnowDetail(float2 p, float2 dx, float2 dy, float tile, float layer)
{
    float3 s = SAMPLE_TEXTURE2D_ARRAY_GRAD(_SnowDetail, sampler_SnowDetail, p / tile, layer, dx / tile, dy / tile).xyz;
    return s * (255.0 / 127.0) - 128.0 / 127.0;
}
// the same turned 37 degrees, so two sizes of one layer never line up into a grid
float3 SnowDetailTurned(float2 p, float2 dx, float2 dy, float tile, float layer)
{
    const float2x2 turn = float2x2(0.7986, 0.6018, -0.6018, 0.7986);
    float3 d = SnowDetail(mul(turn, p), mul(turn, dx), mul(turn, dy), tile, layer);
    return float3(mul(d.xy, turn), d.z);
}

// The groomer's tiller comb: ribs RIB_PITCH apart with round tops and narrow grooves. One direction a pass (the nearest of
// corduroy's 15 degree bins), since two waves blended beat into bands; the ribs die out where the bins change. x: how deep
// in a groove (0..1), y: the slope along `across`, z: how much of the ribs a pixel this size can hold
#define RIB_PITCH 0.06
#define RIB_SLOPE 0.5
float3 SnowRibs(float2 p, float2 dx, float2 dy, float2 down, out float2 across)
{
    const float bin = PI / 12.0;
    float a = atan2(-down.x, down.y) / bin, k = floor(a + 0.5);
    sincos(k * bin, across.y, across.x);
    float u = dot(p, across) / RIB_PITCH, fu = (abs(dot(dx, across)) + abs(dot(dy, across))) / RIB_PITCH;
    float s, c;
    sincos(PI * u, s, c);
    float c2 = c * c, c4 = c2 * c2;
    float hold = (1.0 - smoothstep(0.2, 0.5, fu)) * smoothstep(0.5, 0.4, abs(a - k));
    return float3(c4 * c2, 3.86 * c4 * c * s * RIB_SLOPE, hold);
}

// the share of the snow that is ice under a board here (SnowIce.Share, SnowConditions.snowAt). n: the unit normal, TS frame
float IceShare(float z, float3 n, float canopy, float groomed)
{
    float fall = length(n.xz), shade = saturate(0.5 - 0.5 * n.z / max(0.2, fall)), steep = saturate((fall - 0.25) / 0.4);
    float e = saturate((z - _SnowIceGround.x) * _SnowIceGround.y), trees = saturate((canopy - 0.15) / 0.3);
    float scoured = e * e * (1.0 - trees) * (0.6 + 0.4 * steep) * (1.0 - 0.6 * shade) * (1.0 - 0.7 * groomed);
    float slush = saturate(1.4 * _SnowIceDay.x * (0.35 + 0.65 * _SnowIceDay.y * (1.0 - shade)) * (1.0 - 0.75 * e) - 0.25);
    return saturate(max(_SnowIceGround.z, 0.8 * scoured) * (1.0 - _SnowIceGround.w)) * (1.0 - slush);
}

// that share as patches a few metres across that cover as much of the ground
float IcePatches(float3 wp, float share)
{
    float n = smoothstep(0.2, 0.8, 0.65 * vnoise(wp * 0.35) + 0.35 * vnoise(wp * 1.3 + 4.1));
    float edge = 1.1 - 1.2 * share;
    return smoothstep(edge - 0.1, edge + 0.1, n);
}

// Crystals that flash the sun: one facet a cell with a random tilt, lit when it turns the sun to the eye. The cells are
// kept a pixel and a half wide by blending two sizes, so as many sparkle near as far and none is a blob or a crawling dot
// (Bowles and Wang 2015, Sparkly but not too sparkly). A pixel's footprint is long on ground seen edge on: the cells
// take the mean of its two sides. hill: the half vector's slope against the snow's, TS x and z
#define FACET_SPREAD 0.75
#define FACET_WIDTH 0.055
float SparkleCells(float2 p, float2 hill, float size)
{
    float2 id = floor(p / size), f = p / size - id - 0.5;
    float3 q = float3(id, log2(size));
    float h1 = hash3(q + 11.1), h2 = hash3(q + 37.3);
    float2 tilt; sincos(TWO_PI * h1, tilt.y, tilt.x);
    float2 off = tilt * (FACET_SPREAD * sqrt(h2)) - hill;
    return smoothstep(1.0, 0.4, dot(off, off) / (FACET_WIDTH * FACET_WIDTH)) * smoothstep(0.25, 0.1, dot(f, f));
}
float SnowSparkle(float2 p, float2 dx, float2 dy, float2 hill)
{
    float pix = sqrt(abs(dx.x * dy.y - dx.y * dy.x));
    float level = log2(max(1.5 * pix, 0.003)), l0 = floor(level), t = level - l0;
    return lerp(SparkleCells(p, hill, exp2(l0)), SparkleCells(p, hill, exp2(l0 + 1.0)), smoothstep(0.2, 0.8, t));
}

#endif
