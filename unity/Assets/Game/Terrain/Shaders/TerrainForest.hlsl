// The far forest the terrain paints past the last drawn tree, made to read as the same stand: the needle colour of the
// pack's own species, the snow the drawn trees carry, crowns and stands as texture, and a broken edge where the cover thins.
// Every noise here fades to its mean before it is finer than a pixel. Needs TerrainNoise.hlsl.
#ifndef SBA_TERRAIN_FOREST
#define SBA_TERRAIN_FOREST

#include "Assets/Game/Trees/Shaders/TreeSnow.hlsl"

float4 _ForestNeedle; // the evergreens' mean needle colour in the pack's stand mix, linear (TerrainLook.cs)

// what a far stand shows of its needles against their own colour: twigs, bark and the shade between crowns grey and darken it
#define FAR_NEEDLE 1.1
#define FAR_GREY 0.4
// the most of a closed stand the crowns hide, and the least of it a gap leaves: the snow between them is the fine pale grain of
// a winter forest, never a white hole the cover does not have
#define CLOSED_STAND 0.92
#define CLOSED_GAP 0.84
// the share of a crown's face its snow hides at a full load
#define FAR_SNOW_FACE 0.75
// trees stand in groups, so a slanted look finds more gaps than the same crowns strewn evenly (a conifer stand's clumping index)
#define CLUMPING 0.55
// directions the fall line noise is laid along, over half a turn
#define FALL_DIRS 8

// 1 while a feature of this size (m) covers a few pixels of pix metres, 0 before it is finer than one
float Resolved(float size, float pix) { return 1.0 - smoothstep(0.2, 0.6, pix / size); }

// noise about 0 (-0.5..0.5) with features of size m, gone once they are finer than a pixel
float FadedNoise(float3 wp, float size, float pix)
{
    float k = Resolved(size, pix);
    return k > 0.0 ? (vnoise(wp / size + size) - 0.5) * k : 0.0;
}

float FallStreaks(float2 p, float turn, float2 size)
{
    float s, c;
    sincos(turn * (PI / FALL_DIRS), s, c);
    return vnoise(float3(float2(p.x * c + p.y * s, p.y * c - p.x * s) / size, turn * 7.3 + size.y)) - 0.5;
}

// a far pixel's sides on the ground (pack metres), and the mean of the two: at a slant it is long and thin
struct FarPixel { float2 dx, dy; float mean; };

FarPixel FarPixelOf(float2 dx, float2 dy)
{
    FarPixel o;
    o.dx = dx; o.dy = dy;
    o.mean = sqrt(length(dx) * length(dy));
    return o;
}

// how far the pixel reaches along a unit axis (m)
float Reach(FarPixel px, float2 axis) { return abs(dot(px.dx, axis)) + abs(dot(px.dy, axis)); }

// Streaks down the fall line, about 0: size.x m long and size.y m wide, gone on flat ground and once finer than the pixel is
// across or along them. rise: the ground's rise per metre along p's axes. Laid along fixed directions and blended between
// the two nearest, so a slope that turns neither smears nor shears it.
float FallNoise(float2 p, float2 rise, float2 size, FarPixel px)
{
    float steep = length(rise);
    float2 down = rise / max(steep, 1e-4), across = float2(-down.y, down.x);
    float k = smoothstep(0.08, 0.3, steep) * Resolved(size.y, Reach(px, across)) * Resolved(size.x, Reach(px, down));
    [branch] if (k <= 0.0) return 0.0;
    float a = frac(atan2(rise.y, rise.x) / PI + 1.0) * FALL_DIRS, i = floor(a), f = smoothstep(0.0, 1.0, a - i);
    float n = lerp(FallStreaks(p, i, size), FallStreaks(p, fmod(i + 1.0, FALL_DIRS), size), f);
    return n * k / sqrt(f * f + (1.0 - f) * (1.0 - f)); // two noises averaged lose contrast
}

