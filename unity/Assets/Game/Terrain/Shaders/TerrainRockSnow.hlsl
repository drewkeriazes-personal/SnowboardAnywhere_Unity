// What the season's snowpack leaves showing of the ground's rock: Sim.RockSnow's sums and constants (the reasons are there),
// so the rock drawn is the rock ridden. TerrainFarLookTests holds the two together on the GPU. Needs the snowpack
// TerrainSnowpack.hlsl reads. Heights and normals are in the TS frame (x east, y up, z south).
#ifndef SBA_TERRAIN_ROCK_SNOW
#define SBA_TERRAIN_ROCK_SNOW
#include "TerrainSnowpack.hlsl"

struct RockSnow { float face, crest, talus; }; // how far the snow hides a rock face, a scoured crest and talus, 0..1

// at height z on ground with normal n; cliff 0..1, how much of a cliff the ground round it is (the vertex's track.w)
RockSnow RockSnowAt(float z, float3 n, float cliff)
{
    float depth = snowpackDepth(z, n);
    RockSnow s;
    s.crest = smoothstep(0.5, 1.2, depth);
    s.face = s.crest * (1.0 - cliff);
    s.talus = smoothstep(0.2, 0.7, depth);
    return s;
}

// slope in radians, steepFrom where the steep faces' weight starts at this vertex spacing
float RockSnowMask(RockSnow s, float rock, float slope, float steepFrom)
{
    float left = lerp(0.42 * smoothstep(steepFrom - 0.06, steepFrom + 0.06, slope), 0.6,
        smoothstep(steepFrom + 0.02, steepFrom + 0.12, slope));
    return rock * max(1.0 - s.face, left);
}
float RockSnowSteep(RockSnow s, float steep, float slope, float steepFrom)
{
    return steep * (1.0 - s.face * (1.0 - smoothstep(steepFrom + 0.19, steepFrom + 0.32, slope)));
}
float RockSnowCrest(RockSnow s) { return lerp(0.8, 0.38, s.crest); }

// the rock weight left of the mask's rock, the steep faces and the scour, and scree cut to what is left of it. Plain snow,
// most of the ground, skips the sums.
float RockUnderSnow(float z, float3 n, float cliff, float slope, float steepFrom, float rock, float steep, float scour, inout float scree)
{
    float w = 0.0;
    [branch] if (max(max(rock, steep), max(scour, scree)) > 0.0)
    {
        RockSnow s = RockSnowAt(z, n, cliff);
        scree *= 1.0 - s.talus;
        w = max(max(RockSnowMask(s, rock, slope, steepFrom), RockSnowSteep(s, steep, slope, steepFrom)), RockSnowCrest(s) * scour);
    }
    return w;
}

#endif