// Crowns standing in front of each other, about 0: x the grain, y how much of it is left. They stand up, so a slanted look sees
// a few pixels of crown where the ground under one pixel is long: the grain runs four times as long away from the eye (look,
// along p's axes) as it is wide. It is never finer than a pixel and a half, from
// the one crown (6 m) up to groups of them, which show less.
float2 CrownGrain(float2 p, float2 look, FarPixel px)
{
    look = normalize(look + 1e-4);
    float2 side = float2(-look.y, look.x);
    float size = max(6.0, max(1.6 * Reach(px, side), 0.6 * Reach(px, look)));
    float a = frac(atan2(look.y, look.x) / PI + 1.0) * FALL_DIRS;
    float i = floor(a), f = smoothstep(0.0, 1.0, a - i), j = fmod(i + 1.0, FALL_DIRS);
    float l = log2(size), g = smoothstep(0.0, 1.0, frac(l));
    float2 s0 = exp2(floor(l)) * float2(4.0, 1.0), s1 = 2.0 * s0;
    float n = lerp(lerp(FallStreaks(p, i, s0), FallStreaks(p, j, s0), f), lerp(FallStreaks(p, i, s1), FallStreaks(p, j, s1), f), g);
    float k = 1.0 / (1.0 + size / 120.0);
    return float2(n * k / sqrt((f * f + (1.0 - f) * (1.0 - f)) * (g * g + (1.0 - g) * (1.0 - g))), k);
}

// The share of the mid cover's forest that stands, by the cell's own share. A run is two or three of its 16 m cells wide, so its
// middle reads a third forest, which a slanted look closes over: under FAR_CUT_LO is a cut, past FAR_CUT_HI is stand.
// Fitted to the 4 m covers of Breckenridge, Keystone and Vail.
#define FAR_CUT_LO 0.25
#define FAR_CUT_HI 0.55
float FarCut(float share) { return smoothstep(FAR_CUT_LO, FAR_CUT_HI, share); }

// The share of a pixel under crowns where the cover says `share`: stands, then clumps, then trees, each there or not while
// a pixel can show it, and the plain share once none can. The mean over ground stays the share, within a tenth.
// p: pack metres; up: height.
float BrokenCover(float share, float2 p, float up, float2 rise, float2 grain, FarPixel px)
{
    float closed = smoothstep(0.7, 1.0, share), least = CLOSED_GAP * closed;
    share *= CLOSED_STAND;
    float3 wp = float3(p.x, up, p.y);
    // the clumps and strips are the thinning forest's; a closed one keeps to its crowns, or it reads as camouflage
    float z = 0.6 * FadedNoise(wp, 260.0, px.mean) + 0.6 * FadedNoise(wp, 90.0, px.mean)
        + 1.1 * FallNoise(p, rise, float2(320.0, 46.0), px) + 0.9 * FallNoise(p, rise, float2(140.0, 20.0), px);
    z = z * (1.0 - 0.8 * closed) + lerp(1.7, 2.4, closed) * grain.x;
    float chance = smoothstep(-0.75, 0.75, z);
    float shown = (Resolved(260.0, px.mean) + Resolved(90.0, px.mean) + grain.y) / 3.0;
    float there = saturate((share - chance) / (2.0 * lerp(0.5, 0.2, shown)) + 0.5) * smoothstep(0.0, 0.03, share);
    return lerp(least, 1.0, there);
}

// how much lighter or darker than their mean the stands are here
float StandTone(float3 wp, float2 p, float2 rise, FarPixel px)
{
    return 0.6 * FadedNoise(wp + 311.0, 170.0, px.mean)
        + FadedNoise(wp + 97.0, 700.0, px.mean) + 0.8 * FallNoise(p + 311.0, rise, float2(450.0, 70.0), px);
}

// the canopy's colour: the mix's needles by tone (x the crowns, y the stands), and on their faces the load's snow
float3 FarNeedles(float2 tone, float load)
{
    float3 needle = lerp(_ForestNeedle.rgb, dot(_ForestNeedle.rgb, float3(0.2126, 0.7152, 0.0722)), FAR_GREY)
        * (FAR_NEEDLE * max(0.2, 1.0 + 1.3 * tone.x + 1.2 * tone.y));
    return lerp(needle, TREE_SNOW_ALB, saturate(FAR_SNOW_FACE * load * load * (1.0 + 1.6 * tone.x + 0.8 * tone.y)));
}

// how much of the sun gets into a closed stand: a low one reaches only its tops
float StandSun(float sunUp) { return lerp(0.65, 0.9, saturate(sunUp * 1.6)); }

#endif
